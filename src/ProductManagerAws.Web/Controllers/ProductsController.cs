using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;
using ProductManagerAws.Web.Models.ViewModels;
using ProductManagerAws.Web.Services;
using System.Security.Claims;

namespace ProductManagerAws.Web.Controllers;

/// <summary>
/// MVC controller for product CRUD operations with image upload integration.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.AdminOrViewer)]
public class ProductsController : Controller
{
    private readonly IProductService _productService;
    private readonly IImageService _imageService;
    private readonly ILogger<ProductsController> _logger;

    public ProductsController(
        IProductService productService,
        IImageService imageService,
        ILogger<ProductsController> logger)
    {
        _productService = productService;
        _imageService = imageService;
        _logger = logger;
    }

    /// <summary>
    /// Lists products with search, filtering, and pagination.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index(string? search, string? category, string? status, int page = 1)
    {
        var request = new ProductSearchRequest
        {
            SearchTerm = search,
            Category = category,
            Status = status,
            StockFilter = null,
            Page = page,
            PageSize = 20,
            SortBy = "Name",
            SortDirection = "asc"
        };

        var result = await _productService.SearchAsync(request);

        // Resolve image URLs for all products with images
        var viewModels = new List<ProductDetailsViewModel>();
        foreach (var product in result.Items)
        {
            viewModels.Add(await MapToDetailsViewModel(product));
        }

        ViewBag.Search = search;
        ViewBag.Category = category;
        ViewBag.Status = status;
        ViewBag.CurrentPage = result.CurrentPage;
        ViewBag.TotalPages = result.TotalPages;
        ViewBag.TotalItems = result.TotalItems;

        return View(viewModels);
    }

    /// <summary>
    /// Shows product details with resolved image URL.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Details(string id)
    {
        var product = await _productService.GetByIdAsync(id);
        if (product == null)
            return NotFound();

        var viewModel = await MapToDetailsViewModel(product);
        return View(viewModel);
    }

    /// <summary>
    /// Shows the product creation form.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public IActionResult Create()
    {
        return View(new ProductCreateViewModel());
    }

    /// <summary>
    /// Handles product creation with optional image upload.
    /// Implements compensation: if DynamoDB save fails after image upload, deletes orphan image from S3.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Create(ProductCreateViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var userId = GetUserId();
        string? imageKey = null;

        // Handle image upload if provided
        if (model.ImageFile != null && model.ImageFile.Length > 0)
        {
            var uploadResult = await UploadImageAsync(model.ImageFile);
            if (uploadResult == null)
            {
                // Validation errors were added to ModelState
                return View(model);
            }
            imageKey = uploadResult.ImageKey;
        }

        // Create the product
        var request = new CreateProductRequest(
            Name: model.Name,
            Sku: model.Sku,
            Category: model.Category,
            Description: model.Description,
            Price: model.Price,
            StockQuantity: model.StockQuantity,
            LowStockThreshold: model.LowStockThreshold,
            ImageUrl: imageKey);

        var result = await _productService.CreateAsync(request, userId);

        if (!result.IsSuccess)
        {
            // Compensation: delete orphan image if product creation failed
            if (!string.IsNullOrEmpty(imageKey))
            {
                _logger.LogWarning(
                    "Product creation failed after image upload. Compensating by deleting orphan image. Key: {ImageKey}",
                    imageKey);
                await _imageService.DeleteAsync(imageKey);
            }

            ModelState.AddModelError(string.Empty, result.ErrorMessage!);
            return View(model);
        }

