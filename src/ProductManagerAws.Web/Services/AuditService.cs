using Microsoft.Extensions.Logging;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Implements audit logging with immutability guarantees.
/// - Only creates (PutAsync) and reads (Query/Scan) are used — no updates or deletes.
/// - OldValues/NewValues are truncated to 65,535 characters.
/// - If the audit record fails to persist, the exception propagates so the caller
///   can revert the original operation (atomic guarantee at the service layer).
/// </summary>
public class AuditService : IAuditService
{
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ILogger<AuditService> _logger;

    /// <summary>
    /// Maximum allowed length for OldValues and NewValues JSON fields.
    /// </summary>
    private const int MaxValuesLength = 65_535;

    public AuditService(IAuditLogRepository auditLogRepository, ILogger<AuditService> logger)
    {
        _auditLogRepository = auditLogRepository ?? throw new ArgumentNullException(nameof(auditLogRepository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task RecordAsync(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var auditId = Guid.NewGuid().ToString();
        var createdAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

        var auditLog = new AuditLog
        {
            EntityTypeEntityId = $"{entry.EntityType}#{entry.EntityId}",
            CreatedAtAuditId = $"{createdAt}#{auditId}",
            Action = entry.Action,
            UserId = entry.UserId,
            UserEmail = entry.UserEmail,
            OldValues = Truncate(entry.OldValues, MaxValuesLength),
            NewValues = Truncate(entry.NewValues, MaxValuesLength),
            CreatedAt = createdAt
        };

        _logger.LogInformation(
            "Recording audit entry: {Action} on {EntityType}#{EntityId} by user {UserId}",
            entry.Action, entry.EntityType, entry.EntityId, entry.UserId);

        // PutAsync is the only write operation used — guarantees immutability
        // (no UpdateAsync or DeleteAsync calls on this table).
        // If this fails, the exception propagates so the caller reverts the original operation.
        await _auditLogRepository.PutAsync(auditLog);

        _logger.LogInformation(
            "Audit entry recorded successfully: AuditId={AuditId}, EntityType={EntityType}, EntityId={EntityId}",
            auditId, entry.EntityType, entry.EntityId);
    }

    /// <inheritdoc />
    public async Task<PagedResult<AuditLog>> QueryAsync(AuditQueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Ensure page and pageSize have valid defaults
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 20 : request.PageSize;

        IReadOnlyList<AuditLog> allLogs;

        if (!string.IsNullOrWhiteSpace(request.EntityType))
        {
            // Query by entity type using a scan with filter (entity type is part of PK prefix)
            var filters = new Dictionary<string, string>();
            // EntityType is embedded in PK as "EntityType#EntityId", so we scan and filter
            allLogs = await _auditLogRepository.ScanAsync();
            allLogs = allLogs
                .Where(log => log.EntityTypeEntityId.StartsWith($"{request.EntityType}#", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        else
        {
            // No entity type filter — fetch all records
            allLogs = await _auditLogRepository.ScanAsync();
        }

        // Apply date range filter
        if (request.StartDate.HasValue)
        {
            var startDateStr = request.StartDate.Value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            allLogs = allLogs
                .Where(log => string.Compare(log.CreatedAt, startDateStr, StringComparison.Ordinal) >= 0)
                .ToList();
        }

        if (request.EndDate.HasValue)
        {
            var endDateStr = request.EndDate.Value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            allLogs = allLogs
                .Where(log => string.Compare(log.CreatedAt, endDateStr, StringComparison.Ordinal) <= 0)
                .ToList();
        }

        // Apply user ID filter
        if (!string.IsNullOrWhiteSpace(request.UserId))
        {
            allLogs = allLogs
                .Where(log => log.UserId.Equals(request.UserId, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        // Order by CreatedAt descending
        var orderedLogs = allLogs
            .OrderByDescending(log => log.CreatedAt)
            .ToList();

        var totalItems = orderedLogs.Count;
        var totalPages = totalItems == 0 ? 1 : (int)Math.Ceiling((double)totalItems / pageSize);

        // Apply pagination
        var pagedItems = orderedLogs
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PagedResult<AuditLog>
        {
            Items = pagedItems.AsReadOnly(),
            TotalItems = totalItems,
            CurrentPage = page,
            TotalPages = totalPages,
            PageSize = pageSize
        };
    }

    /// <summary>
    /// Truncates a string to the specified maximum length.
    /// Returns null if the input is null.
    /// </summary>
    private static string? Truncate(string? value, int maxLength)
    {
        if (value == null)
            return null;

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
