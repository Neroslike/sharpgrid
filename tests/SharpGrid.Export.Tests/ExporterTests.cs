using System.Text;
using System.Text.Json;

using SharpGrid.Core.Buffers;
using SharpGrid.Core.Models;
using SharpGrid.Export;
using Xunit;

namespace SharpGrid.Export.Tests;

public sealed class ExporterTests
{
    [Fact]
    public async Task CsvExporter_EmptyStream_WritesNothing()
    {
        CsvResultExporter exporter = new();
        using MemoryStream output = new();

        long rows = await exporter.ExportAsync(EmptyChunksAsync(), output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, rows);
        Assert.Equal(string.Empty, Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public async Task CsvExporter_EmptyChunkWithColumns_WritesHeaderOnly()
    {
        ColumnMetadata[] columns =
        [
            new("id", "INTEGER", typeof(long), false),
            new("col,with\"quote", "TEXT", typeof(string), true)
        ];
        ResultChunk chunk = new(
            columns,
            [new Int64ColumnBuffer(columns[0]), new StringColumnBuffer(columns[1])],
            rowCount: 0,
            elapsed: TimeSpan.Zero);

        CsvResultExporter exporter = new();
        using MemoryStream output = new();

        long rows = await exporter.ExportAsync(ToAsyncEnumerable(chunk), output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, rows);
        Assert.Equal("id,\"col,with\"\"quote\"\r\n", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public async Task CsvExporter_EscapesRfc4180CharactersAndHandlesNulls()
    {
        ColumnMetadata[] columns =
        [
            new("id", "INTEGER", typeof(long), true),
            new("score", "REAL", typeof(double), true),
            new("note", "TEXT", typeof(string), true),
            new("raw", "BLOB", typeof(byte[]), true)
        ];

        Int64ColumnBuffer idBuf = new(columns[0]);
        DoubleColumnBuffer scoreBuf = new(columns[1]);
        StringColumnBuffer noteBuf = new(columns[2]);
        ObjectColumnBuffer rawBuf = new(columns[3]);

        idBuf.Add(1);
        scoreBuf.Add(3.5);
        noteBuf.Add("hello, \"world\"\nline2\r\nline3");
        rawBuf.Add(new byte[] { 0x0A, 0xFF });

        idBuf.AddNull();
        scoreBuf.AddNull();
        noteBuf.AddNull();
        rawBuf.AddNull();

        ResultChunk chunk = new(columns, [idBuf, scoreBuf, noteBuf, rawBuf], rowCount: 2, elapsed: TimeSpan.Zero);

        CsvResultExporter exporter = new();
        using MemoryStream defaultOutput = new();
        long rows = await exporter.ExportAsync(ToAsyncEnumerable(chunk), defaultOutput, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, rows);
        Assert.Equal(
            "id,score,note,raw\r\n1,3.5,\"hello, \"\"world\"\"\nline2\r\nline3\",0x0AFF\r\n,,,\r\n",
            Encoding.UTF8.GetString(defaultOutput.ToArray()));

        using MemoryStream customNullOutput = new();
        await exporter.ExportAsync(
            ToAsyncEnumerable(chunk),
            customNullOutput,
            new CsvExportOptions(NullText: "NULL", NewLine: "\n"),
            TestContext.Current.CancellationToken);

        Assert.Equal(
            "id,score,note,raw\n1,3.5,\"hello, \"\"world\"\"\nline2\r\nline3\",0x0AFF\nNULL,NULL,NULL,NULL\n",
            Encoding.UTF8.GetString(customNullOutput.ToArray()));
    }

    [Fact]
    public async Task CsvExporter_MultiChunkStreaming_WritesSingleHeaderAndAllRows()
    {
        ResultChunk chunk1 = CreateSampleChunk(startId: 1, count: 2);
        ResultChunk chunk2 = CreateSampleChunk(startId: 3, count: 2);

        CsvResultExporter exporter = new();
        using MemoryStream output = new();

        long rows = await exporter.ExportAsync(
            ToAsyncEnumerable(chunk1, chunk2),
            output,
            new CsvExportOptions(NewLine: "\n"),
            TestContext.Current.CancellationToken);

        Assert.Equal(4, rows);
        string[] lines = Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);
        Assert.Equal("id,name", lines[0]);
        Assert.Equal("1,row-1", lines[1]);
        Assert.Equal("4,row-4", lines[4]);
    }

    [Fact]
    public async Task JsonExporter_EmptyStream_WritesValidEmptyOutputs()
    {
        JsonResultExporter exporter = new();

        using MemoryStream arrayOut = new();
        long arrayRows = await exporter.ExportAsync(EmptyChunksAsync(), arrayOut, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, arrayRows);
        Assert.Equal("[]", Encoding.UTF8.GetString(arrayOut.ToArray()));

        using MemoryStream ndjsonOut = new();
        long ndjsonRows = await exporter.ExportAsync(
            EmptyChunksAsync(),
            ndjsonOut,
            new JsonExportOptions(JsonExportFormat.Ndjson),
            TestContext.Current.CancellationToken);
        Assert.Equal(0, ndjsonRows);
        Assert.Equal(string.Empty, Encoding.UTF8.GetString(ndjsonOut.ToArray()));
    }

    [Fact]
    public async Task JsonExporter_JsonArray_WritesTypedBuffersNullsAndEscaping()
    {
        ColumnMetadata[] columns =
        [
            new("id", "INTEGER", typeof(long), true),
            new("ratio", "REAL", typeof(double), true),
            new("text", "TEXT", typeof(string), true),
            new("flag", "BOOLEAN", typeof(bool), true),
            new("blob", "BLOB", typeof(byte[]), true)
        ];

        Int64ColumnBuffer idBuf = new(columns[0]);
        DoubleColumnBuffer ratioBuf = new(columns[1]);
        StringColumnBuffer textBuf = new(columns[2]);
        ObjectColumnBuffer flagBuf = new(columns[3]);
        ObjectColumnBuffer blobBuf = new(columns[4]);

        idBuf.Add(42);
        ratioBuf.Add(12.25);
        textBuf.Add("quote \" and slash \\ and\nnewline");
        flagBuf.Add(true);
        blobBuf.Add(new byte[] { 1, 2, 3 });

        idBuf.AddNull();
        ratioBuf.Add(double.NaN);
        textBuf.AddNull();
        flagBuf.AddNull();
        blobBuf.AddNull();

        ResultChunk chunk = new(columns, [idBuf, ratioBuf, textBuf, flagBuf, blobBuf], rowCount: 2, elapsed: TimeSpan.Zero);

        JsonResultExporter exporter = new();
        using MemoryStream output = new();
        long rows = await exporter.ExportAsync(ToAsyncEnumerable(chunk), output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, rows);

        using JsonDocument doc = JsonDocument.Parse(output.ToArray());
        JsonElement root = doc.RootElement;
        Assert.Equal(JsonValueKind.Array, root.ValueKind);
        Assert.Equal(2, root.GetArrayLength());

        JsonElement first = root[0];
        Assert.Equal(42L, first.GetProperty("id").GetInt64());
        Assert.Equal(12.25, first.GetProperty("ratio").GetDouble());
        Assert.Equal("quote \" and slash \\ and\nnewline", first.GetProperty("text").GetString());
        Assert.True(first.GetProperty("flag").GetBoolean());
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), first.GetProperty("blob").GetString());

        JsonElement second = root[1];
        Assert.Equal(JsonValueKind.Null, second.GetProperty("id").ValueKind);
        Assert.Equal("NaN", second.GetProperty("ratio").GetString());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("text").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("flag").ValueKind);
        Assert.Equal(JsonValueKind.Null, second.GetProperty("blob").ValueKind);
    }

