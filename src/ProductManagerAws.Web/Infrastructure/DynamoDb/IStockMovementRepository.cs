using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// Typed repository interface for StockMovement entity operations.
/// </summary>
public interface IStockMovementRepository : IDynamoDbRepository<StockMovement>
{
    /// <summary>
    /// Gets the movement history for a product, ordered by creation date descending.
    /// </summary>
    Task<IReadOnlyList<StockMovement>> GetByProductIdAsync(string productId);
}
