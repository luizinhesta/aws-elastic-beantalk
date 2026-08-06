using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Enums;
using ProductManagerAws.Web.Models.Requests;
using ProductManagerAws.Web.Models.ViewModels;
using ProductManagerAws.Web.Services;

namespace ProductManagerAws.Web.Controllers;

/// <summary>
/// Handles stock movement operations: registration and history viewing.
/// Only Admin users can register movements.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class StockController : Controller
{
    private readonly IStockMovementService _stockMovementService;
    private readonly IProductService _productService;
    private readonly ILogger<StockController> _logger;

    private const int DefaultPageSize = 20;

    public StockController(
        IStockMovementService stockMovementService,
        IProductService productService,
        ILogger<StockController> logger)
    {
        _stockMovementService = stockMovementService;
        _productService = productService;
        _logger = logger;
    }

    /// <summary>
    /// GET /Stock/Register — Displays the stock movement registration form.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Register(string? productId = null)
    {
        var model = await BuildRegisterViewModelAsync();

        if (!string.IsNullOrEmpty(productId))
        {
            model.ProductId = productId;
        }

        return View(model);
    }

    /// <summary>
    /// POST /Stock/Register — Processes a stock movement registration.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(StockRegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            var refreshedModel = await BuildRegisterViewModelAsync();
            refreshedModel.ProductId = model.ProductId;
            refreshedModel.Type = model.Type;
            refreshedModel.Reason = model.Reason;
            refreshedModel.Quantity = model.Quantity;
            return View(refreshedModel);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return RedirectToAction("Login", "Account");
        }

        var request = new RegisterMovementRequest(
            model.ProductId,
            model.Type,
            model.Reason,
            model.Quantity);

        var result = await _stockMovementService.RegisterMovementAsync(request, userId);

        if (!result.IsSuccess)
        {
            var refreshedModel = await BuildRegisterViewModelAsync();
            refreshedModel.ProductId = model.ProductId;
            refreshedModel.Type = model.Type;
            refreshedModel.Reason = model.Reason;
            refreshedModel.Quantity = model.Quantity;
            refreshedModel.ErrorMessage = result.ErrorMessage;
            return View(refreshedModel);
        }

        _logger.LogInformation(
            "Stock movement registered via MVC: ProductId={ProductId}, Type={Type}, Quantity={Quantity}",
            model.ProductId, model.Type, model.Quantity);

        TempData["SuccessMessage"] = "Movimentação de estoque registrada com sucesso.";
        return RedirectToAction(nameof(History), new { productId = model.ProductId });
    }

    /// <summary>
    /// GET /Stock/History — Displays the movement history for a product.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> History(string productId, int page = 1)
    {
        if (string.IsNullOrWhiteSpace(productId))
        {
            return RedirectToAction(nameof(Register));
        }

        var product = await _productService.GetByIdAsync(productId);
        if (product == null)
        {
            TempData["ErrorMessage"] = "Produto não encontrado.";
            return RedirectToAction(nameof(Register));
        }

        if (page < 1) page = 1;

        var movements = await _stockMovementService.GetHistoryAsync(productId, page, DefaultPageSize);

        var model = new StockHistoryViewModel
        {
            Product = product,
            Movements = movements,
            CurrentPage = page,
            ProductId = productId
        };

        return View(model);
    }

    /// <summary>
    /// Builds the StockRegisterViewModel with dropdown options populated.
    /// </summary>
    private async Task<StockRegisterViewModel> BuildRegisterViewModelAsync()
    {
        // Get all active products for the dropdown
        var searchResult = await _productService.SearchAsync(new Models.Pagination.ProductSearchRequest
        {
            Page = 1,
            PageSize = 1000, // Load all products for the dropdown
            SortBy = "Name",
            SortDirection = "asc"
        });

        var model = new StockRegisterViewModel
        {
            Products = searchResult.Items
                .Select(p => new SelectListItem
                {
                    Value = p.ProductId,
                    Text = $"{p.Name} (SKU: {p.Sku}) — Estoque: {p.StockQuantity}"
                })
                .ToList(),

            MovementTypes = Enum.GetValues<MovementType>()
                .Select(t => new SelectListItem
                {
                    Value = t.ToString(),
                    Text = GetMovementTypeDisplayName(t)
                })
                .ToList(),

            MovementReasons = Enum.GetValues<MovementReason>()
                .Select(r => new SelectListItem
                {
                    Value = r.ToString(),
                    Text = GetMovementReasonDisplayName(r)
                })
                .ToList()
        };

        return model;
    }

    private static string GetMovementTypeDisplayName(MovementType type) => type switch
    {
        MovementType.Entry => "Entrada",
        MovementType.Exit => "Saída",
        MovementType.Adjustment => "Ajuste",
        _ => type.ToString()
    };

    private static string GetMovementReasonDisplayName(MovementReason reason) => reason switch
    {
        MovementReason.Purchase => "Compra",
        MovementReason.Sale => "Venda",
        MovementReason.Return => "Devolução",
        MovementReason.Loss => "Perda",
        MovementReason.InventoryCorrection => "Correção de Inventário",
        _ => reason.ToString()
    };
}
