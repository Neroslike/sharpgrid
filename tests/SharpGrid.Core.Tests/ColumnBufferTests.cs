using SharpGrid.Core.Buffers;
using SharpGrid.Core.Models;
using SharpGrid.Providers.Postgres;
using Xunit;

namespace SharpGrid.Core.Tests;

public sealed class ColumnBufferTests
{
    [Fact]
    public void Int64Buffer_GrowsPastInitialCapacityAndHandlesNulls()
    {
        ColumnMetadata meta = new("id", "INTEGER", typeof(long), IsNullable: true);
        Int64ColumnBuffer buffer = new(meta, initialCapacity: 2);

        buffer.Add(10);
        buffer.AddNull();
        buffer.Add(30);
        buffer.Add(42);

        Assert.Equal(4, buffer.Count);
        Assert.False(buffer.IsNull(0));
        Assert.Equal(10L, buffer.GetValue(0));
        Assert.Equal("10", buffer.FormatValue(0));

        Assert.True(buffer.IsNull(1));
        Assert.Equal("NULL", buffer.FormatValue(1));
        Assert.Throws<InvalidOperationException>(() => buffer.GetValue(1));

        Assert.Equal(42L, buffer.GetValue(3));
    }

    [Fact]
    public void DoubleBuffer_GrowsAndFormatsInvariantCulture()
    {
        ColumnMetadata meta = new("score", "REAL", typeof(double), IsNullable: true);
        DoubleColumnBuffer buffer = new(meta, initialCapacity: 2);

        buffer.Add(1.5);
        buffer.AddNull();
        buffer.Add(99.25);

        Assert.Equal(3, buffer.Count);
        Assert.Equal("1.5", buffer.FormatValue(0));
        Assert.True(buffer.IsNull(1));
        Assert.Equal("NULL", buffer.FormatValue(1));
        Assert.Equal(99.25, buffer.GetValue(2));
    }

    [Fact]
    public void StringBuffer_StoresStringsAndNulls()
    {
        ColumnMetadata meta = new("name", "TEXT", typeof(string), IsNullable: true);
        StringColumnBuffer buffer = new(meta, initialCapacity: 2);

        buffer.Add("alpha");
        buffer.AddNull();
        buffer.Add("omega");

        Assert.Equal(3, buffer.Count);
        Assert.Equal("alpha", buffer.GetValue(0));
        Assert.True(buffer.IsNull(1));
        Assert.Equal("NULL", buffer.FormatValue(1));
        Assert.Equal("omega", buffer.FormatValue(2));
    }

    [Fact]
    public void Factory_SelectsZeroBoxingBufferByClrType()
    {
        Assert.IsType<Int64ColumnBuffer>(
            ColumnBufferFactory.Create(new ColumnMetadata("a", "INT4", typeof(int), true)));
        Assert.IsType<Int64ColumnBuffer>(
            ColumnBufferFactory.Create(new ColumnMetadata("b", "INT8", typeof(long), true)));
        Assert.IsType<DoubleColumnBuffer>(
            ColumnBufferFactory.Create(new ColumnMetadata("c", "FLOAT8", typeof(double), true)));
        Assert.IsType<StringColumnBuffer>(
            ColumnBufferFactory.Create(new ColumnMetadata("d", "TEXT", typeof(string), true)));
        Assert.IsType<ObjectColumnBuffer>(
            ColumnBufferFactory.Create(new ColumnMetadata("e", "BYTEA", typeof(byte[]), true)));
    }

    [Fact]
    public void PostgresSchemaQueries_ExcludeSystemSchemasAndNormalizeKinds()
    {
        Assert.Contains("pg_catalog", PostgresSchemaQueries.TablesSql, StringComparison.Ordinal);
        Assert.Contains("information_schema", PostgresSchemaQueries.ColumnsSql, StringComparison.Ordinal);
        Assert.Equal("view", PostgresSchemaQueries.NormalizeTableKind("VIEW"));
        Assert.Equal("table", PostgresSchemaQueries.NormalizeTableKind("BASE TABLE"));
    }
}
