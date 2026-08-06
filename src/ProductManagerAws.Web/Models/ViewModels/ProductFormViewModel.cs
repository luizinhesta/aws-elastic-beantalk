using System.ComponentModel.DataAnnotations;

namespace ProductManagerAws.Web.Models.ViewModels;

public class ProductFormViewModel
{
    public string? ProductId { get; set; }

    [Required(ErrorMessage = "O nome é obrigatório.")]
    [MaxLength(200, ErrorMessage = "O nome deve ter no máximo 200 caracteres.")]
    [Display(Name = "Nome")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "O SKU é obrigatório.")]
    [MaxLength(50, ErrorMessage = "O SKU deve ter no máximo 50 caracteres.")]
    [RegularExpression(@"^[a-zA-Z0-9\-]+$", ErrorMessage = "O SKU deve conter apenas letras, números e hífens.")]
    [Display(Name = "SKU")]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessage = "A categoria é obrigatória.")]
    [Display(Name = "Categoria")]
    public string Category { get; set; } = string.Empty;

    [Display(Name = "Descrição")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "O preço é obrigatório.")]
    [Range(0, 99999999.99, ErrorMessage = "O preço deve estar entre 0 e 99.999.999,99.")]
    [Display(Name = "Preço")]
    public decimal Price { get; set; }

    [Required(ErrorMessage = "A quantidade em estoque é obrigatória.")]
    [Range(0, 99999999, ErrorMessage = "A quantidade deve estar entre 0 e 99.999.999.")]
    [Display(Name = "Quantidade em Estoque")]
    public int StockQuantity { get; set; }

    [Required(ErrorMessage = "O limite de estoque baixo é obrigatório.")]
    [Range(0, 99999999, ErrorMessage = "O limite deve estar entre 0 e 99.999.999.")]
    [Display(Name = "Limite Estoque Baixo")]
    public int LowStockThreshold { get; set; }

    [Display(Name = "Imagem")]
    public IFormFile? ImageFile { get; set; }

    public string? ExistingImageUrl { get; set; }

    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }

    public bool IsEdit => !string.IsNullOrEmpty(ProductId);
}