        TempData["SuccessMessage"] = "Produto criado com sucesso.";
        return RedirectToAction(nameof(Details), new { id = result.Value!.ProductId });
    }

    /// <summary>
    /// Shows the product edit form with current image.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Edit(string id)
    {
        var product = await _productService.GetByIdAsync(id);
        if (product == null)
            return NotFound();

        var viewModel = new ProductEditViewModel
        {
            ProductId = product.ProductId,
            Name = product.Name,
            Sku = product.Sku,
            Category = product.Category,
            Description = product.Description,
            Price = product.Price,
            StockQuantity = product.StockQuantity,
            LowStockThreshold = product.LowStockThreshold,
            ExistingImageKey = product.ImageUrl
        };

        // Resolve presigned URL for existing image
        if (!string.IsNullOrEmpty(product.ImageUrl))
        {
            viewModel.ExistingImageUrl = await _imageService.GetPresignedUrlAsync(product.ImageUrl);
        }

        return View(viewModel);
    }

    /// <summary>
    /// Handles product update with optional new image upload.
    /// Implements compensation: if DynamoDB update fails after image upload, deletes orphan image from S3.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Edit(ProductEditViewModel model)
    {
        if (!ModelState.IsValid)
        {
            // Re-resolve existing image URL for display
            if (!string.IsNullOrEmpty(model.ExistingImageKey))
            {
                model.ExistingImageUrl = await _imageService.GetPresignedUrlAsync(model.ExistingImageKey);
            }
            return View(model);
        }

        var userId = GetUserId();
        string? newImageKey = null;

        // Handle new image upload if provided
        if (model.ImageFile != null && model.ImageFile.Length > 0)
        {
            var uploadResult = await UploadImageAsync(model.ImageFile);
            if (uploadResult == null)
            {
                // Re-resolve existing image URL for display
                if (!string.IsNullOrEmpty(model.ExistingImageKey))
                {
                    model.ExistingImageUrl = await _imageService.GetPresignedUrlAsync(model.ExistingImageKey);
                }
                return View(model);
            }
            newImageKey = uploadResult.ImageKey;
        }

        // Determine the image key to save: new upload takes priority over existing
        var imageKeyToSave = newImageKey ?? model.ExistingImageKey;

        var request = new UpdateProductRequest(
            Name: model.Name,
            Sku: model.Sku,
            Category: model.Category,
            Description: model.Description,
            Price: model.Price,
            StockQuantity: model.StockQuantity,
            LowStockThreshold: model.LowStockThreshold,
            ImageUrl: imageKeyToSave);

        var result = await _productService.UpdateAsync(model.ProductId, request, userId);

        if (!result.IsSuccess)
        {
            // Compensation: delete orphan new image if product update failed
            if (!string.IsNullOrEmpty(newImageKey))
            {
                _logger.LogWarning(
                    "Product update failed after image upload. Compensating by deleting orphan image. Key: {ImageKey}",
                    newImageKey);
                await _imageService.DeleteAsync(newImageKey);
            }

            ModelState.AddModelError(string.Empty, result.ErrorMessage!);
            // Re-resolve existing image URL for display
            if (!string.IsNullOrEmpty(model.ExistingImageKey))
            {
                model.ExistingImageUrl = await _imageService.GetPresignedUrlAsync(model.ExistingImageKey);
            }
            return View(model);
        }

        // If a new image was uploaded and there was an old image, delete the old one
        if (!string.IsNullOrEmpty(newImageKey) && !string.IsNullOrEmpty(model.ExistingImageKey))
        {
            _logger.LogInformation(
                "Deleting old product image after successful update. OldKey: {OldImageKey}, NewKey: {NewImageKey}",
                model.ExistingImageKey, newImageKey);
            await _imageService.DeleteAsync(model.ExistingImageKey);
        }

        TempData["SuccessMessage"] = "Produto atualizado com sucesso.";
        return RedirectToAction(nameof(Details), new { id = model.ProductId });
    }

    /// <summary>
    /// Handles product logical deletion.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Delete(string id)
    {
        var userId = GetUserId();
        var result = await _productService.DeleteAsync(id, userId);

        if (!result.IsSuccess)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = "Produto excluído com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Handles product deactivation.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Deactivate(string id)
    {
        var userId = GetUserId();
        var result = await _productService.DeactivateAsync(id, userId);

        if (!result.IsSuccess)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = "Produto desativado com sucesso.";
        return RedirectToAction(nameof(Details), new { id });
    }

    #region Private Helpers

    /// <summary>
    /// Uploads an image file via IImageService. Returns the result or null if validation fails.
    /// Adds validation errors to ModelState on failure.
    /// </summary>
    private async Task<ImageUploadResult?> UploadImageAsync(IFormFile file)
    {
        using var stream = file.OpenReadStream();
        var result = await _imageService.UploadAsync(stream, file.FileName, file.ContentType);

        if (!result.IsSuccess)
        {
            ModelState.AddModelError("ImageFile", result.ErrorMessage!);
            return null;
        }

        return result.Value;
    }

    /// <summary>
    /// Maps a Product entity to a ProductDetailsViewModel, resolving the image URL via presigned URL.
    /// If the product has no image, ImageUrl will be null (views show placeholder).
    /// </summary>
    private async Task<ProductDetailsViewModel> MapToDetailsViewModel(Product product)
    {
        string? imageUrl = null;

        if (!string.IsNullOrEmpty(product.ImageUrl))
        {
            try
            {
                imageUrl = await _imageService.GetPresignedUrlAsync(product.ImageUrl);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to generate presigned URL for product image. ProductId: {ProductId}, ImageKey: {ImageKey}",
                    product.ProductId, product.ImageUrl);
            }
        }

        return new ProductDetailsViewModel
        {
            ProductId = product.ProductId,
            Name = product.Name,
            Sku = product.Sku,
            Category = product.Category,
            Description = product.Description,
            Price = product.Price,
            StockQuantity = product.StockQuantity,
            LowStockThreshold = product.LowStockThreshold,
            Status = product.Status,
            CreatedAt = product.CreatedAt,
            UpdatedAt = product.UpdatedAt,
            ImageUrl = imageUrl
        };
    }

    /// <summary>
    /// Gets the current user's ID from claims.
    /// </summary>
    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }

    #endregion
}
