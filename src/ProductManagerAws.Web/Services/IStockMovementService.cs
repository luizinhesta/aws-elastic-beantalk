using ProductManagerAws.Web.Models;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for registering stock movements (entries, exits, adjustments)
/// with atomic stock updates and querying movement history with pagination.
/// </summary>
public interface IStockMovementService
{
    /// <summary>
    /// Registers a stock movement, atomically updating the product's StockQuantity.
    /// Validates: Quantity between 1 and 99,999, ProductId exists, sufficient stock for exits.
    /// Records PreviousQuantity and NewQuantity in the movement.
    /// </summary>
    Task<Result<StockMovement>> RegisterMovementAsync(RegisterMovementRequest request, string userId);

    /// <summary>
    /// Gets movement history for a product, ordered by CreatedAt descending,
    /// with pagination (max 20 items per page).
    /// </summary>
    Task<PagedResult<StockMovement>> GetHistoryAsync(string productId, int page, int pageSize);
}
