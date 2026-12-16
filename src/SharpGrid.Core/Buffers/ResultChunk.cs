using SharpGrid.Core.Models;

namespace SharpGrid.Core.Buffers;

public sealed class ResultChunk
{
    public ResultChunk(
        IReadOnlyList<ColumnMetadata> columns,
        IReadOnlyList<IColumnBuffer> buffers,
        int rowCount,
        TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);

        Columns = columns;
        Buffers = buffers;
        RowCount = rowCount;
        Elapsed = elapsed;
    }

    public IReadOnlyList<ColumnMetadata> Columns { get; }

    public IReadOnlyList<IColumnBuffer> Buffers { get; }

    public int RowCount { get; }

    public TimeSpan Elapsed { get; }
}
