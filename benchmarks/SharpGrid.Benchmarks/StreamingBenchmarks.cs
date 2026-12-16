using System.Data;
using System.Data.Common;
using System.Globalization;
using BenchmarkDotNet.Attributes;
using SharpGrid.Core.Buffers;
using SharpGrid.Core.Execution;
using SharpGrid.Providers.Sqlite;

namespace SharpGrid.Benchmarks;

[MemoryDiagnoser]
public class StreamingBenchmarks
{
    private const int RowCount = 10_000;
    private DbConnection _connection = null!;
    private QueryExecutor _executor = null!;

    [GlobalSetup]
    public void Setup()
    {
        SqliteProvider provider = new();
        _connection = provider.CreateConnection("Data Source=:memory:");
        _connection.Open();

        using DbCommand create = _connection.CreateCommand();
        create.CommandText = "CREATE TABLE bench_rows (id INTEGER PRIMARY KEY, val REAL NOT NULL, name TEXT NOT NULL);";
        create.ExecuteNonQuery();

        using DbTransaction tx = _connection.BeginTransaction();
        using DbCommand insert = _connection.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = "INSERT INTO bench_rows (id, val, name) VALUES ($id, $val, $name);";

        DbParameter pId = insert.CreateParameter();
        pId.ParameterName = "$id";
        insert.Parameters.Add(pId);

        DbParameter pVal = insert.CreateParameter();
        pVal.ParameterName = "$val";
        insert.Parameters.Add(pVal);

        DbParameter pName = insert.CreateParameter();
        pName.ParameterName = "$name";
        insert.Parameters.Add(pName);

        for (int i = 1; i <= RowCount; i++)
        {
            pId.Value = i;
            pVal.Value = i * 0.5;
            pName.Value = string.Create(CultureInfo.InvariantCulture, $"item-{i}");
            insert.ExecuteNonQuery();
        }

        tx.Commit();
        _executor = new QueryExecutor();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _connection.Dispose();
    }

    [Benchmark(Baseline = true)]
    public async Task<int> NaiveBoxedRows()
    {
        List<object?[]> rows = new(RowCount);
        await using DbCommand cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT id, val, name FROM bench_rows;";

        await using DbDataReader reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess).ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            object?[] row = new object?[3];
            row[0] = reader.GetValue(0);
            row[1] = reader.GetValue(1);
            row[2] = reader.GetValue(2);
            rows.Add(row);
        }

        return rows.Count;
    }

    [Benchmark]
    public async Task<int> ColumnarStreaming()
    {
        int total = 0;
        await foreach (ResultChunk chunk in _executor.ExecuteStreamingAsync(
            _connection,
            "SELECT id, val, name FROM bench_rows;",
            new QueryExecutionOptions(ChunkSize: 1024, MaxRows: RowCount)).ConfigureAwait(false))
        {
            total += chunk.RowCount;
        }

        return total;
    }
}
