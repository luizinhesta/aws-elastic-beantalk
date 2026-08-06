using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ProductManagerAws.Web.Controllers;

/// <summary>
/// Handles error pages for the application.
/// All actions allow anonymous access since error pages must be accessible
/// regardless of authentication state.
/// </summary>
[AllowAnonymous]
public class ErrorController : Controller
{
    /// <summary>
    /// Handles status code re-execution from UseStatusCodePagesWithReExecute.
    /// Maps status codes to their appropriate error views.
    /// </summary>
    [Route("/status-code/{statusCode}")]
    public new IActionResult StatusCode(int statusCode)
    {
        Response.StatusCode = statusCode;
        return statusCode switch
        {
            404 => View("NotFound"),
            403 => View("AccessDenied"),
            _ => View("Error")
        };
    }

    /// <summary>
    /// Displays the generic error page with correlation ID.
    /// Route: /error
    /// </summary>
    [Route("/error")]
    public IActionResult Error([FromQuery] string? correlationId)
    {
        // If correlation ID was not passed via query string, try to get it from HttpContext.Items
        var id = correlationId ?? HttpContext.Items["CorrelationId"]?.ToString();
        ViewBag.CorrelationId = id;
        return View();
    }

    /// <summary>
    /// Displays the 404 Not Found page.
    /// Route: /not-found
    /// </summary>
    [Route("/not-found")]
    public new IActionResult NotFound()
    {
        Response.StatusCode = 404;
        return View();
    }

    /// <summary>
    /// Displays the 403 Access Denied page.
    /// Route: /access-denied
    /// </summary>
    [Route("/access-denied")]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = 403;
        return View();
    }
}
