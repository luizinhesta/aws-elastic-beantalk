using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;

namespace ProductManagerAws.Web.Models.ViewModels;

public class ProductListViewModel
{
    public IReadOnlyList<Product> Products { get; set; } = Array.Empty<Product>();
    public int TotalItems { get; set; }
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; }
    public int PageSize { get; set; } = 20;

    // Search filters
    public string? SearchTerm { get; set; }
    public string? Category { get; set; }
    public string? Status { get; set; }
    public string? StockFilter { get; set; }
    public string? SortBy { get; set; }
    public string? SortDirection { get; set; }
}
