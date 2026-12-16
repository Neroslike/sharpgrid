using System.Buffers;
using System.Globalization;
using System.Text.Json;

using SharpGrid.Core.Buffers;
using SharpGrid.Core.Models;

namespace SharpGrid.Export;

public enum JsonExportFormat
{
    JsonArray = 0,
    Ndjson = 1
}

public sealed record JsonExportOptions(
    JsonExportFormat Format = JsonExportFormat.JsonArray,
    bool Indented = false);

public sealed class JsonResultExporter
{
    private const int FlushThreshold = 16 * 1024;
    private readonly JsonExportOptions _defaultOptions;

    public JsonResultExporter(JsonExportOptions? defaultOptions = null)
    {
        _defaultOptions = defaultOptions ?? new JsonExportOptions();
    }

    public async Task<long> ExportAsync(
        IAsyncEnumerable<ResultChunk> chunks,
        Stream destination,
        JsonExportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        ArgumentNullException.ThrowIfNull(destination);

        JsonExportOptions opts = options ?? _defaultOptions;
        return opts.Format == JsonExportFormat.Ndjson
            ? await ExportNdjsonAsync(chunks, destination, cancellationToken)
            : await ExportJsonArrayAsync(chunks, destination, opts.Indented, cancellationToken);
    }

    private static async Task<long> ExportJsonArrayAsync(
        IAsyncEnumerable<ResultChunk> chunks,
        Stream destination,
        bool indented,
        CancellationToken cancellationToken)
    {
        JsonWriterOptions writerOptions = new()
        {
            Indented = indented
        };

        await using Utf8JsonWriter writer = new(destination, writerOptions);
        writer.WriteStartArray();

        JsonEncodedText[]? encodedNames = null;
        long totalRows = 0;

        await foreach (ResultChunk chunk in chunks.WithCancellation(cancellationToken))
        {
            if (chunk.RowCount == 0)
            {
                continue;
            }

            encodedNames ??= EncodeColumnNames(chunk.Columns);
            IReadOnlyList<IColumnBuffer> buffers = chunk.Buffers;

            for (int row = 0; row < chunk.RowCount; row++)
            {
                WriteRowObject(writer, encodedNames, buffers, row);
                totalRows++;

                if (writer.BytesPending >= FlushThreshold)
                {
                    await writer.FlushAsync(cancellationToken);
                }
            }
        }

        writer.WriteEndArray();
        await writer.FlushAsync(cancellationToken);
        return totalRows;
    }

    private static async Task<long> ExportNdjsonAsync(
        IAsyncEnumerable<ResultChunk> chunks,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArrayBufferWriter<byte> buffer = new(FlushThreshold);
        using Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Indented = false });

        JsonEncodedText[]? encodedNames = null;
        long totalRows = 0;

        await foreach (ResultChunk chunk in chunks.WithCancellation(cancellationToken))
        {
            if (chunk.RowCount == 0)
            {
                continue;
            }

            encodedNames ??= EncodeColumnNames(chunk.Columns);
            IReadOnlyList<IColumnBuffer> buffers = chunk.Buffers;

            for (int row = 0; row < chunk.RowCount; row++)
            {
                WriteRowObject(writer, encodedNames, buffers, row);
                writer.Flush();
                buffer.Write("\n"u8);
                totalRows++;

                if (buffer.WrittenCount >= FlushThreshold)
                {
                    await destination.WriteAsync(buffer.WrittenMemory, cancellationToken);
                    buffer.Clear();
                }

                writer.Reset(buffer);
            }
        }

        if (buffer.WrittenCount > 0)
        {
            await destination.WriteAsync(buffer.WrittenMemory, cancellationToken);
            buffer.Clear();
        }

        return totalRows;
    }

    private static JsonEncodedText[] EncodeColumnNames(IReadOnlyList<ColumnMetadata> columns)
    {
        JsonEncodedText[] encoded = new JsonEncodedText[columns.Count];
        for (int i = 0; i < columns.Count; i++)
        {
            encoded[i] = JsonEncodedText.Encode(columns[i].Name);
        }

        return encoded;
    }

    private static void WriteRowObject(
        Utf8JsonWriter writer,
        JsonEncodedText[] encodedNames,
        IReadOnlyList<IColumnBuffer> buffers,
        int rowIndex)
    {
        writer.WriteStartObject();
        for (int col = 0; col < buffers.Count; col++)
        {
            WriteValue(writer, encodedNames[col], buffers[col], rowIndex);
        }

        writer.WriteEndObject();
    }

    private static void WriteValue(
        Utf8JsonWriter writer,
        JsonEncodedText name,
        IColumnBuffer buffer,
        int rowIndex)
    {
        if (buffer.IsNull(rowIndex))
        {
            writer.WriteNull(name);
            return;
        }

        switch (buffer)
        {
            case Int64ColumnBuffer int64Buffer:
                writer.WriteNumber(name, int64Buffer.GetValue(rowIndex));
                break;
            case DoubleColumnBuffer doubleBuffer:
                double doubleValue = doubleBuffer.GetValue(rowIndex);
                if (double.IsFinite(doubleValue))
                {
                    writer.WriteNumber(name, doubleValue);
                }
                else
                {
                    writer.WriteString(name, doubleValue.ToString("G", CultureInfo.InvariantCulture));
                }

                break;
            case StringColumnBuffer stringBuffer:
                writer.WriteString(name, stringBuffer.GetValue(rowIndex));
                break;
            case ObjectColumnBuffer objectBuffer:
                WriteObjectValue(writer, name, objectBuffer.GetValue(rowIndex));
                break;
            default:
                writer.WriteString(name, buffer.FormatValue(rowIndex));
                break;
        }
    }

    private static void WriteObjectValue(Utf8JsonWriter writer, JsonEncodedText name, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNull(name);
                break;
            case bool boolValue:
                writer.WriteBoolean(name, boolValue);
                break;
            case long int64Value:
                writer.WriteNumber(name, int64Value);
                break;
            case int int32Value:
                writer.WriteNumber(name, int32Value);
                break;
            case short int16Value:
                writer.WriteNumber(name, int16Value);
                break;
            case byte byteValue:
                writer.WriteNumber(name, byteValue);
                break;
            case sbyte sbyteValue:
                writer.WriteNumber(name, sbyteValue);
                break;
            case uint uint32Value:
                writer.WriteNumber(name, uint32Value);
                break;
            case ulong uint64Value:
                writer.WriteNumber(name, uint64Value);
                break;
            case ushort uint16Value:
                writer.WriteNumber(name, uint16Value);
                break;
            case decimal decimalValue:
                writer.WriteNumber(name, decimalValue);
                break;
            case double doubleValue when double.IsFinite(doubleValue):
                writer.WriteNumber(name, doubleValue);
                break;
            case float floatValue when float.IsFinite(floatValue):
                writer.WriteNumber(name, floatValue);
                break;
            case string stringValue:
                writer.WriteString(name, stringValue);
                break;
            case DateTime dateTimeValue:
                writer.WriteString(name, dateTimeValue);
                break;
            case DateTimeOffset dateTimeOffsetValue:
                writer.WriteString(name, dateTimeOffsetValue);
                break;
            case Guid guidValue:
                writer.WriteString(name, guidValue);
                break;
            case byte[] bytesValue:
                writer.WriteBase64String(name, bytesValue);
                break;
            case IFormattable formattable:
                writer.WriteString(name, formattable.ToString(null, CultureInfo.InvariantCulture));
                break;
            default:
                writer.WriteString(name, value.ToString() ?? string.Empty);
                break;
        }
    }
}
