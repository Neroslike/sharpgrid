using System.Data;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using SharpGrid.Core.Abstractions;
using SharpGrid.Core.Models;

namespace SharpGrid.Providers.Sqlite;

public sealed class SqliteProvider : IDatabaseProvider
{
    public string ProviderId => "sqlite";

    public string DisplayName => "SQLite";

    public DbConnection CreateConnection(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return new SqliteConnection(connectionString);
    }

    public async Task<SchemaSnapshot> GetSchemaAsync(
        DbConnection connection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        List<(string Name, string Kind)> tableEntries = [];

        await using (DbCommand tablesCmd = connection.CreateCommand())
        {
            tablesCmd.CommandText = """
                SELECT name, type
                FROM sqlite_master
                WHERE type IN ('table', 'view')
                  AND name NOT LIKE 'sqlite_%'
                ORDER BY name;
                """;

            await using DbDataReader reader = await tablesCmd
                .ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                string name = reader.GetString(0);
                string kind = reader.GetString(1);
                tableEntries.Add((name, kind));
            }
        }

        List<TableInfo> tables = new(tableEntries.Count);
        foreach ((string name, string kind) in tableEntries)
        {
            List<ColumnSchemaInfo> columns = await ReadColumnsAsync(connection, name, cancellationToken)
                .ConfigureAwait(false);
            tables.Add(new TableInfo("main", name, kind, columns));
        }

        return new SchemaSnapshot(ProviderId, tables, DateTimeOffset.UtcNow);
    }

    private static async Task<List<ColumnSchemaInfo>> ReadColumnsAsync(
        DbConnection connection,
        string tableName,
        CancellationToken cancellationToken)
    {
        string escapedName = tableName.Replace("\"", "\"\"", StringComparison.Ordinal);
        List<ColumnSchemaInfo> columns = [];

        await using DbCommand pragmaCmd = connection.CreateCommand();
        pragmaCmd.CommandText = $"PRAGMA table_info(\"{escapedName}\");";

        await using DbDataReader reader = await pragmaCmd
            .ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            string colName = reader.GetString(1);
            string dataType = reader.IsDBNull(2) ? "ANY" : reader.GetString(2);
            if (string.IsNullOrWhiteSpace(dataType))
            {
                dataType = "ANY";
            }

            bool notNull = reader.GetInt64(3) != 0;
            bool isPrimaryKey = reader.GetInt64(5) > 0;

            columns.Add(new ColumnSchemaInfo(
                Name: colName,
                DataType: dataType,
                IsNullable: !notNull,
                IsPrimaryKey: isPrimaryKey));
        }

        return columns;
    }
}
