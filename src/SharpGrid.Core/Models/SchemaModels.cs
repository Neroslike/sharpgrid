namespace SharpGrid.Core.Models;

public sealed record ColumnSchemaInfo(
    string Name,
    string DataType,
    bool IsNullable,
    bool IsPrimaryKey);

public sealed record TableInfo(
    string Schema,
    string Name,
    string Kind,
    IReadOnlyList<ColumnSchemaInfo> Columns);

public sealed record SchemaSnapshot(
    string ProviderId,
    IReadOnlyList<TableInfo> Tables,
    DateTimeOffset CapturedAtUtc);
