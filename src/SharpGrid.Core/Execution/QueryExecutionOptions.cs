namespace SharpGrid.Core.Execution;

public sealed record QueryExecutionOptions(
    int ChunkSize = 1024,
    int MaxRows = 100_000,
    TimeSpan? CommandTimeout = null);
