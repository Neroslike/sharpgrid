namespace SharpGrid.Core.Models;

public readonly record struct ColumnMetadata(
    string Name,
    string DatabaseTypeName,
    Type ClrType,
    bool IsNullable);
