using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;

namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for displaying the stock movement history of a product.
/// </summary>
public class StockHistoryViewModel
{
    /// <summary>
    /// The product whose history is being displayed.
    /// </summary>
    public Product? Product { get; set; }

    /// <summary>
    /// Paged list of stock movements.
    /// </summary>
    public PagedResult<StockMovement> Movements { get; set; } = new()
    {
        Items = Array.Empty<StockMovement>(),
        TotalItems = 0,
        CurrentPage = 1,
        TotalPages = 1,
        PageSize = 20
    };

    /// <summary>
    /// Current page number for pagination.
    /// </summary>
    public int CurrentPage { get; set; } = 1;

    /// <summary>
    /// Product ID for building pagination links.
    /// </summary>
    public string ProductId { get; set; } = string.Empty;
}
