using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using SharpGrid.Core.Abstractions;
using SharpGrid.Core.Buffers;
using SharpGrid.Core.Execution;
using SharpGrid.Core.Models;
using SharpGrid.Providers.Postgres;
using SharpGrid.Providers.Sqlite;

if (args.Length == 1 && args[0] == "--smoke-test")
{
    return await RunSmokeTestAsync().ConfigureAwait(false);
}

string providerId = "sqlite";
string? connectionString = null;
string? sql = null;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--provider" when i + 1 < args.Length:
            providerId = args[++i];
            break;
        case "--conn" when i + 1 < args.Length:
            connectionString = args[++i];
            break;
        case "--sql" when i + 1 < args.Length:
            sql = args[++i];
            break;
        case "--help":
        case "-h":
            PrintUsage();
            return 0;
    }
}

if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(sql))
{
    PrintUsage();
    return 1;
}

IDatabaseProvider provider = ResolveProvider(providerId);
QueryExecutor executor = new();
int totalRows = 0;
bool printedHeader = false;

await foreach (ResultChunk chunk in executor.ExecuteStreamingAsync(provider, connectionString, sql).ConfigureAwait(false))
{
    if (!printedHeader)
    {
        Console.WriteLine(FormatHeader(chunk.Columns));
        printedHeader = true;
    }

    StringBuilder sb = new();
    for (int row = 0; row < chunk.RowCount; row++)
    {
        sb.Clear();
        for (int col = 0; col < chunk.Buffers.Count; col++)
        {
            if (col > 0)
            {
                sb.Append(" | ");
            }

            sb.Append(chunk.Buffers[col].FormatValue(row));
        }

        Console.WriteLine(sb.ToString());
    }

    totalRows += chunk.RowCount;
}

Console.Error.WriteLine($"Returned {totalRows} row(s).");
return 0;

static void PrintUsage()
{
    Console.WriteLine("Usage:");
    Console.WriteLine("  SharpGrid.Cli --smoke-test");
    Console.WriteLine("  SharpGrid.Cli --provider sqlite|postgres --conn \"<conn>\" --sql \"<sql>\"");
}

static IDatabaseProvider ResolveProvider(string providerId)
{
    return providerId.ToLowerInvariant() switch
    {
        "sqlite" => new SqliteProvider(),
        "postgres" => new PostgresProvider(),
        _ => throw new ArgumentException($"Unsupported provider '{providerId}'. Expected 'sqlite' or 'postgres'.")
    };
}

static string FormatHeader(IReadOnlyList<ColumnMetadata> columns)
{
    StringBuilder sb = new();
    for (int i = 0; i < columns.Count; i++)
    {
        if (i > 0)
        {
            sb.Append(" | ");
        }

        sb.Append(columns[i].Name);
    }

    return sb.ToString();
}

static async Task<int> RunSmokeTestAsync()
{
    const int expectedRows = 10_000;
    SqliteProvider provider = new();
    await using DbConnection connection = provider.CreateConnection("Data Source=:memory:");
    await connection.OpenAsync().ConfigureAwait(false);

    await using (DbCommand createCmd = connection.CreateCommand())
    {
        createCmd.CommandText = """
            CREATE TABLE tasks (
                id INTEGER PRIMARY KEY,
                title TEXT NOT NULL,
                score REAL NOT NULL
            );
            """;
        await createCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    await using (DbTransaction tx = await connection.BeginTransactionAsync().ConfigureAwait(false))
    {
        await using DbCommand insertCmd = connection.CreateCommand();
        insertCmd.Transaction = tx;
        insertCmd.CommandText = "INSERT INTO tasks (id, title, score) VALUES ($id, $title, $score);";

        DbParameter idParam = insertCmd.CreateParameter();
        idParam.ParameterName = "$id";
        insertCmd.Parameters.Add(idParam);

        DbParameter titleParam = insertCmd.CreateParameter();
        titleParam.ParameterName = "$title";
        insertCmd.Parameters.Add(titleParam);

        DbParameter scoreParam = insertCmd.CreateParameter();
        scoreParam.ParameterName = "$score";
        insertCmd.Parameters.Add(scoreParam);

        for (int i = 1; i <= expectedRows; i++)
        {
            idParam.Value = i;
            titleParam.Value = string.Create(CultureInfo.InvariantCulture, $"task-{i}");
            scoreParam.Value = i * 0.25;
            await insertCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        await tx.CommitAsync().ConfigureAwait(false);
    }

    SchemaSnapshot schema = await provider.GetSchemaAsync(connection).ConfigureAwait(false);
    if (schema.Tables.Count != 1 || schema.Tables[0].Name != "tasks" || schema.Tables[0].Columns.Count != 3)
    {
        Console.Error.WriteLine($"Schema assertion failed: found {schema.Tables.Count} table(s).");
        return 2;
    }

    QueryExecutor executor = new();
    QueryExecutionOptions options = new(ChunkSize: 1024, MaxRows: expectedRows);
    Stopwatch sw = Stopwatch.StartNew();

    int streamedRows = 0;
    int chunkCount = 0;

    await foreach (ResultChunk chunk in executor.ExecuteStreamingAsync(
        connection,
        "SELECT id, title, score FROM tasks ORDER BY id;",
        options).ConfigureAwait(false))
    {
        streamedRows += chunk.RowCount;
        chunkCount++;
    }

    sw.Stop();

    if (streamedRows != expectedRows)
    {
        Console.Error.WriteLine($"Row count assertion failed: expected {expectedRows}, got {streamedRows}.");
        return 3;
    }

    double rowsPerSec = streamedRows / Math.Max(sw.Elapsed.TotalSeconds, 0.0001);
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"SMOKE_OK rows={streamedRows} chunks={chunkCount} tables={schema.Tables.Count} elapsed_ms={sw.Elapsed.TotalMilliseconds:F2} rows_per_sec={rowsPerSec:F0}"));
    return 0;
}
