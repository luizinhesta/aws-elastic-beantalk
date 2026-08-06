using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// Typed repository interface for Product entity operations.
/// </summary>
public interface IProductRepository : IDynamoDbRepository<Product>
{
    /// <summary>
    /// Gets a product by SKU using the Sku GSI.
    /// </summary>
    Task<Product?> GetBySkuAsync(string sku);

    /// <summary>
    /// Gets products by category using the Category GSI.
    /// </summary>
    Task<IReadOnlyList<Product>> GetByCategoryAsync(string category);

    /// <summary>
    /// Gets products by name using the Name GSI.
    /// </summary>
    Task<IReadOnlyList<Product>> GetByNameAsync(string name);

    /// <summary>
    /// Atomically updates the StockQuantity of a product using DynamoDB ConditionExpression.
    /// For exits/negative adjustments, the condition ensures StockQuantity >= quantity to prevent negative stock.
    /// Returns the previous stock quantity on success, or null if the condition failed (insufficient stock).
    /// </summary>
    /// <param name="productId">The product ID.</param>
    /// <param name="quantityDelta">The amount to add (positive) or subtract (negative) from stock.</param>
    /// <param name="isExit">If true, applies condition that current stock >= abs(quantityDelta).</param>
    /// <returns>The previous stock quantity before the update, or null if condition check failed.</returns>
    Task<int?> UpdateStockAtomicAsync(string productId, int quantityDelta, bool isExit);
}
