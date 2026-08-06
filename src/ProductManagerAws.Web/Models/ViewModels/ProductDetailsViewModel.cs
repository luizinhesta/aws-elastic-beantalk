namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for the product details and index views,
/// including the resolved image URL or placeholder indicator.
/// </summary>
public class ProductDetailsViewModel
{
    public string ProductId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    public int LowStockThreshold { get; set; }
    public string Status { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;

    /// <summary>
    /// Pre-signed URL for the product image, or null if no image exists.
    /// When null, views should display the placeholder image.
    /// </summary>
    public string? ImageUrl { get; set; }

    /// <summary>
    /// Indicates whether the product has an image stored in S3.
    /// </summary>
    public bool HasImage => !string.IsNullOrEmpty(ImageUrl);
}
