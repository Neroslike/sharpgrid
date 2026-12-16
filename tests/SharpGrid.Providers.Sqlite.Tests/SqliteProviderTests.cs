using System.Data.Common;
using SharpGrid.Core.Buffers;
using SharpGrid.Core.Execution;
using SharpGrid.Core.Models;
using Xunit;

namespace SharpGrid.Providers.Sqlite.Tests;

public sealed class SqliteProviderTests
{
    [Fact]
    public async Task ExecuteStreamingAsync_StreamsMultipleChunksWithMixedTypesAndNulls()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        SqliteProvider provider = new();
        await using DbConnection connection = provider.CreateConnection("Data Source=:memory:");
        await connection.OpenAsync(ct);

        await ExecuteNonQueryAsync(connection, """
            CREATE TABLE items (
                id INTEGER PRIMARY KEY,
                label TEXT,
                weight REAL
            );
            """, ct);

        await using (DbTransaction tx = await connection.BeginTransactionAsync(ct))
        {
            await using DbCommand insert = connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = "INSERT INTO items (id, label, weight) VALUES ($id, $label, $weight);";

            DbParameter pId = insert.CreateParameter();
            pId.ParameterName = "$id";
            insert.Parameters.Add(pId);

            DbParameter pLabel = insert.CreateParameter();
            pLabel.ParameterName = "$label";
            insert.Parameters.Add(pLabel);

            DbParameter pWeight = insert.CreateParameter();
            pWeight.ParameterName = "$weight";
            insert.Parameters.Add(pWeight);

            for (int i = 1; i <= 2500; i++)
            {
                pId.Value = i;
                pLabel.Value = i % 5 == 0 ? DBNull.Value : $"row-{i}";
                pWeight.Value = i % 7 == 0 ? DBNull.Value : i * 1.5;
                await insert.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
        }

        QueryExecutor executor = new();
        QueryExecutionOptions options = new(ChunkSize: 512, MaxRows: 10_000);

        List<ResultChunk> chunks = [];
        await foreach (ResultChunk chunk in executor.ExecuteStreamingAsync(
            connection,
            "SELECT id, label, weight FROM items ORDER BY id;",
            options,
            ct))
        {
            chunks.Add(chunk);
        }

        Assert.Equal(5, chunks.Count);
        Assert.Equal(512, chunks[0].RowCount);
        Assert.Equal(452, chunks[^1].RowCount);
        Assert.Equal(2500, chunks.Sum(c => c.RowCount));

        Assert.IsType<Int64ColumnBuffer>(chunks[0].Buffers[0]);
        Assert.IsType<StringColumnBuffer>(chunks[0].Buffers[1]);
        Assert.IsType<DoubleColumnBuffer>(chunks[0].Buffers[2]);

        // Row index 4 is id=5 -> label should be NULL
        Assert.True(chunks[0].Buffers[1].IsNull(4));
        Assert.Equal("NULL", chunks[0].Buffers[1].FormatValue(4));
        Assert.Equal("5", chunks[0].Buffers[0].FormatValue(4));
    }

    [Fact]
    public async Task ExecuteStreamingAsync_RespectsMaxRowsAndCancellation()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        SqliteProvider provider = new();
        await using DbConnection connection = provider.CreateConnection("Data Source=:memory:");
        await connection.OpenAsync(ct);

        await ExecuteNonQueryAsync(connection, """
            CREATE TABLE seq (n INTEGER PRIMARY KEY);
            WITH RECURSIVE cnt(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM cnt WHERE x < 200)
            INSERT INTO seq(n) SELECT x FROM cnt;
            """, ct);

        QueryExecutor executor = new();
        int totalRows = 0;

        await foreach (ResultChunk chunk in executor.ExecuteStreamingAsync(
            connection,
            "SELECT n FROM seq ORDER BY n;",
            new QueryExecutionOptions(ChunkSize: 20, MaxRows: 55),
            ct))
        {
            totalRows += chunk.RowCount;
        }

        Assert.Equal(55, totalRows);

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (ResultChunk _ in executor.ExecuteStreamingAsync(
                connection,
                "SELECT n FROM seq;",
                new QueryExecutionOptions(ChunkSize: 10),
                cts.Token))
            {
            }
        });
    }

    [Fact]
    public async Task GetSchemaAsync_ReturnsTablesViewsAndColumns()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        SqliteProvider provider = new();
        await using DbConnection connection = provider.CreateConnection("Data Source=:memory:");
        await connection.OpenAsync(ct);

        await ExecuteNonQueryAsync(connection, """
            CREATE TABLE accounts (
                id INTEGER PRIMARY KEY,
                email TEXT NOT NULL,
                balance REAL
            );
            CREATE VIEW active_accounts AS
            SELECT id, email FROM accounts;
            """, ct);

        SchemaSnapshot snapshot = await provider.GetSchemaAsync(connection, ct);

        Assert.Equal("sqlite", snapshot.ProviderId);
        Assert.Equal(2, snapshot.Tables.Count);

        TableInfo accounts = snapshot.Tables.Single(t => t.Name == "accounts");
        Assert.Equal("table", accounts.Kind);
        Assert.Equal(3, accounts.Columns.Count);
        Assert.True(accounts.Columns[0].IsPrimaryKey);
        Assert.False(accounts.Columns[1].IsNullable);
        Assert.True(accounts.Columns[2].IsNullable);

        TableInfo view = snapshot.Tables.Single(t => t.Name == "active_accounts");
        Assert.Equal("view", view.Kind);
    }

    private static async Task ExecuteNonQueryAsync(DbConnection connection, string sql, CancellationToken ct)
    {
        await using DbCommand cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
