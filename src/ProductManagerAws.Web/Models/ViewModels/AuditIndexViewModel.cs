using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;

namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for the Audit Index page, carrying filter criteria and paged results.
/// </summary>
public class AuditIndexViewModel
{
    // Filter fields
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? EntityType { get; set; }
    public string? UserId { get; set; }

    // Paged results
    public PagedResult<AuditLog> Results { get; set; } = new();

    // Current page for pagination links
    public int CurrentPage { get; set; } = 1;
}
