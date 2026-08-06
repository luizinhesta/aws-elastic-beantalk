using ProductManagerAws.Web.Models;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for product CRUD operations, validation,
/// logical deletion, deactivation, and search with filtering/pagination.
/// </summary>
public interface IProductService
{
    /// <summary>
    /// Creates a new product after validating all fields and ensuring SKU uniqueness.
    /// </summary>
    Task<Result<Product>> CreateAsync(CreateProductRequest request, string userId);

    /// <summary>
    /// Updates an existing product after validating all fields and ensuring SKU uniqueness.
    /// Records audit entry with old and new values.
    /// </summary>
    Task<Result<Product>> UpdateAsync(string productId, UpdateProductRequest request, string userId);

    /// <summary>
    /// Performs a logical deletion by setting IsDeleted=true.
    /// Records audit entry.
    /// </summary>
    Task<Result> DeleteAsync(string productId, string userId);

    /// <summary>
    /// Deactivates a product by setting Status=Inactive.
    /// Records audit entry.
    /// </summary>
    Task<Result> DeactivateAsync(string productId, string userId);

    /// <summary>
    /// Gets a product by its ID. Returns null if not found.
    /// </summary>
    Task<Product?> GetByIdAsync(string productId);

    /// <summary>
    /// Searches products with filtering, pagination, and sorting.
    /// Excludes logically deleted products.
    /// </summary>
    Task<PagedResult<Product>> SearchAsync(ProductSearchRequest request);
}
