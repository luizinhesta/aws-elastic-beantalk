using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Services;
using System.Security.Claims;

namespace ProductManagerAws.Web.Controllers;

/// <summary>
/// MVC controller for the dashboard page displaying product and system indicators.
/// Both Admin and Viewer roles can access the dashboard, with conditional content for Admin.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.AdminOrViewer)]
public class DashboardController : Controller
{
    private readonly IDashboardService _dashboardService;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(
        IDashboardService dashboardService,
        ILogger<DashboardController> logger)
    {
        _dashboardService = dashboardService;
        _logger = logger;
    }

    /// <summary>
    /// Displays the dashboard with indicators and conditional admin content.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var userRole = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

        _logger.LogInformation(
            "Dashboard accessed by user {UserId} with role {Role}",
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            userRole);

        var dashboardData = await _dashboardService.GetDashboardAsync(userRole);

        ViewBag.IsAdmin = userRole == AppRoles.Admin;

        return View(dashboardData);
    }
}
