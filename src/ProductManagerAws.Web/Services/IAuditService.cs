using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for recording immutable audit log entries
/// and querying audit history with filters and pagination.
/// </summary>
public interface IAuditService
{
    /// <summary>
    /// Records an audit entry atomically. If the audit write fails,
    /// the caller should treat the original operation as failed (reverted).
    /// OldValues and NewValues are truncated to 65,535 characters.
    /// </summary>
    Task RecordAsync(AuditEntry entry);

    /// <summary>
    /// Queries audit logs with optional filters (date range, entity type, user ID)
    /// and returns paged results ordered by CreatedAt descending.
    /// </summary>
    Task<PagedResult<AuditLog>> QueryAsync(AuditQueryRequest request);
}
