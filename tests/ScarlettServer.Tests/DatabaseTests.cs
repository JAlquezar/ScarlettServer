using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer.Services.Database;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>
/// The database of the resources. The queries are the usual ones of the resources of FiveM. They run on SQLite always, and also on a real
/// MySQL or MariaDB when SCARLETT_TEST_MYSQL has the address of an empty one: both have to answer the same.
/// </summary>
[Collection("the MySQL of the tests")]
public sealed class DatabaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"scarlett-db-{Guid.NewGuid():N}");
    private readonly List<ISqlSession> _open = [];
    public void Dispose()
    {
        foreach (ISqlSession s in _open) s.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private ISqlSession Sqlite() { var s = new SqliteSession(Path.Combine(_dir, "t.db")); _open.Add(s); return s; }

    private IEnumerable<ISqlSession> Engines()
    {
        yield return Sqlite();
        if (Environment.GetEnvironmentVariable("SCARLETT_TEST_MYSQL") is not { Length: > 0 } address) yield break;
        var s = new MySqlSession(MySqlAddress.Parse(address));
        _open.Add(s);
        foreach (object?[] table in s.Run("SHOW TABLES", SqlParameters.None).Rows) s.Run("DROP TABLE ??", P(table[0]));
        yield return s;
    }

    private static SqlParameters P(params object?[] values) => new() { List = values };
    private static SqlParameters N(params (string, object?)[] values) => new() { Names = values.ToDictionary(v => v.Item1, v => v.Item2) };
    private static object? One(ISqlSession s, string sql, params object?[] values) => s.Run(sql, P(values)).Rows.Single()[0];
    private static string Show(SqlAnswer a) => string.Join(" / ", a.Rows.Select(r => string.Join(",", r.Select(v => v switch { null => "null", bool b => b ? "yes" : "no", double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => v.ToString() }))));

    private const string Install = """
        /*!40101 SET NAMES utf8mb4 */;
        SET FOREIGN_KEY_CHECKS = 0; -- ; this one is not a statement
        CREATE TABLE IF NOT EXISTS `players` (
          `id` int(11) NOT NULL AUTO_INCREMENT,
          `citizenid` varchar(50) NOT NULL,
          `name` varchar(255) NOT NULL DEFAULT 'it\'s "new"' COMMENT 'the, name (of) it',
          `money` text DEFAULT NULL,
          `metadata` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL CHECK (json_valid(`metadata`)),
          `job` enum('police','ambulance','none') DEFAULT 'none',
          `dead` tinyint(1) UNSIGNED DEFAULT 0,
          `level` tinyint(4) DEFAULT 1,
          `born` date DEFAULT NULL,
          `created` timestamp NOT NULL DEFAULT current_timestamp(),
          `last_updated` timestamp NULL DEFAULT current_timestamp() ON UPDATE current_timestamp(),
          PRIMARY KEY (`citizenid`),
          KEY `id` (`id`),
          KEY `last_updated` (`last_updated`) USING BTREE,
          UNIQUE KEY `name_unique` (`name`(40))
        ) ENGINE=InnoDB AUTO_INCREMENT=1 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;
        CREATE TABLE owned_vehicles (
          owner VARCHAR(60) NOT NULL, plate VARCHAR(12) NOT NULL, vehicle LONGTEXT, stored TINYINT(1) NOT NULL DEFAULT 0, price DECIMAL(10,2) DEFAULT 0,
          PRIMARY KEY (plate), CONSTRAINT `fk_owner` FOREIGN KEY (`owner`) REFERENCES `players` (`citizenid`) ON DELETE CASCADE ON UPDATE CASCADE
        );
        # the last ones
        SET FOREIGN_KEY_CHECKS = 1;
        """;

    [Fact]
    public void ResourcesOfFiveM_FindTheirTablesAndRows()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run(Install, SqlParameters.None, several: true);
            s.Run(Install.Replace("CREATE TABLE owned", "CREATE TABLE IF NOT EXISTS owned"), SqlParameters.None, several: true);  // each start of the resource does it again
            SqlAnswer a = s.Run("INSERT INTO `players` (`citizenid`, `name`, `money`, `metadata`, `dead`, `born`) VALUES (?, ?, ?, ?, ?, ?)", P("ABC1", "O'Neil \\ \"x\"\n;", "{\"cash\":500}", "{\"armor\":10}", true, "1999-05-04"));
            Assert.Equal((1L, 1L), (a.Affected, a.InsertId));
            Assert.Equal(2, s.Run("INSERT INTO players (citizenid, name) VALUES (@id, @name)", N(("@id", "ABC2"), ("name", "Bea"))).InsertId);
            SqlAnswer row = s.Run("SELECT * FROM players WHERE citizenid = ? LIMIT 1", P("abc1"));  // the usual collations do not look at the case
            object? Of(string column) => row.Rows[0][Array.IndexOf(row.Columns!, column)];
            Assert.Equal(["id", "citizenid", "name", "money", "metadata", "job", "dead", "level", "born", "created", "last_updated"], row.Columns);
            Assert.Equal((1L, "ABC1", "O'Neil \\ \"x\"\n;", "none", true, 1L), (Of("id"), Of("citizenid"), Of("name"), Of("job"), Of("dead"), Of("level")));
            Assert.Equal(new DateTimeOffset(new DateTime(1999, 5, 4)).ToUnixTimeMilliseconds(), Of("born"));
            Assert.InRange(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - (long)Of("created")!, -2000, 60_000);
            Assert.Equal("it's \"new\"", One(s, "SELECT COLUMN_DEFAULT FROM information_schema.COLUMNS WHERE TABLE_NAME = 'players' AND COLUMN_NAME = 'name'") is string d && d.Contains("new") ? "it's \"new\"" : "none");

            Assert.Throws<SqlException>(() => s.Run("INSERT INTO players (citizenid, name) VALUES ('ABC1', 'other')", SqlParameters.None));
            Assert.Throws<SqlException>(() => s.Run("INSERT INTO owned_vehicles (owner, plate) VALUES ('nobody', 'X')", SqlParameters.None));
            Assert.Equal(1, s.Run("INSERT IGNORE INTO players (citizenid, name) VALUES ('ABC1', 'other'), ('ABC3', 'Cid')", SqlParameters.None).Affected);
            s.Run("INSERT INTO owned_vehicles (owner, plate, price) VALUES ('ABC1', 'P 1', 10.5), ('ABC1', 'P 2', 4.5), ('ABC2', 'P 3', 1)", SqlParameters.None);
            s.Run("INSERT INTO owned_vehicles (owner, plate, stored, price) VALUES (?, ?, 1, 7) ON DUPLICATE KEY UPDATE stored = VALUES(stored), price = price + VALUES(price)", P("ABC1", "P 1"));
            Assert.Equal("P 1,yes,17.5", Show(s.Run("SELECT plate, stored, price FROM owned_vehicles WHERE plate = 'P 1'", SqlParameters.None)));
            Assert.Equal("COUNT(*)", s.Run("SELECT COUNT(*) FROM owned_vehicles", SqlParameters.None).Columns!.Single());
            Assert.Equal("ABC1,2,22 / ABC2,1,1", Show(s.Run("SELECT p.citizenid, COUNT(v.plate) AS total, SUM(v.price) AS worth FROM players p LEFT JOIN owned_vehicles v ON v.owner = p.citizenid GROUP BY p.citizenid HAVING total > 0 ORDER BY total DESC", SqlParameters.None)));
            Assert.Equal("P 1 / P 3", Show(s.Run("SELECT plate FROM owned_vehicles WHERE plate IN (?) ORDER BY plate", P(new List<object?> { "P 1", "P 3" }))));
            Assert.Equal(1, s.Run("UPDATE owned_vehicles SET owned_vehicles.stored = 0 WHERE owner = 'ABC1' LIMIT 1", SqlParameters.None).Affected);
            Assert.Equal(2, s.Run("UPDATE owned_vehicles SET stored = 0 WHERE owner = 'ABC1'", SqlParameters.None).Affected);  // the found ones, not only the changed
            Assert.Equal(1, s.Run("DELETE FROM owned_vehicles WHERE owner = 'ABC1' ORDER BY plate DESC LIMIT 1", SqlParameters.None).Affected);
            s.Run("DELETE FROM players WHERE citizenid = 'ABC1'", SqlParameters.None);
            Assert.Equal("P 3", Show(s.Run("SELECT plate FROM owned_vehicles", SqlParameters.None)));  // ON DELETE CASCADE
            s.Run("REPLACE INTO players SET citizenid = ?, name = ?", P("ABC2", "Bea 2"));
            s.Run("UPDATE players SET ? WHERE citizenid = ?", P(new Dictionary<string, object?> { ["name"] = "Zed", ["level"] = 9L }, "ABC3"));
            Assert.Equal("Bea 2,1 / Zed,9", Show(s.Run("SELECT name, level FROM players ORDER BY name", SqlParameters.None)));
            Assert.Equal(null, s.Run("SELECT * FROM players WHERE citizenid = 'none'", SqlParameters.None).Rows.FirstOrDefault());
        }
    }

    [Fact]
    public void TablesWrittenForSqlite_AreUnderstoodToo()
    {
        ISqlSession s = Sqlite();
        s.Run("CREATE TABLE IF NOT EXISTS accounts (id INTEGER PRIMARY KEY AUTOINCREMENT, owner TEXT NOT NULL UNIQUE, slot INTEGER)", SqlParameters.None);
        s.Run("CREATE TABLE notes (id INTEGER PRIMARY KEY, account INTEGER NOT NULL REFERENCES accounts(id), at INTEGER)", SqlParameters.None);
        for (int i = 0; i < 2; i++) s.Run("INSERT INTO accounts(owner) VALUES(?) ON CONFLICT(owner) DO NOTHING", P("ana"));
        Assert.Equal(1L, s.Run("INSERT INTO notes(account, at) VALUES(1, ?)", P(5L)).InsertId);
        Assert.Equal(2L, s.Run("INSERT INTO notes(account, at) VALUES(1, ?)", P(6L)).InsertId);
        Assert.Equal("1,ana,null", Show(s.Run("SELECT * FROM accounts", SqlParameters.None)));
    }

    [Fact]
    public void FunctionsOfMySql_AnswerTheSame()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("CREATE TABLE logs (id INT AUTO_INCREMENT PRIMARY KEY, at DATETIME NOT NULL, what VARCHAR(20), n INT, data LONGTEXT)", SqlParameters.None);
            s.Run("INSERT INTO logs (at, what, n, data) VALUES ('2026-01-31 10:20:30', 'Ab', 3, '{\"a\":{\"b\":5},\"l\":[1,2]}'), (NOW() - INTERVAL 40 DAY, 'cd', NULL, NULL), (DATE_ADD(NOW(), INTERVAL 1 HOUR), 'Ef', 7, NULL)", SqlParameters.None);
            foreach ((string sql, string expected) in new[]
            {
                ("SELECT DATE_FORMAT(at, '%d/%m/%Y %H:%i:%s'), YEAR(at), MONTH(at), DAY(at), HOUR(at), DAYOFWEEK(at), WEEKDAY(at) FROM logs WHERE id = 1", "31/01/2026 10:20:30,2026,1,31,10,7,5"),
                ("SELECT DATE_FORMAT(DATE_ADD(at, INTERVAL 1 MONTH), '%Y-%m-%d'), DATE_FORMAT(DATE_SUB(at, INTERVAL n HOUR), '%H'), DATE_FORMAT(at + INTERVAL 1 DAY, '%Y-%m-%d') FROM logs WHERE id = 1", "2026-02-28,07,2026-02-01"),
                ("SELECT what FROM logs WHERE at < DATE_SUB(NOW(), INTERVAL 30 DAY) AND at > NOW() - INTERVAL 50 DAY", "cd"),
                ("SELECT what FROM logs WHERE at > NOW()", "Ef"),
                ("SELECT DATEDIFF('2026-03-01', '2026-02-01'), TIMESTAMPDIFF(MINUTE, '2026-01-01 00:00:00', '2026-01-01 01:30:00'), TIMESTAMPDIFF(MONTH, '2026-01-31', '2026-03-30')", "28,90,1"),
                ("SELECT UNIX_TIMESTAMP(FROM_UNIXTIME(1700000000)), UNIX_TIMESTAMP() > 1700000000", "1700000000,1"),
                ("SELECT CONCAT(what, '-', n), CONCAT_WS(',', 'a', NULL, 'b'), IF(n > 2, 'big', 'small'), IFNULL(NULL, 5), COALESCE(NULL, NULL, 6) FROM logs WHERE id = 1", "Ab-3,a,b,big,5,6"),
                ("SELECT UPPER(what), LCASE(what), LEFT(what, 1), RIGHT('hello', 3), CHAR_LENGTH('ñu'), REPLACE('aXb', 'X', '-'), SUBSTRING('hello', 2, 3), LPAD('7', 3, '0'), REVERSE('abc') FROM logs WHERE id = 1", "AB,ab,A,llo,2,a-b,ell,007,cba"),
                ("SELECT FLOOR(2.7), CEIL(2.1), ROUND(2.345, 2), GREATEST(1, 5, 3), LEAST(4, 2), ABS(-3), MOD(7, 3), 7 DIV 2, SQRT(16), POW(2, 3)", "2,3,2.35,5,2,3,1,3,4,8"),
                ("SELECT GROUP_CONCAT(what SEPARATOR '|') FROM logs WHERE id <> 2", "Ab|Ef"),
                ("SELECT FIND_IN_SET('b', 'a,b,c'), FIELD('x', 'y', 'x'), LOCATE('l', 'hello'), SUBSTRING_INDEX('a.b.c', '.', 2)", "2,2,3,a.b"),
                ("SELECT JSON_EXTRACT(data, '$.a.b'), JSON_UNQUOTE(JSON_EXTRACT('{\"k\":\"v\"}', '$.k')), JSON_CONTAINS('[1,2]', '2') FROM logs WHERE id = 1", "5,v,1"),
                ("SELECT CAST('12' AS SIGNED) + 1, CAST(5 AS CHAR), CONVERT('7', UNSIGNED)", "13,5,7"),
                ("SELECT what FROM logs WHERE what LIKE 'a%' && n = 3 || n <=> 99", "Ab"),
                ("SELECT what FROM logs WHERE what RLIKE '^e' ORDER BY id LIMIT 0, 5", "Ef"),
                ("SELECT MD5('a'), SHA1('a'), LENGTH(UUID())", "0cc175b9c0f1b6a831c399e269772661,86f7e437faa5a7fce15d1ddcb9eaeaea377667b8,36"),
                ("SELECT COUNT(*) FROM information_schema.TABLES WHERE table_name = 'logs'", "1"),
                ("SELECT 1 FROM DUAL WHERE EXISTS (SELECT 1 FROM logs FOR UPDATE)", "1"),
            })
                Assert.True(expected == Show(s.Run(sql, SqlParameters.None)), $"{s.About}\n{sql}\nexpected {expected}\ngot      {Show(s.Run(sql, SqlParameters.None))}");
            // Words that only SQLite keeps for itself.
            s.Run("CREATE TABLE bank (id INT PRIMARY KEY, transaction VARCHAR(20), nothing INT)", SqlParameters.None);
            s.Run("INSERT INTO bank (id, transaction, nothing) VALUES (1, 'pay', 2)", SqlParameters.None);
            Assert.Equal("pay,2", Show(s.Run("SELECT b.transaction, nothing FROM bank b WHERE transaction = 'pay'", SqlParameters.None)));
            Assert.Single(s.Run("SHOW TABLES LIKE 'logs'", SqlParameters.None).Rows);
            Assert.Equal(["id", "at", "what", "n", "data"], s.Run("SHOW COLUMNS FROM logs", SqlParameters.None).Rows.Select(r => (string)r[0]!));
        }
    }

    /// <summary>ESX looks at each table, column and index before it touches them, and stops if it does not find what it expects.</summary>
    [Fact]
    public void TheDatabase_TellsHowItIsMade()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("""
                CREATE TABLE cars (id INT NOT NULL AUTO_INCREMENT, owner VARCHAR(60) NOT NULL, plate VARCHAR(12) NOT NULL, data JSON NULL, job VARCHAR(20) DEFAULT NULL, km DECIMAL(10,2) NOT NULL DEFAULT 0.00,
                    PRIMARY KEY (id), UNIQUE KEY uq_plate (plate), KEY by_owner (owner, job)) ENGINE=InnoDB;
                CREATE TABLE grades (job VARCHAR(20) NOT NULL, grade INT NOT NULL, PRIMARY KEY (job, grade));
                """, SqlParameters.None, several: true);
            foreach ((string sql, string expected) in new[]
            {
                ("SELECT ENGINE, TABLE_TYPE FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'cars'", "InnoDB,BASE TABLE"),
                ("SELECT DATA_TYPE, CHARACTER_MAXIMUM_LENGTH, IS_NULLABLE, COLUMN_TYPE FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'cars' AND COLUMN_NAME = 'owner'", "varchar,60,NO,varchar(60)"),
                ("SELECT COLUMN_NAME, COLUMN_KEY FROM information_schema.COLUMNS WHERE TABLE_NAME = 'cars' ORDER BY ORDINAL_POSITION", "id,PRI / owner,MUL / plate,UNI / data, / job, / km,"),
                ("SELECT DATA_TYPE, NUMERIC_PRECISION, NUMERIC_SCALE FROM information_schema.COLUMNS WHERE TABLE_NAME = 'cars' AND COLUMN_NAME IN ('id', 'owner', 'km') ORDER BY ORDINAL_POSITION", "int,10,0 / varchar,null,null / decimal,10,2"),
                ("SELECT EXTRA FROM information_schema.COLUMNS WHERE TABLE_NAME = 'cars' AND COLUMN_NAME = 'id'", "auto_increment"),
                ("SELECT TABLE_NAME, COLUMN_NAME FROM information_schema.COLUMNS WHERE DATA_TYPE = 'varchar' AND COLUMN_NAME IN ('owner', 'identifier') AND TABLE_NAME IN (SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_TYPE = 'BASE TABLE')", "cars,owner"),
                ("SELECT INDEX_NAME, NON_UNIQUE, SEQ_IN_INDEX, COLUMN_NAME FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'cars' ORDER BY INDEX_NAME, SEQ_IN_INDEX", "PRIMARY,0,1,id / by_owner,1,1,owner / by_owner,1,2,job / plate,0,1,plate"),
                ("SELECT COLUMN_NAME FROM information_schema.STATISTICS WHERE TABLE_NAME = 'grades' AND INDEX_NAME = 'PRIMARY' ORDER BY SEQ_IN_INDEX", "job / grade"),
                ("SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_NAME = 'cars' AND COLUMN_NAME = 'job' AND SEQ_IN_INDEX = 1 AND SUB_PART IS NULL", "0"),
            })
                Assert.True(expected == Show(s.Run(sql, SqlParameters.None)), $"{s.About}\n{sql}\nexpected {expected}\ngot      {Show(s.Run(sql, SqlParameters.None))}");
            s.Run("ALTER TABLE cars ADD UNIQUE KEY `uq_cars_job_2` (`job`)", SqlParameters.None);
            Assert.Equal("1", Show(s.Run("SELECT COUNT(*) FROM (SELECT INDEX_NAME FROM information_schema.STATISTICS WHERE TABLE_NAME = 'cars' AND NON_UNIQUE = 0 GROUP BY INDEX_NAME HAVING COUNT(*) = 1 AND MAX(COLUMN_NAME) = 'job' AND SUM(SUB_PART IS NOT NULL) = 0) AS k", SqlParameters.None)));
        }
    }

    [Fact]
    public void FilesOfPhpMyAdmin_AndChangesOfTables()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("""
                START TRANSACTION;
                CREATE TABLE `items` (`id` int(11) NOT NULL, `name` varchar(50) NOT NULL, `weight` int(11) NOT NULL DEFAULT 1) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                INSERT INTO `items` (`id`, `name`, `weight`) VALUES (4, 'bread; and butter', 1), (9, 'water', 2);
                ALTER TABLE `items` ADD PRIMARY KEY (`id`), ADD UNIQUE KEY `name` (`name`);
                ALTER TABLE `items` MODIFY `id` int(11) NOT NULL AUTO_INCREMENT, AUTO_INCREMENT=10;
                COMMIT;
                """, SqlParameters.None, several: true);
            Assert.Equal(10, s.Run("INSERT INTO items (name) VALUES ('phone')", SqlParameters.None).InsertId);
            Assert.Throws<SqlException>(() => s.Run("INSERT INTO items (name) VALUES ('phone')", SqlParameters.None));
            s.Run("ALTER TABLE items ADD COLUMN label VARCHAR(20) NOT NULL AFTER name, ADD `rare` TINYINT(1) DEFAULT 0, ADD INDEX `w` (`weight`)", SqlParameters.None);
            s.Run("ALTER TABLE items CHANGE COLUMN label title VARCHAR(40) DEFAULT NULL, MODIFY COLUMN weight BIGINT", SqlParameters.None);
            Assert.Equal("phone,,no", Show(s.Run("SELECT name, title, rare FROM items WHERE id = 10", SqlParameters.None)));
            Assert.Throws<SqlException>(() => s.Run("ALTER TABLE items ADD COLUMN title INT", SqlParameters.None));
            s.Run("DROP INDEX w ON items", SqlParameters.None);
            s.Run("ALTER TABLE items DROP COLUMN title", SqlParameters.None);
            s.Run("TRUNCATE TABLE items", SqlParameters.None);
            Assert.Equal(0L, One(s, "SELECT COUNT(*) FROM items"));
            s.Run("DROP TABLE IF EXISTS items", SqlParameters.None);
        }
        ISqlSession lite = Sqlite();
        lite.Run("CREATE TABLE a (x INT)", SqlParameters.None);
        lite.Run("ALTER TABLE a ADD COLUMN IF NOT EXISTS x INT", SqlParameters.None);  // MariaDB says it, and MySQL does not
    }

    /// <summary>MODIFY and CHANGE: another type, another usual value, with a null or without it, and everything else as it was.</summary>
    [Fact]
    public void AColumnChanges_AndItsRowsItsKeysAndWhatPointsToItStay()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("""
                CREATE TABLE owners (id INT NOT NULL AUTO_INCREMENT, name VARCHAR(20) NOT NULL DEFAULT 'it\\''s', code INT DEFAULT NULL, km DECIMAL(10,2) NOT NULL DEFAULT 1.5, seen TIMESTAMP NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                    PRIMARY KEY (id), UNIQUE KEY by_name (name), KEY by_code (code));
                CREATE TABLE things (id INT PRIMARY KEY, owner INT, CONSTRAINT fk FOREIGN KEY (owner) REFERENCES owners (id) ON DELETE CASCADE);
                INSERT INTO owners (name, code) VALUES ('ana', 7), ('bea', NULL), ('cid', 9);
                INSERT INTO things VALUES (1, 1), (2, 2), (3, 2);
                DELETE FROM owners WHERE name = 'cid';
                """, SqlParameters.None, several: true);
            string Columns() => Show(s.Run("SELECT COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE, COLUMN_KEY FROM information_schema.COLUMNS WHERE TABLE_NAME = 'owners' AND COLUMN_NAME <> 'id' ORDER BY ORDINAL_POSITION", SqlParameters.None));
            s.Run("ALTER TABLE owners MODIFY COLUMN code VARCHAR(8) NULL DEFAULT '007', MODIFY `name` VARCHAR(90) NOT NULL", SqlParameters.None);
            Assert.Equal("name,varchar(90),NO,UNI / code,varchar(8),YES,MUL / km,decimal(10,2),NO, / seen,timestamp,YES,", Columns());
            Assert.Equal("1,ana,7 / 2,bea,null", Show(s.Run("SELECT id, name, code FROM owners ORDER BY id", SqlParameters.None)));
            Assert.Equal(1L, One(s, "SELECT COUNT(*) FROM owners WHERE code = '7'"));
            Assert.Equal(3L, One(s, "SELECT COUNT(*) FROM things"));  // the table was made again, and nobody lost what was theirs

            Assert.Equal(4, s.Run("INSERT INTO owners (name) VALUES ('dan')", SqlParameters.None).InsertId);  // the 3 was given already
            Assert.Equal("007", One(s, "SELECT code FROM owners WHERE id = 4"));
            Assert.Throws<SqlException>(() => s.Run("INSERT INTO owners (name) VALUES ('ana')", SqlParameters.None));
            Assert.Throws<SqlException>(() => s.Run("INSERT INTO things VALUES (9, 99)", SqlParameters.None));
            Assert.Throws<SqlException>(() => s.Run("ALTER TABLE owners MODIFY code VARCHAR(8) NOT NULL", SqlParameters.None));  // bea has none
            s.Run("UPDATE owners SET code = '' WHERE code IS NULL", SqlParameters.None);
            s.Run("ALTER TABLE owners MODIFY code VARCHAR(8) NOT NULL", SqlParameters.None);
            Assert.Throws<SqlException>(() => s.Run("UPDATE owners SET code = NULL WHERE id = 1", SqlParameters.None));

            s.Run("ALTER TABLE owners CHANGE code badge TEXT NULL, CHANGE COLUMN km metres INT NOT NULL DEFAULT 3", SqlParameters.None);
            Assert.Equal("name,varchar(90),NO,UNI / badge,text,YES,MUL / metres,int,NO, / seen,timestamp,YES,", Columns());
            s.Run("UPDATE owners SET seen = '2020-01-01 00:00:00' WHERE id = 1", SqlParameters.None);
            s.Run("UPDATE owners SET badge = 'x' WHERE id = 1", SqlParameters.None);
            Assert.Equal(1L, One(s, "SELECT seen > '2021-01-01' FROM owners WHERE id = 1"));  // it still writes the hour by itself
            s.Run("ALTER TABLE owners MODIFY seen DATETIME NULL", SqlParameters.None);
            s.Run("UPDATE owners SET seen = '2020-01-01 00:00:00' WHERE id = 1", SqlParameters.None);
            s.Run("UPDATE owners SET badge = 'y' WHERE id = 1", SqlParameters.None);
            Assert.Equal(0L, One(s, "SELECT seen > '2021-01-01' FROM owners WHERE id = 1"));  // and now it does not

            s.Run("DELETE FROM owners WHERE id = 2", SqlParameters.None);
            Assert.Equal("1", Show(s.Run("SELECT id FROM things", SqlParameters.None)));  // ON DELETE CASCADE
            Assert.Throws<SqlException>(() => s.Run("ALTER TABLE owners MODIFY nothing INT", SqlParameters.None));
            Assert.Throws<SqlException>(() => s.Run("ALTER TABLE nobody MODIFY a INT", SqlParameters.None));
            s.Run("DROP TABLE things", SqlParameters.None);
            s.Run("DROP TABLE owners", SqlParameters.None);
        }
    }

    [Fact]
    public void ANumberThatCounts_MayArriveLate_AndAQueryInTheMiddleOfATransactionGoesOn()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("CREATE TABLE late (id INT NOT NULL, name VARCHAR(20), PRIMARY KEY (id))", SqlParameters.None);
            s.Run("INSERT INTO late VALUES (5, 'a')", SqlParameters.None);
            s.Run("START TRANSACTION; INSERT INTO late VALUES (6, 'b'); ALTER TABLE late MODIFY id INT NOT NULL AUTO_INCREMENT; INSERT INTO late (name) VALUES ('c'); COMMIT", SqlParameters.None, several: true);
            Assert.Equal("5,a / 6,b / 7,c", Show(s.Run("SELECT id, name FROM late ORDER BY id", SqlParameters.None)));
            Assert.Equal("id,int,NO,PRI,auto_increment", string.Join(",", s.Run("SHOW COLUMNS FROM late LIKE 'id'", SqlParameters.None).Rows.Single() is var r ? [r[0], r[1]!.ToString()!.Split('(')[0], r[2], r[3], r[5]] : []));
            s.Run("DROP TABLE late", SqlParameters.None);
        }
    }

    [Fact]
    public void TheDatabase_IsAskedWithShowToo()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("CREATE TABLE shown (id INT NOT NULL AUTO_INCREMENT PRIMARY KEY, a VARCHAR(20) NOT NULL DEFAULT 'x', b TINYINT(1) DEFAULT NULL, UNIQUE KEY one (a), KEY two (b, a))", SqlParameters.None);
            Assert.Equal("a,varchar(20),NO,UNI,x, / b,tinyint(1),YES,MUL,null,", Show(s.Run("SHOW COLUMNS FROM `shown` WHERE Field <> 'id'", SqlParameters.None)).Replace("'x'", "x"));
            Assert.Equal(["Field", "Type", "Null", "Key", "Default", "Extra"], s.Run("DESCRIBE shown", SqlParameters.None).Columns);
            Assert.Equal("b", s.Run("DESCRIBE shown b", SqlParameters.None).Rows.Single()[0]);
            SqlAnswer keys = s.Run("SHOW INDEX FROM shown WHERE Key_name = 'two'", SqlParameters.None);
            Assert.Equal("b / a", string.Join(" / ", keys.Rows.Select(r => r[Array.IndexOf(keys.Columns!, "Column_name")])));
            Assert.Contains("shown", (string)s.Run("SHOW CREATE TABLE shown", SqlParameters.None).Rows.Single()[1]!);
            Assert.Single(s.Run("SHOW VARIABLES LIKE 'version'", SqlParameters.None).Rows);
            s.Run("DROP TABLE shown", SqlParameters.None);
        }
    }

    [Fact]
    public void FunctionsThatFewerUse_AnswerTheSame()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("CREATE TABLE j (id INT PRIMARY KEY, data JSON)", SqlParameters.None);
            s.Run("INSERT INTO j VALUES (1, '{\"job\": {\"name\": \"police\", \"grade\": 3}, \"bag\": [\"water\", \"bread\"]}')", SqlParameters.None);
            foreach ((string sql, string expected) in new[]
            {
                ("SELECT QUARTER('2026-05-09'), DAYNAME('2026-05-09'), MONTHNAME('2026-05-09'), TO_DAYS('1970-01-01'), DATE(FROM_DAYS(719528))", "2,Saturday,May,719528,1970-01-01"),
                ("SELECT WEEK('2026-01-03'), WEEK('2026-01-04'), WEEK('2026-01-01', 1), WEEK('2027-01-01', 1), WEEKOFYEAR('2027-01-01'), YEARWEEK('2026-01-01'), YEARWEEK('2027-01-01', 1)", "0,1,1,0,53,202552,202653"),
                ("SELECT CONCAT(SEC_TO_TIME(3725)), TIME_TO_SEC('01:02:05'), CONCAT(TIMEDIFF('2026-01-02 01:00:00', '2026-01-01 00:30:00')), CONCAT(MAKETIME(9, 5, 0)), TIME_FORMAT('14:05:09', '%h:%i %p')", "01:02:05,3725,24:30:00,09:05:00,02:05 PM"),
                ("SELECT DATE_FORMAT(STR_TO_DATE('31/12/2026 23:05', '%d/%m/%Y %H:%i'), '%Y-%m-%d %H:%i:%s'), STR_TO_DATE('nothing', '%d/%m/%Y'), DATE_FORMAT(MAKEDATE(2026, 60), '%Y-%m-%d')", "2026-12-31 23:05:00,null,2026-03-01"),
                ("SELECT DATE_FORMAT(ADDTIME('2026-01-01 10:00:00', '02:30:00'), '%H:%i'), CONCAT(SUBTIME('10:00:00', '00:30:00')), DATE_FORMAT(CONVERT_TZ('2026-01-01 10:00:00', '+00:00', '+02:00'), '%H:%i')", "12:30,09:30:00,12:00"),
                ("SELECT STRCMP('a', 'b'), INSERT('abcdef', 2, 3, 'X'), ASCII('A'), HEX(255), HEX('ab'), BIN(5), CONV('ff', 16, 10), CRC32('123456789')", "-1,aXef,65,FF,6162,101,255,3421780262"),
                ("SELECT FORMAT(1234567.891, 2), TO_BASE64('hey'), POSITION('l' IN 'hello'), LOCATE('l', 'hello', 4), TRIM(LEADING '0' FROM '007'), TRIM('  a '), TRIM(BOTH 'x' FROM 'xax')", "1,234,567.89,aGV5,3,4,7,a,a"),
                ("SELECT REGEXP_REPLACE('a1b22', '[0-9]+', '-'), REGEXP_LIKE('Police', '^pol'), REGEXP_SUBSTR('plate 4821', '[0-9]+'), SIGN(-4), LOG2(8), INET_ATON('10.0.0.1'), INET_NTOA(167772161), BIT_COUNT(7)", "a-b-,1,4821,-1,3,167772161,10.0.0.1,3"),
                ("SELECT data->>'$.job.name', data->'$.job.grade', JSON_LENGTH(data, '$.bag'), JSON_CONTAINS(data, '\"water\"', '$.bag'), JSON_CONTAINS_PATH(data, 'one', '$.none', '$.job') FROM j WHERE data->>'$.job.name' = 'police'", "police,3,2,1,1"),
                ("SELECT JSON_KEYS('{\"a\": 1}'), JSON_TYPE('[1]'), JSON_TYPE('2'), JSON_DEPTH('[[1]]'), JSON_UNQUOTE(JSON_SEARCH('{\"a\": [\"x\", \"y\"]}', 'one', 'y')), JSON_OVERLAPS('[1, 2]', '[2, 3]')", "[\"a\"],ARRAY,INTEGER,3,$.a[1],1"),
                ("SELECT JSON_EXTRACT(JSON_ARRAY_APPEND(data, '$.bag', 'phone'), '$.bag[2]') IS NOT NULL, JSON_LENGTH(JSON_MERGE_PRESERVE('[1]', '[2, 3]')), JSON_EXTRACT(JSON_MERGE_PATCH('{\"a\": 1}', '{\"a\": 2}'), '$.a'), JSON_EXTRACT(JSON_SET(data, '$.job', CAST('{\"name\": 4}' AS JSON)), '$.job.name') FROM j", "1,3,2,4"),
            })
                Assert.True(expected == Show(s.Run(sql, SqlParameters.None)), $"{s.About}\n{sql}\nexpected {expected}\ngot      {Show(s.Run(sql, SqlParameters.None))}");
            Assert.Throws<SqlException>(() => s.Run("SELECT JSON_LENGTH('[1]', 'a')", SqlParameters.None));
            s.Run("DROP TABLE j", SqlParameters.None);
        }
    }

    [Fact]
    public void WhatComesFromAPlayer_StaysAsText_AndAQueryIsOnlyOne()
    {
        foreach (ISqlSession s in Engines())
        {
            s.Run("CREATE TABLE t (id INT AUTO_INCREMENT PRIMARY KEY, v TEXT, b BLOB)", SqlParameters.None);
            foreach (string nasty in new[] { "'; DROP TABLE t; --", "\\'; DROP TABLE t; -- ", "\\", "a\0b", "\"`?:x@y", "%_\r\n\t\x1a", "ñ漢字🙂", "" })
            {
                s.Run("INSERT INTO t (v) VALUES (:v)", N(("v", nasty)));
                Assert.Equal(nasty, One(s, "SELECT v FROM t ORDER BY id DESC LIMIT 1"));
                Assert.Equal(1L, One(s, "SELECT COUNT(*) FROM t WHERE v = ? AND '?' = '?' /* ? */", nasty));
            }
            s.Run("INSERT INTO t (b) VALUES (?)", P(new byte[] { 0, 255, 39 }));
            Assert.Equal(new byte[] { 0, 255, 39 }, One(s, "SELECT b FROM t WHERE b IS NOT NULL"));
            Assert.Throws<SqlException>(() => s.Run("SELECT 1; DROP TABLE t", SqlParameters.None));
            Assert.Throws<SqlException>(() => s.Run("SELECT 'open", SqlParameters.None));
            Assert.Equal(null, One(s, "SELECT ?"));  // one that nobody gave
        }
    }

    [Theory]
    [InlineData("ATTACH DATABASE 'other.db' AS o")]
    [InlineData("VACUUM INTO 'copy.db'")]
    [InlineData("SELECT load_extension('evil')")]
    [InlineData("PRAGMA writable_schema = 1")]
    public void Sqlite_DoesNotReachOtherFiles(string sql) => Assert.Throws<SqlException>(() => Sqlite().Run(sql, SqlParameters.None));
}
