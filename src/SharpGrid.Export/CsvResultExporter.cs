using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

using SharpGrid.Core.Buffers;

namespace SharpGrid.Export;

public sealed record CsvExportOptions(
    char Delimiter = ',',
    bool IncludeHeader = true,
    string NullText = "",
    string NewLine = "\r\n");

public sealed class CsvResultExporter
{
    private const int FlushThreshold = 16 * 1024;
    private readonly CsvExportOptions _defaultOptions;

    public CsvResultExporter(CsvExportOptions? defaultOptions = null)
    {
        _defaultOptions = defaultOptions ?? new CsvExportOptions();
    }

    public async Task<long> ExportAsync(
        IAsyncEnumerable<ResultChunk> chunks,
        Stream destination,
        CsvExportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        ArgumentNullException.ThrowIfNull(destination);

        CsvExportOptions opts = options ?? _defaultOptions;
        byte[] delimiterBytes = Encoding.UTF8.GetBytes([opts.Delimiter]);
        byte[] newLineBytes = Encoding.UTF8.GetBytes(opts.NewLine);
        byte[] nullFieldBytes = EncodeEscapedField(opts.NullText.AsSpan(), opts.Delimiter);

        ArrayBufferWriter<byte> writer = new(FlushThreshold);
        bool headerWritten = false;
        long totalRows = 0;

        await foreach (ResultChunk chunk in chunks.WithCancellation(cancellationToken))
        {
            if (!headerWritten && opts.IncludeHeader && chunk.Columns.Count > 0)
            {
                for (int col = 0; col < chunk.Columns.Count; col++)
                {
                    if (col > 0)
                    {
                        writer.Write(delimiterBytes);
                    }

                    WriteEscapedText(writer, chunk.Columns[col].Name.AsSpan(), opts.Delimiter);
                }

                writer.Write(newLineBytes);
                headerWritten = true;
            }

            IReadOnlyList<IColumnBuffer> buffers = chunk.Buffers;
            for (int row = 0; row < chunk.RowCount; row++)
            {
                for (int col = 0; col < buffers.Count; col++)
                {
                    if (col > 0)
                    {
                        writer.Write(delimiterBytes);
                    }

                    WriteCell(writer, buffers[col], row, opts.Delimiter, nullFieldBytes);
                }

                writer.Write(newLineBytes);
                totalRows++;

                if (writer.WrittenCount >= FlushThreshold)
                {
                    await destination.WriteAsync(writer.WrittenMemory, cancellationToken);
                    writer.Clear();
                }
            }
        }

        if (writer.WrittenCount > 0)
        {
            await destination.WriteAsync(writer.WrittenMemory, cancellationToken);
            writer.Clear();
        }

        return totalRows;
    }

    private static void WriteCell(
        ArrayBufferWriter<byte> writer,
        IColumnBuffer buffer,
        int rowIndex,
        char delimiter,
        ReadOnlySpan<byte> nullFieldBytes)
    {
        if (buffer.IsNull(rowIndex))
        {
            writer.Write(nullFieldBytes);
            return;
        }

        switch (buffer)
        {
            case Int64ColumnBuffer int64Buffer:
                WriteInt64(writer, int64Buffer.GetValue(rowIndex));
                break;
            case DoubleColumnBuffer doubleBuffer:
                WriteDouble(writer, doubleBuffer.GetValue(rowIndex), delimiter);
                break;
            case StringColumnBuffer stringBuffer:
                WriteEscapedText(writer, stringBuffer.GetValue(rowIndex).AsSpan(), delimiter);
                break;
            default:
                WriteEscapedText(writer, buffer.FormatValue(rowIndex).AsSpan(), delimiter);
                break;
        }
    }

    private static void WriteInt64(ArrayBufferWriter<byte> writer, long value)
    {
        Span<byte> span = writer.GetSpan(32);
        if (!Utf8Formatter.TryFormat(value, span, out int written))
        {
            throw new InvalidOperationException("Failed to format Int64 value to UTF-8.");
        }

        writer.Advance(written);
    }

    private static void WriteDouble(ArrayBufferWriter<byte> writer, double value, char delimiter)
    {
        if (delimiter is not ('.' or '-' or '+' or 'e' or 'E'))
        {
            Span<byte> span = writer.GetSpan(64);
            if (Utf8Formatter.TryFormat(value, span, out int written))
            {
                writer.Advance(written);
                return;
            }
        }

        WriteEscapedText(writer, value.ToString("G", CultureInfo.InvariantCulture).AsSpan(), delimiter);
    }

    private static byte[] EncodeEscapedField(ReadOnlySpan<char> text, char delimiter)
    {
        if (text.IsEmpty)
        {
            return [];
        }

        ArrayBufferWriter<byte> temp = new(Encoding.UTF8.GetMaxByteCount(text.Length) + 4);
        WriteEscapedText(temp, text, delimiter);
        return temp.WrittenSpan.ToArray();
    }

    private static void WriteEscapedText(ArrayBufferWriter<byte> writer, ReadOnlySpan<char> text, char delimiter)
    {
        if (text.IsEmpty)
        {
            return;
        }

        bool needsQuotes = text.IndexOfAny('"', '\r', '\n') >= 0 || text.IndexOf(delimiter) >= 0;
        if (!needsQuotes)
        {
            WriteUtf8(writer, text);
            return;
        }

        writer.Write("\""u8);

        ReadOnlySpan<char> remaining = text;
        while (!remaining.IsEmpty)
        {
            int quoteIndex = remaining.IndexOf('"');
            if (quoteIndex < 0)
            {
                WriteUtf8(writer, remaining);
                break;
            }

            if (quoteIndex > 0)
            {
                WriteUtf8(writer, remaining[..quoteIndex]);
            }

            writer.Write("\"\""u8);
            remaining = remaining[(quoteIndex + 1)..];
        }

        writer.Write("\""u8);
    }

    private static void WriteUtf8(ArrayBufferWriter<byte> writer, ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        int maxBytes = Encoding.UTF8.GetMaxByteCount(text.Length);
        Span<byte> destination = writer.GetSpan(maxBytes);
        int written = Encoding.UTF8.GetBytes(text, destination);
        writer.Advance(written);
    }
}
