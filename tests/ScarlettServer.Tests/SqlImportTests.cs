using System.IO;
using System.Text;
using ScarlettServer.Services.Database;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A file of SQL goes in whole or not at all, with whatever it says itself about transactions.</summary>
[Collection("the MySQL of the tests")]
public sealed class SqlImportTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-import-{Guid.NewGuid():N}")).FullName;
    public void Dispose() => TestFolder.Delete(_dir);

    private SqliteSession Open()
    {
        var s = new SqliteSession(Path.Combine(_dir, "r.db"));
        s.Run("CREATE TABLE users (id INT PRIMARY KEY, name VARCHAR(50)); INSERT INTO users VALUES (1, 'ana')", SqlParameters.None, several: true);
        return s;
    }

    private static string All(ISqlSession s, string sql) => string.Join(",", s.Run(sql, SqlParameters.None).Rows.Select(r => string.Join(":", r)));
    private static string Tables(ISqlSession s) => All(s, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%' ORDER BY name");

    /// <summary>As the usual programs save it: with its own transaction, its locks, and the keys turned off.</summary>
    private const string Dump = """
        -- phpMyAdmin SQL Dump
        SET SQL_MODE = "NO_AUTO_VALUE_ON_ZERO";
        SET FOREIGN_KEY_CHECKS = 0;
        SET AUTOCOMMIT = 0;
        START TRANSACTION;
        INSERT INTO `users` (`id`, `name`) VALUES (2, 'it''s; COMMIT;');
        CREATE TABLE `cars` (`plate` varchar(12) NOT NULL, `owner` int(11) NOT NULL, KEY `owner` (`owner`), CONSTRAINT `fk` FOREIGN KEY (`owner`) REFERENCES `garages` (`id`)) ENGINE=InnoDB;
        LOCK TABLES `cars` WRITE;
        INSERT INTO `cars` VALUES ('AAA', 7), ('BBB', 7);
        UNLOCK TABLES;
        COMMIT;
        BEGIN;
        CREATE TABLE `garages` (`id` int(11) NOT NULL, PRIMARY KEY (`id`)) ENGINE=InnoDB;
        INSERT INTO `garages` VALUES (7);
        CREATE TABLE `fuel` (`id` int(11) NOT NULL) ENGINE=InnoDB;
        INSERT INTO `fuel` VALUES (1);
        ALTER TABLE `fuel` ADD PRIMARY KEY (`id`);
        COMMIT;
        """;

    [Fact]
    public void AFile_GoesInWhole()
    {
        using SqliteSession s = Open();
        SqlImport.Run(s, Dump);
        Assert.Equal("cars,fuel,garages,users", Tables(s));
        Assert.Equal("1:ana,2:it's; COMMIT;", All(s, "SELECT id, name FROM users ORDER BY id"));
        Assert.Equal("AAA,BBB", All(s, "SELECT plate FROM cars ORDER BY plate"));
        Assert.Equal("1", All(s, "PRAGMA foreign_keys"));  // turned off only for the file
        Assert.Throws<SqlException>(() => s.Run("INSERT INTO cars VALUES ('CCC', 99)", SqlParameters.None));
    }

    [Theory]
    [InlineData("INSERT INTO `nothing` VALUES (1);", "nothing")]
    [InlineData("INSERT INTO `users` VALUES (1, 'twice');", "UNIQUE")]
    [InlineData("THIS IS NOT SQL;", "syntax")]
    [InlineData("INSERT INTO `users` VALUES (9, 'never closed);", "never closed")]
    [InlineData("ROLLBACK;", "ROLLBACK")]
    public void AnErrorHalfWay_LeavesNothing_AndSaysWhere(string wrong, string said)
    {
        using SqliteSession s = Open();
        string message = Assert.Throws<SqlException>(() => SqlImport.Run(s, $"{Dump}\nDELETE FROM users WHERE id = 2;\n{wrong}\nCREATE TABLE later (x INT);")).Message;
        Assert.Contains(said, message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nothing of it was kept", message);
        Assert.Equal("users", Tables(s));
        Assert.Equal("1:ana", All(s, "SELECT id, name FROM users"));
        Assert.Equal("1", All(s, "PRAGMA foreign_keys"));
        s.Run("BEGIN", SqlParameters.None);  // and no transaction was left open
        s.Run("COMMIT", SqlParameters.None);
        SqlImport.Run(s, Dump);  // once it is corrected it goes in
        Assert.Equal("cars,fuel,garages,users", Tables(s));
    }

    [Fact]
    public void RowsWithoutTheirKey_AreNotKept_WhenTheFileDoesNotTurnTheKeysOff()
    {
        using SqliteSession s = Open();
        const string file = "CREATE TABLE a (id INT PRIMARY KEY); CREATE TABLE b (a INT, FOREIGN KEY (a) REFERENCES a (id)); INSERT INTO b VALUES (5);";
        Assert.Contains("FOREIGN KEY", Assert.Throws<SqlException>(() => SqlImport.Run(s, file)).Message);
        Assert.Equal("users", Tables(s));
        SqlImport.Run(s, file + "INSERT INTO a VALUES (5);");  // in whatever order they come
        Assert.Equal("5", All(s, "SELECT a FROM b"));
    }

    // ---------------------------------------------------------------- MySQL, that keeps by itself what changes its tables

    private static (MySqlWireTests.FakeMySql Server, List<string> Asked) Server(string fails, params string[] tables)
    {
        var server = new MySqlWireTests.FakeMySql("mysql_native_password", "p");
        var there = new List<string>(tables);
        static byte[] Field(string t) => [(byte)t.Length, .. Encoding.UTF8.GetBytes(t)];
        byte[] end = [0xFE, 0, 0, 2, 0];
        server.Answer = sql =>
        {
            if (sql.Contains(fails)) return [[0xFF, 0x28, 0x04, .. "#42000it is wrong"u8]];
            if (sql.StartsWith("CREATE TABLE `")) there.Add(sql.Split('`')[1]);
            if (sql.StartsWith("DROP TABLE")) there.Remove(sql.Split('`')[1]);
            if (!sql.StartsWith("SHOW TABLES")) return [[0, 1, 0, 2, 0, 0, 0]];
            return [[1], [.. Field("def"), .. Field(""), .. Field(""), .. Field(""), .. Field("t"), .. Field("t"), 12, 45, 0, .. BitConverter.GetBytes(99u), 253, 0, 0, 0, 0, 0], end, .. there.Select(Field), end];
        };
        return (server, there);
    }

    [Fact]
    public void InMySql_WhatTheFileMade_GoesAway()
    {
        (MySqlWireTests.FakeMySql server, List<string> there) = Server("ADD PRIMARY KEY", "users", "jobs");
        using (server)
        using (var s = new MySqlSession(server.Address("p")))
        {
            string file = Dump.Replace("INSERT INTO `users` (`id`, `name`) VALUES (2, 'it''s; COMMIT;');", "");
            string message = Assert.Throws<SqlException>(() => SqlImport.Run(s, file)).Message;
            Assert.Contains("it is wrong", message);
            Assert.Contains("ALTER TABLE `fuel`", message);
            Assert.Contains("nothing of it was kept", message);
            Assert.Equal(["users", "jobs"], there);
            Assert.Contains("ROLLBACK", server.Asked);
            // Its own transactions would cut ours, and its settings are not for the next one that asks.
            Assert.DoesNotContain(server.Asked, a => a.StartsWith("START") || a.StartsWith("BEGIN") || a.StartsWith("COMMIT") || a.StartsWith("LOCK") || a.StartsWith("UNLOCK"));
            Assert.False(s.Alive);
        }
    }

    [Fact]
    public void InMySql_WhatCannotBeUndone_IsSaid()
    {
        (MySqlWireTests.FakeMySql server, List<string> there) = Server("INTO `wrong`", "users", "jobs", "old");
        using (server)
        using (var s = new MySqlSession(server.Address("p")))
        {
            // The row of users is kept by the change that comes after it, and the one of jobs is not.
            const string file = "INSERT INTO `users` VALUES (2); DROP TABLE IF EXISTS `old`; DROP TABLE IF EXISTS `new`; CREATE TABLE `new` (x INT); INSERT INTO `new` VALUES (1); INSERT INTO `jobs` VALUES (3); INSERT INTO `wrong` VALUES (1);";
            string message = Assert.Throws<SqlException>(() => SqlImport.Run(s, file)).Message;
            Assert.DoesNotContain("nothing of it was kept", message);
            Assert.Contains("2 of its orders", message);
            Assert.Contains("INSERT INTO `users`", message);
            Assert.Contains("DROP TABLE IF EXISTS `old`", message);
            Assert.DoesNotContain("jobs", message);
            Assert.Equal(["users", "jobs"], there);
        }
    }

    [Fact]
    public void InMySql_AWholeFile_IsKeptAtTheEnd()
    {
        (MySqlWireTests.FakeMySql server, List<string> there) = Server("nothing fails", "users");
        using (server)
        using (var s = new MySqlSession(server.Address("p")))
        {
            SqlImport.Run(s, Dump);
            Assert.Equal(["users", "cars", "garages", "fuel"], there);
            int asked = server.Asked.IndexOf("SET autocommit = 0");
            Assert.True(asked >= 0 && asked < server.Asked.FindIndex(a => a.StartsWith("INSERT")));
            Assert.Equal("COMMIT", server.Asked[^1]);
            Assert.False(s.Alive);  // the next one starts with its own settings
        }
    }

    /// <summary>As in <see cref="DatabaseTests"/>: only when SCARLETT_TEST_MYSQL has the address of an empty one.</summary>
    [Fact]
    public void InARealMySql_TheSame()
    {
        if (Environment.GetEnvironmentVariable("SCARLETT_TEST_MYSQL") is not { Length: > 0 } address) return;
        MySqlSession Enter() => new(MySqlAddress.Parse(address));
        void Import(string file) { using MySqlSession s = Enter(); SqlImport.Run(s, file); }
        string Ask(string sql) { using MySqlSession s = Enter(); return All(s, sql); }
        using (MySqlSession s = Enter())
            foreach (object?[] table in s.Run("SHOW TABLES", SqlParameters.None).Rows) s.Run($"SET FOREIGN_KEY_CHECKS = 0; DROP TABLE `{table[0]}`", SqlParameters.None, several: true);
        using (MySqlSession s = Enter())
            s.Run("CREATE TABLE users (id INT PRIMARY KEY, name VARCHAR(50)) ENGINE=InnoDB; INSERT INTO users VALUES (1, 'ana')", SqlParameters.None, several: true);

        string only = Dump.Replace("INSERT INTO `users` (`id`, `name`) VALUES (2, 'it''s; COMMIT;');", "");
        string message = Assert.Throws<SqlException>(() => Import(only + "INSERT INTO users VALUES (3, 'x'); INSERT INTO nothing VALUES (1);")).Message;
        Assert.Contains("nothing of it was kept", message);
        Assert.Equal("users", Ask("SHOW TABLES"));
        Assert.Equal("1:ana", Ask("SELECT id, name FROM users"));

        message = Assert.Throws<SqlException>(() => Import(Dump + "INSERT INTO users VALUES (3, 'x'); INSERT INTO nothing VALUES (1);")).Message;
        Assert.Contains("1 of its orders", message);
        Assert.Equal("users", Ask("SHOW TABLES"));
        Assert.Equal("1:ana,2:it's; COMMIT;", Ask("SELECT id, name FROM users ORDER BY id"));  // as the message says

        Import(only);
        Assert.Equal("cars,fuel,garages,users", Ask("SHOW TABLES"));
        Assert.Equal("AAA,BBB", Ask("SELECT plate FROM cars ORDER BY plate"));
        using (MySqlSession s = Enter()) s.Run("DROP TABLE cars, garages, fuel, users", SqlParameters.None);
    }
}
