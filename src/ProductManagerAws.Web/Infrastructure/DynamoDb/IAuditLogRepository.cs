using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// Typed repository interface for AuditLog entity operations.
/// </summary>
public interface IAuditLogRepository : IDynamoDbRepository<AuditLog>
{
    /// <summary>
    /// Gets audit logs for a specific entity, ordered by creation date descending.
    /// </summary>
    Task<IReadOnlyList<AuditLog>> GetByEntityAsync(string entityType, string entityId);

    /// <summary>
    /// Gets audit logs by date using the CreatedAt GSI.
    /// </summary>
    Task<IReadOnlyList<AuditLog>> GetByDateAsync(string datePartition);
}
