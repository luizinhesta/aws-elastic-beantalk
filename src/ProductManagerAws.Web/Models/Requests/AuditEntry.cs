namespace ProductManagerAws.Web.Models.Requests;

public record AuditEntry(
    string EntityType,
    string EntityId,
    string Action,
    string UserId,
    string UserEmail,
    string? OldValues,
    string? NewValues);
