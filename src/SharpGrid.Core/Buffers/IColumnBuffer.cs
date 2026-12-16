using System.Globalization;

using SharpGrid.Core.Models;

namespace SharpGrid.Core.Buffers;

public interface IColumnBuffer
{
    ColumnMetadata Metadata { get; }
    int Count { get; }
    bool IsNull(int rowIndex);
    string FormatValue(int rowIndex);
}

public sealed class Int64ColumnBuffer : IColumnBuffer
{
    private long[] _values;
    private bool[] _nulls;
    private int _count;

    public Int64ColumnBuffer(ColumnMetadata metadata, int initialCapacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
        Metadata = metadata;
        _values = new long[initialCapacity];
        _nulls = new bool[initialCapacity];
    }

    public ColumnMetadata Metadata { get; }

    public int Count => _count;

    public void Add(long value)
    {
        EnsureCapacity(_count + 1);
        _values[_count] = value;
        _nulls[_count] = false;
        _count++;
    }

    public void AddNull()
    {
        EnsureCapacity(_count + 1);
        _values[_count] = 0;
        _nulls[_count] = true;
        _count++;
    }

    public bool IsNull(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _nulls[rowIndex];
    }

    public long GetValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        if (_nulls[rowIndex])
        {
            throw new InvalidOperationException($"Row {rowIndex} in column '{Metadata.Name}' is NULL.");
        }

        return _values[rowIndex];
    }

    public string FormatValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _nulls[rowIndex]
            ? "NULL"
            : _values[rowIndex].ToString(CultureInfo.InvariantCulture);
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _values.Length)
        {
            return;
        }

        int nextSize = _values.Length * 2;
        Array.Resize(ref _values, nextSize);
        Array.Resize(ref _nulls, nextSize);
    }

    private void ValidateIndex(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, _count);
    }
}

public sealed class DoubleColumnBuffer : IColumnBuffer
{
    private double[] _values;
    private bool[] _nulls;
    private int _count;

    public DoubleColumnBuffer(ColumnMetadata metadata, int initialCapacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
        Metadata = metadata;
        _values = new double[initialCapacity];
        _nulls = new bool[initialCapacity];
    }

    public ColumnMetadata Metadata { get; }

    public int Count => _count;

    public void Add(double value)
    {
        EnsureCapacity(_count + 1);
        _values[_count] = value;
        _nulls[_count] = false;
        _count++;
    }

    public void AddNull()
    {
        EnsureCapacity(_count + 1);
        _values[_count] = 0;
        _nulls[_count] = true;
        _count++;
    }

    public bool IsNull(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _nulls[rowIndex];
    }

    public double GetValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        if (_nulls[rowIndex])
        {
            throw new InvalidOperationException($"Row {rowIndex} in column '{Metadata.Name}' is NULL.");
        }

        return _values[rowIndex];
    }

    public string FormatValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _nulls[rowIndex]
            ? "NULL"
            : _values[rowIndex].ToString("G", CultureInfo.InvariantCulture);
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _values.Length)
        {
            return;
        }

        int nextSize = _values.Length * 2;
        Array.Resize(ref _values, nextSize);
        Array.Resize(ref _nulls, nextSize);
    }

    private void ValidateIndex(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, _count);
    }
}

public sealed class StringColumnBuffer : IColumnBuffer
{
    private string?[] _values;
    private int _count;

    public StringColumnBuffer(ColumnMetadata metadata, int initialCapacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
        Metadata = metadata;
        _values = new string?[initialCapacity];
    }

    public ColumnMetadata Metadata { get; }

    public int Count => _count;

    public void Add(string? value)
    {
        EnsureCapacity(_count + 1);
        _values[_count] = value;
        _count++;
    }

    public void AddNull() => Add(null);

    public bool IsNull(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _values[rowIndex] is null;
    }

    public string? GetValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _values[rowIndex];
    }

    public string FormatValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _values[rowIndex] ?? "NULL";
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _values.Length)
        {
            return;
        }

        Array.Resize(ref _values, _values.Length * 2);
    }

    private void ValidateIndex(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, _count);
    }
}

public sealed class ObjectColumnBuffer : IColumnBuffer
{
    private object?[] _values;
    private int _count;

    public ObjectColumnBuffer(ColumnMetadata metadata, int initialCapacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
        Metadata = metadata;
        _values = new object?[initialCapacity];
    }

    public ColumnMetadata Metadata { get; }

    public int Count => _count;

    public void Add(object? value)
    {
        EnsureCapacity(_count + 1);
        _values[_count] = value is DBNull ? null : value;
        _count++;
    }

    public void AddNull() => Add(null);

    public bool IsNull(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _values[rowIndex] is null;
    }

    public object? GetValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        return _values[rowIndex];
    }

    public string FormatValue(int rowIndex)
    {
        ValidateIndex(rowIndex);
        object? value = _values[rowIndex];
        return value switch
        {
            null => "NULL",
            byte[] bytes => $"0x{Convert.ToHexString(bytes)}",
            DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _values.Length)
        {
            return;
        }

        Array.Resize(ref _values, _values.Length * 2);
    }

    private void ValidateIndex(int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, _count);
    }
}

public static class ColumnBufferFactory
{
    public static IColumnBuffer Create(ColumnMetadata metadata, int initialCapacity = 64)
    {
        Type clrType = metadata.ClrType;

        if (clrType == typeof(long)
            || clrType == typeof(int)
            || clrType == typeof(short)
            || clrType == typeof(byte)
            || clrType == typeof(sbyte))
        {
            return new Int64ColumnBuffer(metadata, initialCapacity);
        }

        if (clrType == typeof(double) || clrType == typeof(float))
        {
            return new DoubleColumnBuffer(metadata, initialCapacity);
        }

        if (clrType == typeof(string))
        {
            return new StringColumnBuffer(metadata, initialCapacity);
        }

        return new ObjectColumnBuffer(metadata, initialCapacity);
    }
}
