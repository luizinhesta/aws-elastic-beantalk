using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using ProductManagerAws.Web.Models.Enums;

namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for the stock movement registration form.
/// </summary>
public class StockRegisterViewModel
{
    [Required(ErrorMessage = "O produto é obrigatório.")]
    [Display(Name = "Produto")]
    public string ProductId { get; set; } = string.Empty;

    [Required(ErrorMessage = "O tipo de movimentação é obrigatório.")]
    [Display(Name = "Tipo de Movimentação")]
    public MovementType Type { get; set; }

    [Required(ErrorMessage = "O motivo é obrigatório.")]
    [Display(Name = "Motivo")]
    public MovementReason Reason { get; set; }

    [Required(ErrorMessage = "A quantidade é obrigatória.")]
    [Range(1, 99999, ErrorMessage = "A quantidade deve estar entre 1 e 99.999.")]
    [Display(Name = "Quantidade")]
    public int Quantity { get; set; }

    /// <summary>
    /// Products available for selection in the dropdown.
    /// </summary>
    public List<SelectListItem> Products { get; set; } = new();

    /// <summary>
    /// Available movement types for dropdown.
    /// </summary>
    public List<SelectListItem> MovementTypes { get; set; } = new();

    /// <summary>
    /// Available movement reasons for dropdown.
    /// </summary>
    public List<SelectListItem> MovementReasons { get; set; } = new();

    /// <summary>
    /// Error message to display in the form (from service layer validation).
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Success message to display after a successful operation.
    /// </summary>
    public string? SuccessMessage { get; set; }
}
