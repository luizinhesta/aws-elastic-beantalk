using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.ViewModels;
using ProductManagerAws.Web.Services;

namespace ProductManagerAws.Web.Controllers;

/// <summary>
/// Handles audit log consultation. Restricted to Admin users only.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class AuditController : Controller
{
    private readonly IAuditService _auditService;
    private readonly ILogger<AuditController> _logger;

    private const int PageSize = 20;

    public AuditController(IAuditService auditService, ILogger<AuditController> logger)
    {
        _auditService = auditService;
        _logger = logger;
    }

    /// <summary>
    /// GET /Audit — Displays audit log records with filters and pagination.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? startDate,
        DateTime? endDate,
        string? entityType,
        string? userId,
        int page = 1)
    {
        if (page < 1) page = 1;

        var request = new AuditQueryRequest
        {
            StartDate = startDate,
            EndDate = endDate,
            EntityType = string.IsNullOrWhiteSpace(entityType) ? null : entityType.Trim(),
            UserId = string.IsNullOrWhiteSpace(userId) ? null : userId.Trim(),
            Page = page,
            PageSize = PageSize
        };

        var results = await _auditService.QueryAsync(request);

        var viewModel = new AuditIndexViewModel
        {
            StartDate = startDate,
            EndDate = endDate,
            EntityType = entityType,
            UserId = userId,
            Results = results,
            CurrentPage = page
        };

        return View(viewModel);
    }
}
