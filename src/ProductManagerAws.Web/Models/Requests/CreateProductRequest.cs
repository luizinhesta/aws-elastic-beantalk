namespace ProductManagerAws.Web.Models.Requests;

public record CreateProductRequest(
    string Name,
    string Sku,
    string Category,
    string? Description,
    decimal Price,
    int StockQuantity,
    int LowStockThreshold,
    string? ImageUrl);
