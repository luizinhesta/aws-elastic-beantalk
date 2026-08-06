using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;

namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for the Users Index page with pagination.
/// </summary>
public class UserIndexViewModel
{
    public PagedResult<User> Users { get; set; } = new();
    public int CurrentPage { get; set; } = 1;
}
