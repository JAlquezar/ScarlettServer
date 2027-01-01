namespace ScarlettServer.Services.Database;

/// <summary>
/// What a resource finds when it asks the database about itself. The ones of FiveM read the INFORMATION_SCHEMA of MySQL to know if a
/// table, a column or an index is there before they make it; <see cref="MySqlToSqlite"/> sends those questions to these views.
/// </summary>
public static class SqliteSchema
{
    public static readonly string[] Views =
    [
        """
        CREATE TEMP VIEW scarlett_schema_tables AS
        SELECT 'def' AS TABLE_CATALOG, 'scarlett' AS TABLE_SCHEMA, name AS TABLE_NAME, CASE type WHEN 'table' THEN 'BASE TABLE' ELSE 'VIEW' END AS TABLE_TYPE,
            'InnoDB' AS ENGINE, 'Dynamic' AS ROW_FORMAT, 'utf8mb4_unicode_ci' AS TABLE_COLLATION, '' AS TABLE_COMMENT
        FROM main.sqlite_master WHERE type IN ('table', 'view') AND name NOT LIKE 'sqlite%'
        """,
        // The type keeps its size: varchar(60). What MySQL calls DATA_TYPE is that without the size.
        """
        CREATE TEMP VIEW scarlett_schema_columns AS
        SELECT 'def' AS TABLE_CATALOG, 'scarlett' AS TABLE_SCHEMA, m.name AS TABLE_NAME, c.name AS COLUMN_NAME, c.cid + 1 AS ORDINAL_POSITION,
            CASE WHEN upper(c.dflt_value) = 'NULL' THEN NULL WHEN c.dflt_value LIKE '''%''' THEN replace(substr(c.dflt_value, 2, length(c.dflt_value) - 2), '''''', '''') ELSE c.dflt_value END AS COLUMN_DEFAULT,
            CASE WHEN c."notnull" OR c.pk THEN 'NO' ELSE 'YES' END AS IS_NULLABLE,
            CASE WHEN c.type LIKE 'integer%' THEN 'int' ELSE lower(replace(CASE WHEN instr(c.type, '(') THEN substr(c.type, 1, instr(c.type, '(') - 1) ELSE c.type END, '_text', '')) END AS DATA_TYPE,
            CASE WHEN c.type = 'INTEGER' THEN 'int' ELSE lower(replace(c.type, '_text', '')) END AS COLUMN_TYPE,
            CASE WHEN c.type LIKE '%char(%' THEN CAST(substr(c.type, instr(c.type, '(') + 1) AS INTEGER) END AS CHARACTER_MAXIMUM_LENGTH,
            CASE WHEN c.type LIKE 'decimal(%' OR c.type LIKE 'numeric(%' THEN CAST(substr(c.type, instr(c.type, '(') + 1) AS INTEGER) WHEN c.type LIKE 'decimal%' OR c.type LIKE 'numeric%' THEN 10
                WHEN c.type LIKE 'tinyint%' THEN 3 WHEN c.type LIKE 'smallint%' THEN 5 WHEN c.type LIKE 'mediumint%' THEN 7 WHEN c.type LIKE 'bigint%' THEN 19 WHEN c.type LIKE 'int%' THEN 10
                WHEN c.type LIKE 'float%' THEN 12 WHEN c.type LIKE 'double%' THEN 22 END AS NUMERIC_PRECISION,
            CASE WHEN (c.type LIKE 'decimal(%' OR c.type LIKE 'numeric(%') AND instr(c.type, ',') THEN CAST(trim(substr(c.type, instr(c.type, ',') + 1)) AS INTEGER)
                WHEN c.type LIKE 'decimal%' OR c.type LIKE 'numeric%' OR c.type LIKE '%int%' THEN 0 END AS NUMERIC_SCALE,
            CASE WHEN c.type LIKE '%char%' OR c.type LIKE '%text%' THEN 'utf8mb4' END AS CHARACTER_SET_NAME,
            CASE WHEN c.type LIKE '%char%' OR c.type LIKE '%text%' THEN 'utf8mb4_unicode_ci' END AS COLLATION_NAME,
            CASE WHEN c.pk THEN 'PRI' WHEN EXISTS (SELECT 1 FROM pragma_index_list(m.name) l JOIN pragma_index_info(l.name) i WHERE i.name = c.name AND i.seqno = 0 AND l."unique") THEN 'UNI'
                WHEN EXISTS (SELECT 1 FROM pragma_index_list(m.name) l JOIN pragma_index_info(l.name) i WHERE i.name = c.name AND i.seqno = 0) THEN 'MUL' ELSE '' END AS COLUMN_KEY,
            CASE WHEN c.pk AND m.sql LIKE '%AUTOINCREMENT%' THEN 'auto_increment' ELSE '' END AS EXTRA, '' AS COLUMN_COMMENT
        FROM main.sqlite_master m JOIN pragma_table_info(m.name) c WHERE m.type IN ('table', 'view') AND m.name NOT LIKE 'sqlite%'
        """,
        // An index has the name of its table in front, because in SQLite two tables cannot have indexes with the same name. The ones that were
        // made with the table have no name of their own: they get the one of their first column, which is what MySQL calls them by itself.
        """
        CREATE TEMP VIEW scarlett_schema_statistics AS
        SELECT 'def' AS TABLE_CATALOG, 'scarlett' AS TABLE_SCHEMA, m.name AS TABLE_NAME, CASE WHEN l."unique" THEN 0 ELSE 1 END AS NON_UNIQUE, 'scarlett' AS INDEX_SCHEMA,
            CASE WHEN l.origin = 'pk' THEN 'PRIMARY' WHEN lower(substr(l.name, 1, length(m.name) + 1)) = lower(m.name || '_') THEN substr(l.name, length(m.name) + 2)
                WHEN l.name LIKE 'sqlite_autoindex%' THEN (SELECT f.name FROM pragma_index_info(l.name) f WHERE f.seqno = 0) ELSE l.name END AS INDEX_NAME,
            i.seqno + 1 AS SEQ_IN_INDEX, i.name AS COLUMN_NAME, 'A' AS COLLATION, NULL AS CARDINALITY, NULL AS SUB_PART, 'BTREE' AS INDEX_TYPE
        FROM main.sqlite_master m JOIN pragma_index_list(m.name) l JOIN pragma_index_info(l.name) i WHERE m.type = 'table' AND m.name NOT LIKE 'sqlite%'
        UNION ALL
        SELECT 'def', 'scarlett', m.name, 0, 'scarlett', 'PRIMARY', c.pk, c.name, 'A', NULL, NULL, 'BTREE'
        FROM main.sqlite_master m JOIN pragma_table_info(m.name) c
        WHERE m.type = 'table' AND m.name NOT LIKE 'sqlite%' AND c.pk > 0 AND NOT EXISTS (SELECT 1 FROM pragma_index_list(m.name) l WHERE l.origin = 'pk')
        """,
        """
        CREATE TEMP VIEW scarlett_schema_key_column_usage AS
        SELECT 'scarlett' AS CONSTRAINT_SCHEMA, m.name || '_ibfk_' || (f.id + 1) AS CONSTRAINT_NAME, 'scarlett' AS TABLE_SCHEMA, m.name AS TABLE_NAME, f."from" AS COLUMN_NAME,
            f.seq + 1 AS ORDINAL_POSITION, 'scarlett' AS REFERENCED_TABLE_SCHEMA, f."table" AS REFERENCED_TABLE_NAME, f."to" AS REFERENCED_COLUMN_NAME
        FROM main.sqlite_master m JOIN pragma_foreign_key_list(m.name) f WHERE m.type = 'table'
        UNION ALL
        SELECT TABLE_SCHEMA, INDEX_NAME, TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, SEQ_IN_INDEX, NULL, NULL, NULL FROM scarlett_schema_statistics WHERE NON_UNIQUE = 0
        """,
    ];
}
