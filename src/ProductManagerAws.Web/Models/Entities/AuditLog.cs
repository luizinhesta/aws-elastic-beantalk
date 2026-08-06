namespace ProductManagerAws.Web.Models.Entities;

public class AuditLog
{
    public string EntityTypeEntityId { get; set; } = string.Empty;
    public string CreatedAtAuditId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string UserEmail { get; set; } = string.Empty;
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}
