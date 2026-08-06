using System.Text.Json;
using System.Text.RegularExpressions;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Implementation of IProductService handling product CRUD, validation,
/// logical deletion, deactivation, search, and audit integration.
/// </summary>
public class ProductService : IProductService
{
    private static readonly Regex SkuRegex = new(@"^[a-zA-Z0-9\-]+$", RegexOptions.Compiled);

    private const int MaxPageSize = 20;
    private const decimal MaxPrice = 99_999_999.99m;
    private const int MaxStockQuantity = 99_999_999;
    private const int MaxNameLength = 200;
    private const int MaxSkuLength = 50;

    private readonly IProductRepository _productRepository;
    private readonly IAuditService _auditService;
    private readonly ILogger<ProductService> _logger;

    public ProductService(
        IProductRepository productRepository,
        IAuditService auditService,
        ILogger<ProductService> logger)
    {
        _productRepository = productRepository;
        _auditService = auditService;
        _logger = logger;
    }

    public async Task<Result<Product>> CreateAsync(CreateProductRequest request, string userId)
    {
        var validationError = ValidateProductFields(request.Name, request.Sku, request.Price,
            request.StockQuantity, request.LowStockThreshold);

        if (validationError is not null)
            return Result<Product>.Failure(validationError);

        // Check SKU uniqueness
        var existingProduct = await _productRepository.GetBySkuAsync(request.Sku);
        if (existingProduct is not null)
            return Result<Product>.Failure("O SKU informado já está em uso.");

        var now = DateTime.UtcNow.ToString("o");
        var product = new Product
        {
            ProductId = Guid.NewGuid().ToString(),
            Name = request.Name,
            Sku = request.Sku,
            Category = request.Category,
            Description = request.Description,
            Price = request.Price,
            StockQuantity = request.StockQuantity,
            LowStockThreshold = request.LowStockThreshold,
            Status = "Active",
            IsDeleted = false,
            ImageUrl = request.ImageUrl,
            CreatedAt = now,
            UpdatedAt = now
        };

        await _productRepository.PutAsync(product);

        _logger.LogInformation("Product created: {ProductId} by user {UserId}", product.ProductId, userId);

        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "Product",
            EntityId: product.ProductId,
            Action: "Create",
            UserId: userId,
            UserEmail: string.Empty,
            OldValues: null,
            NewValues: JsonSerializer.Serialize(product)));

        return Result<Product>.Success(product);
    }

    public async Task<Result<Product>> UpdateAsync(string productId, UpdateProductRequest request, string userId)
    {
        var validationError = ValidateProductFields(request.Name, request.Sku, request.Price,
            request.StockQuantity, request.LowStockThreshold);

        if (validationError is not null)
            return Result<Product>.Failure(validationError);

        var existingProduct = await _productRepository.GetByIdAsync(productId);
        if (existingProduct is null)
            return Result<Product>.Failure("Produto não encontrado.");

        // Check SKU uniqueness (only if changed)
        if (!string.Equals(existingProduct.Sku, request.Sku, StringComparison.OrdinalIgnoreCase))
        {
            var skuHolder = await _productRepository.GetBySkuAsync(request.Sku);
            if (skuHolder is not null)
                return Result<Product>.Failure("O SKU informado já está em uso.");
        }

        var oldValues = JsonSerializer.Serialize(existingProduct);

        existingProduct.Name = request.Name;
        existingProduct.Sku = request.Sku;
        existingProduct.Category = request.Category;
        existingProduct.Description = request.Description;
        existingProduct.Price = request.Price;
        existingProduct.StockQuantity = request.StockQuantity;
        existingProduct.LowStockThreshold = request.LowStockThreshold;
        existingProduct.ImageUrl = request.ImageUrl;
        existingProduct.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _productRepository.PutAsync(existingProduct);

        _logger.LogInformation("Product updated: {ProductId} by user {UserId}", productId, userId);

        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "Product",
            EntityId: productId,
            Action: "Update",
            UserId: userId,
            UserEmail: string.Empty,
            OldValues: oldValues,
            NewValues: JsonSerializer.Serialize(existingProduct)));

        return Result<Product>.Success(existingProduct);
    }

    public async Task<Result> DeleteAsync(string productId, string userId)
    {
        var product = await _productRepository.GetByIdAsync(productId);
        if (product is null)
            return Result.Failure("Produto não encontrado.");

        var oldValues = JsonSerializer.Serialize(product);

        product.IsDeleted = true;
        product.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _productRepository.PutAsync(product);

        _logger.LogInformation("Product deleted (logical): {ProductId} by user {UserId}", productId, userId);

        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "Product",
            EntityId: productId,
            Action: "Delete",
            UserId: userId,
            UserEmail: string.Empty,
            OldValues: oldValues,
            NewValues: JsonSerializer.Serialize(product)));

        return Result.Success();
    }

    public async Task<Result> DeactivateAsync(string productId, string userId)
    {
        var product = await _productRepository.GetByIdAsync(productId);
        if (product is null)
            return Result.Failure("Produto não encontrado.");

        var oldValues = JsonSerializer.Serialize(product);

        product.Status = "Inactive";
        product.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _productRepository.PutAsync(product);

        _logger.LogInformation("Product deactivated: {ProductId} by user {UserId}", productId, userId);

        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "Product",
            EntityId: productId,
            Action: "Update",
            UserId: userId,
            UserEmail: string.Empty,
            OldValues: oldValues,
            NewValues: JsonSerializer.Serialize(product)));

        return Result.Success();
    }

    public async Task<Product?> GetByIdAsync(string productId)
    {
        return await _productRepository.GetByIdAsync(productId);
    }

    public async Task<PagedResult<Product>> SearchAsync(ProductSearchRequest request)
    {
        // Ensure page size does not exceed maximum
        var pageSize = Math.Min(request.PageSize > 0 ? request.PageSize : MaxPageSize, MaxPageSize);
        var page = request.Page > 0 ? request.Page : 1;

        // Fetch all products (DynamoDB scan — fine for a monolith with moderate data)
        var allProducts = await _productRepository.ScanAsync();

        // Apply filters
        var filtered = allProducts
            .Where(p => !p.IsDeleted)
            .AsEnumerable();

        // Search term filter (Name or SKU contains term, case-insensitive)
        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            var term = request.SearchTerm.Trim();
            filtered = filtered.Where(p =>
                p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Sku.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        // Category filter
        if (!string.IsNullOrWhiteSpace(request.Category))
        {
            filtered = filtered.Where(p =>
                string.Equals(p.Category, request.Category, StringComparison.OrdinalIgnoreCase));
        }

        // Status filter
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            filtered = filtered.Where(p =>
                string.Equals(p.Status, request.Status, StringComparison.OrdinalIgnoreCase));
        }

        // Stock filter
        if (!string.IsNullOrWhiteSpace(request.StockFilter))
        {
            filtered = request.StockFilter.ToLowerInvariant() switch
            {
                "out_of_stock" => filtered.Where(p => p.StockQuantity == 0),
                "low_stock" => filtered.Where(p => p.StockQuantity > 0 && p.StockQuantity <= p.LowStockThreshold),
                _ => filtered
            };
        }

        // Apply sorting
        var sortedList = ApplySorting(filtered, request.SortBy, request.SortDirection).ToList();

        var totalItems = sortedList.Count;
        var totalPages = totalItems == 0 ? 1 : (int)Math.Ceiling((double)totalItems / pageSize);

        var items = sortedList
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PagedResult<Product>
        {
            Items = items,
            TotalItems = totalItems,
            CurrentPage = page,
            TotalPages = totalPages,
            PageSize = pageSize
        };
    }

    private static IEnumerable<Product> ApplySorting(
        IEnumerable<Product> products, string? sortBy, string? sortDirection)
    {
        var descending = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);

        return (sortBy?.ToLowerInvariant()) switch
        {
            "name" => descending
                ? products.OrderByDescending(p => p.Name, StringComparer.OrdinalIgnoreCase)
                : products.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            "price" => descending
                ? products.OrderByDescending(p => p.Price)
                : products.OrderBy(p => p.Price),
            "stockquantity" => descending
                ? products.OrderByDescending(p => p.StockQuantity)
                : products.OrderBy(p => p.StockQuantity),
            "createdat" => descending
                ? products.OrderByDescending(p => p.CreatedAt)
                : products.OrderBy(p => p.CreatedAt),
            _ => descending
                ? products.OrderByDescending(p => p.CreatedAt)
                : products.OrderBy(p => p.CreatedAt)
        };
    }

    private static string? ValidateProductFields(
        string name, string sku, decimal price, int stockQuantity, int lowStockThreshold)
    {
        var errors = new List<string>();

        // Name validation
        if (string.IsNullOrWhiteSpace(name))
            errors.Add("Name é obrigatório.");
        else if (name.Length > MaxNameLength)
            errors.Add($"Name deve ter no máximo {MaxNameLength} caracteres.");

        // SKU validation
        if (string.IsNullOrWhiteSpace(sku))
            errors.Add("SKU é obrigatório.");
        else
        {
            if (sku.Length > MaxSkuLength)
                errors.Add($"SKU deve ter no máximo {MaxSkuLength} caracteres.");
            if (!SkuRegex.IsMatch(sku))
                errors.Add("SKU deve conter apenas caracteres alfanuméricos e hífens.");
        }

        // Price validation
        if (price < 0)
            errors.Add("Price deve ser maior ou igual a 0.");
        else if (price > MaxPrice)
            errors.Add($"Price deve ser menor ou igual a {MaxPrice:N2}.");

        // StockQuantity validation
        if (stockQuantity < 0)
            errors.Add("StockQuantity deve ser maior ou igual a 0.");
        else if (stockQuantity > MaxStockQuantity)
            errors.Add($"StockQuantity deve ser menor ou igual a {MaxStockQuantity}.");

        // LowStockThreshold validation
        if (lowStockThreshold < 0)
            errors.Add("LowStockThreshold deve ser maior ou igual a 0.");
        else if (lowStockThreshold > MaxStockQuantity)
            errors.Add($"LowStockThreshold deve ser menor ou igual a {MaxStockQuantity}.");

        return errors.Count > 0 ? string.Join(" ", errors) : null;
    }
}
