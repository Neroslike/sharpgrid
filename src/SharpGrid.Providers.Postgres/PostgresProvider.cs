using System.Data;
using System.Data.Common;
using Npgsql;
using SharpGrid.Core.Abstractions;
using SharpGrid.Core.Models;

namespace SharpGrid.Providers.Postgres;

public sealed class PostgresProvider : IDatabaseProvider
{
    public string ProviderId => "postgres";

    public string DisplayName => "PostgreSQL";

    public DbConnection CreateConnection(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return new NpgsqlConnection(connectionString);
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

        List<(string Schema, string Name, string Kind)> tableEntries = [];
        await using (DbCommand tablesCmd = connection.CreateCommand())
        {
            tablesCmd.CommandText = PostgresSchemaQueries.TablesSql;
            await using DbDataReader reader = await tablesCmd
                .ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                string schema = reader.GetString(0);
                string name = reader.GetString(1);
                string kind = PostgresSchemaQueries.NormalizeTableKind(reader.GetString(2));
                tableEntries.Add((schema, name, kind));
            }
        }

        Dictionary<(string Schema, string Name), List<ColumnSchemaInfo>> columnsByTable = [];
        await using (DbCommand colsCmd = connection.CreateCommand())
        {
            colsCmd.CommandText = PostgresSchemaQueries.ColumnsSql;
            await using DbDataReader reader = await colsCmd
                .ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                string schema = reader.GetString(0);
                string table = reader.GetString(1);
                string colName = reader.GetString(2);
                string dataType = reader.GetString(3);
                bool isNullable = reader.GetBoolean(4);
                bool isPrimaryKey = reader.GetBoolean(5);

                (string Schema, string Name) key = (schema, table);
                if (!columnsByTable.TryGetValue(key, out List<ColumnSchemaInfo>? list))
                {
                    list = [];
                    columnsByTable[key] = list;
                }

                list.Add(new ColumnSchemaInfo(colName, dataType, isNullable, isPrimaryKey));
            }
        }

        List<TableInfo> tables = new(tableEntries.Count);
        foreach ((string schema, string name, string kind) in tableEntries)
        {
            IReadOnlyList<ColumnSchemaInfo> cols = columnsByTable.TryGetValue((schema, name), out List<ColumnSchemaInfo>? found)
                ? found
                : Array.Empty<ColumnSchemaInfo>();
            tables.Add(new TableInfo(schema, name, kind, cols));
        }

        return new SchemaSnapshot(ProviderId, tables, DateTimeOffset.UtcNow);
    }
}
