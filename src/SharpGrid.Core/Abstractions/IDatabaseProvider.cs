using System.Data.Common;

using SharpGrid.Core.Models;

namespace SharpGrid.Core.Abstractions;

public interface IDatabaseProvider
{
    string ProviderId { get; }
    string DisplayName { get; }
    DbConnection CreateConnection(string connectionString);
    Task<SchemaSnapshot> GetSchemaAsync(DbConnection connection, CancellationToken cancellationToken = default);
}
