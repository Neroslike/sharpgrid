using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Runtime.CompilerServices;

using SharpGrid.Core.Abstractions;
using SharpGrid.Core.Buffers;
using SharpGrid.Core.Models;

namespace SharpGrid.Core.Execution;

public sealed class QueryExecutor
{
    private readonly QueryExecutionOptions _defaultOptions;

    public QueryExecutor()
        : this(defaultOptions: null)
    {
    }

    public QueryExecutor(QueryExecutionOptions? defaultOptions)
    {
        _defaultOptions = defaultOptions ?? new QueryExecutionOptions();
    }

    public async IAsyncEnumerable<ResultChunk> ExecuteStreamingAsync(
        IDatabaseProvider provider,
        string connectionString,
        string sql,
        QueryExecutionOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);

        QueryExecutionOptions resolvedOptions = options ?? _defaultOptions;
        ArgumentOutOfRangeException.ThrowIfLessThan(resolvedOptions.ChunkSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(resolvedOptions.MaxRows, 1);

        await using DbConnection connection = provider.CreateConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await foreach (ResultChunk chunk in ExecuteStreamingAsync(connection, sql, resolvedOptions, cancellationToken)
            .ConfigureAwait(false))
        {
            yield return chunk;
        }
    }

    public async IAsyncEnumerable<ResultChunk> ExecuteStreamingAsync(
        DbConnection openConnection,
        string sql,
        QueryExecutionOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(openConnection);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);

        QueryExecutionOptions resolvedOptions = options ?? _defaultOptions;
        ArgumentOutOfRangeException.ThrowIfLessThan(resolvedOptions.ChunkSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(resolvedOptions.MaxRows, 1);

        if (openConnection.State != ConnectionState.Open)
        {
            await openConnection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        Stopwatch stopwatch = Stopwatch.StartNew();

        await using DbCommand command = openConnection.CreateCommand();
        command.CommandText = sql;
        if (resolvedOptions.CommandTimeout is TimeSpan timeout)
        {
            command.CommandTimeout = (int)Math.Ceiling(timeout.TotalSeconds);
        }

        await using DbDataReader reader = await command
            .ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken)
            .ConfigureAwait(false);

        int fieldCount = reader.FieldCount;
        if (fieldCount == 0)
        {
            yield break;
        }

        ColumnMetadata[] columns = ReadColumns(reader, fieldCount);
        int initialCapacity = Math.Min(resolvedOptions.ChunkSize, 1024);
        IColumnBuffer[] buffers = CreateBuffers(columns, initialCapacity);

        int chunkRows = 0;
        int totalRows = 0;
        bool yieldedAny = false;

        while (totalRows < resolvedOptions.MaxRows
            && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            for (int col = 0; col < fieldCount; col++)
            {
                await ReadCellAsync(reader, col, columns[col].ClrType, buffers[col], cancellationToken)
                    .ConfigureAwait(false);
            }

            chunkRows++;
            totalRows++;

            if (chunkRows >= resolvedOptions.ChunkSize)
            {
                yieldedAny = true;
                yield return new ResultChunk(columns, buffers, chunkRows, stopwatch.Elapsed);
                buffers = CreateBuffers(columns, initialCapacity);
                chunkRows = 0;
            }
        }

        if (chunkRows > 0 || !yieldedAny)
        {
            yield return new ResultChunk(columns, buffers, chunkRows, stopwatch.Elapsed);
        }
    }

    private static ColumnMetadata[] ReadColumns(DbDataReader reader, int fieldCount)
    {
        ColumnMetadata[] columns = new ColumnMetadata[fieldCount];
        for (int i = 0; i < fieldCount; i++)
        {
            string name = reader.GetName(i);
            string dbType = reader.GetDataTypeName(i);
            Type clrType = reader.GetFieldType(i) ?? typeof(object);
            columns[i] = new ColumnMetadata(name, dbType, clrType, IsNullable: true);
        }

        return columns;
    }

    private static IColumnBuffer[] CreateBuffers(ColumnMetadata[] columns, int initialCapacity)
    {
        IColumnBuffer[] buffers = new IColumnBuffer[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            buffers[i] = ColumnBufferFactory.Create(columns[i], initialCapacity);
        }

        return buffers;
    }

    private static async ValueTask ReadCellAsync(
        DbDataReader reader,
        int ordinal,
        Type clrType,
        IColumnBuffer buffer,
        CancellationToken cancellationToken)
    {
        if (await reader.IsDBNullAsync(ordinal, cancellationToken).ConfigureAwait(false))
        {
            switch (buffer)
            {
                case Int64ColumnBuffer int64Buffer:
                    int64Buffer.AddNull();
                    break;
                case DoubleColumnBuffer doubleBuffer:
                    doubleBuffer.AddNull();
                    break;
                case StringColumnBuffer stringBuffer:
                    stringBuffer.AddNull();
                    break;
                case ObjectColumnBuffer objectBuffer:
                    objectBuffer.AddNull();
                    break;
            }

            return;
        }

        switch (buffer)
        {
            case Int64ColumnBuffer int64Buffer:
                long intValue = clrType == typeof(long)
                    ? reader.GetInt64(ordinal)
                    : clrType == typeof(int)
                        ? reader.GetInt32(ordinal)
                        : clrType == typeof(short)
                            ? reader.GetInt16(ordinal)
                            : clrType == typeof(byte)
                                ? reader.GetByte(ordinal)
                                : Convert.ToInt64(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
                int64Buffer.Add(intValue);
                break;

            case DoubleColumnBuffer doubleBuffer:
                double doubleValue = clrType == typeof(double)
                    ? reader.GetDouble(ordinal)
                    : reader.GetFloat(ordinal);
                doubleBuffer.Add(doubleValue);
                break;

            case StringColumnBuffer stringBuffer:
                stringBuffer.Add(reader.GetString(ordinal));
                break;

            case ObjectColumnBuffer objectBuffer:
                objectBuffer.Add(reader.GetValue(ordinal));
                break;
        }
    }
}
