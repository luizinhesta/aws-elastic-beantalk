using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;
using ProductManagerAws.Web.Services;
using System.Security.Claims;

namespace ProductManagerAws.Web.ApiControllers;

/// <summary>
/// REST API controller for product CRUD operations.
/// Reuses the same ProductService business logic as the MVC pages.
/// </summary>
[Route("api/products")]
[ApiController]
[IgnoreAntiforgeryToken]
[Authorize(Policy = AuthorizationPolicies.AdminOrViewer)]
public class ProductsApiController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly ILogger<ProductsApiController> _logger;

    private const int MaxPageSize = 50;
    private const int DefaultPageSize = 20;

    public ProductsApiController(
        IProductService productService,
        ILogger<ProductsApiController> logger)
    {
        _productService = productService;
        _logger = logger;
    }

    /// <summary>
    /// Lists products with optional search, filtering, and pagination.
    /// </summary>
    /// <param name="search">Optional search term (matches Name or SKU)</param>
    /// <param name="category">Optional category filter</param>
    /// <param name="status">Optional status filter (Active/Inactive)</param>
    /// <param name="stockFilter">Optional stock filter</param>
    /// <param name="page">Page number (default: 1)</param>
    /// <param name="pageSize">Items per page (default: 20, max: 50)</param>
    /// <param name="sortBy">Sort field (Name, Price, StockQuantity, CreatedAt)</param>
    /// <param name="sortDirection">Sort direction (asc/desc)</param>
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? search = null,
        [FromQuery] string? category = null,
        [FromQuery] string? status = null,
        [FromQuery] string? stockFilter = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultPageSize,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDirection = null)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = DefaultPageSize;
        if (pageSize > MaxPageSize) pageSize = MaxPageSize;

        var request = new ProductSearchRequest
        {
            SearchTerm = search,
            Category = category,
            Status = status,
            StockFilter = stockFilter,
            Page = page,
            PageSize = pageSize,
            SortBy = sortBy,
            SortDirection = sortDirection
        };

        var result = await _productService.SearchAsync(request);

        return Ok(new
        {
            items = result.Items,
            totalItems = result.TotalItems,
            currentPage = result.CurrentPage,
            totalPages = result.TotalPages,
            pageSize = result.PageSize
        });
    }

    /// <summary>
    /// Gets a product by its ID.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var product = await _productService.GetByIdAsync(id);

        if (product == null || product.IsDeleted)
        {
            return NotFound(new { statusCode = 404, error = "Produto não encontrado." });
        }

        return Ok(product);
    }

    /// <summary>
    /// Creates a new product.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Create([FromBody] CreateProductRequest request)
    {
        var userId = GetUserId();
        var result = await _productService.CreateAsync(request, userId);

        if (!result.IsSuccess)
        {
            var errorMessage = result.ErrorMessage!;

            if (errorMessage.Contains("SKU", StringComparison.OrdinalIgnoreCase) &&
                errorMessage.Contains("já", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(new { statusCode = 409, error = errorMessage });
            }

            return BadRequest(new { statusCode = 400, error = errorMessage });
        }

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Value!.ProductId },
            result.Value);
    }

    /// <summary>
    /// Updates an existing product.
    /// </summary>
    [HttpPut("{id}")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateProductRequest request)
    {
        var userId = GetUserId();
        var result = await _productService.UpdateAsync(id, request, userId);

        if (!result.IsSuccess)
        {
            var errorMessage = result.ErrorMessage!;

            if (errorMessage.Contains("não encontrado", StringComparison.OrdinalIgnoreCase) ||
                errorMessage.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return NotFound(new { statusCode = 404, error = errorMessage });
            }

            if (errorMessage.Contains("SKU", StringComparison.OrdinalIgnoreCase) &&
                errorMessage.Contains("já", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(new { statusCode = 409, error = errorMessage });
            }

            return BadRequest(new { statusCode = 400, error = errorMessage });
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Logically deletes a product (sets IsDeleted=true).
    /// </summary>
    [HttpDelete("{id}")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Delete(string id)
    {
        var product = await _productService.GetByIdAsync(id);
        if (product == null || product.IsDeleted)
        {
            return NotFound(new { statusCode = 404, error = "Produto não encontrado." });
        }

        var userId = GetUserId();
        var result = await _productService.DeleteAsync(id, userId);

        if (!result.IsSuccess)
        {
            return BadRequest(new { statusCode = 400, error = result.ErrorMessage });
        }

        return Ok(new { statusCode = 200, message = "Produto excluído com sucesso." });
    }

    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }
}