    [Fact]
    public async Task JsonExporter_Ndjson_StreamsMultipleChunksOneObjectPerLine()
    {
        ResultChunk chunk1 = CreateSampleChunk(startId: 1, count: 2);
        ResultChunk chunk2 = CreateSampleChunk(startId: 3, count: 2);

        JsonResultExporter exporter = new();
        using MemoryStream output = new();

        long rows = await exporter.ExportAsync(
            ToAsyncEnumerable(chunk1, chunk2),
            output,
            new JsonExportOptions(JsonExportFormat.Ndjson),
            TestContext.Current.CancellationToken);

        Assert.Equal(4, rows);

        string[] lines = Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);

        for (int i = 0; i < lines.Length; i++)
        {
            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            Assert.Equal(i + 1, doc.RootElement.GetProperty("id").GetInt64());
            Assert.Equal($"row-{i + 1}", doc.RootElement.GetProperty("name").GetString());
        }
    }

    private static ResultChunk CreateSampleChunk(long startId, int count)
    {
        ColumnMetadata[] columns =
        [
            new("id", "INTEGER", typeof(long), false),
            new("name", "TEXT", typeof(string), true)
        ];

        Int64ColumnBuffer idBuf = new(columns[0], count);
        StringColumnBuffer nameBuf = new(columns[1], count);

        for (int i = 0; i < count; i++)
        {
            long id = startId + i;
            idBuf.Add(id);
            nameBuf.Add($"row-{id}");
        }

        return new ResultChunk(columns, [idBuf, nameBuf], count, TimeSpan.Zero);
    }

    private static async IAsyncEnumerable<ResultChunk> EmptyChunksAsync()
    {
        await Task.CompletedTask;
        yield break;
    }

    private static async IAsyncEnumerable<ResultChunk> ToAsyncEnumerable(params ResultChunk[] chunks)
    {
        foreach (ResultChunk chunk in chunks)
        {
            await Task.Yield();
            yield return chunk;
        }
    }
}
