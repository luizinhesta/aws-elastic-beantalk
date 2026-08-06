using System.Net;
using System.Text.Json;

namespace ProductManagerAws.Web.Middleware;

/// <summary>
/// Middleware that captures unhandled exceptions and returns appropriate error responses.
/// Uses the correlation ID from HttpContext.Items (set by CorrelationIdMiddleware) or generates a new one.
/// In Production: hides stack traces and internal details.
/// In Development: includes exception details for debugging.
/// For AJAX/fetch requests: returns JSON.
/// For page requests: redirects to /error.
/// </summary>
public class GlobalErrorHandlingMiddleware
{
    private const string CorrelationIdItemKey = "CorrelationId";
    private const string GenericErrorMessage = "An unexpected error occurred. Please try again or contact support.";

    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalErrorHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalErrorHandlingMiddleware(
        RequestDelegate next,
        ILogger<GlobalErrorHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        // Get correlation ID from HttpContext.Items (already set by CorrelationIdMiddleware)
        // or generate a new one if not available
        var correlationId = context.Items[CorrelationIdItemKey]?.ToString();
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString();
            context.Items[CorrelationIdItemKey] = correlationId;
        }

        // Log the error with correlation ID
        _logger.LogError(
            exception,
            "Unhandled exception occurred. CorrelationId: {CorrelationId}, Path: {Path}",
            correlationId,
            context.Request.Path);

        // Determine if this is an AJAX/fetch request
        if (IsAjaxRequest(context))
        {
            await WriteJsonErrorResponse(context, correlationId, exception);
        }
        else
        {
            RedirectToErrorPage(context, correlationId, exception);
        }
    }

    private static bool IsAjaxRequest(HttpContext context)
    {
        var request = context.Request;

        // Check X-Requested-With header (jQuery AJAX)
        if (string.Equals(
            request.Headers["X-Requested-With"].FirstOrDefault(),
            "XMLHttpRequest",
            StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Check Accept header for application/json (fetch API)
        var acceptHeader = request.Headers.Accept.FirstOrDefault();
        if (!string.IsNullOrEmpty(acceptHeader) &&
            acceptHeader.Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private async Task WriteJsonErrorResponse(HttpContext context, string correlationId, Exception exception)
    {
        context.Response.Clear();
        context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
        context.Response.ContentType = "application/json";

        object responseBody;

        if (_environment.IsDevelopment())
        {
            responseBody = new
            {
                correlationId,
                message = GenericErrorMessage,
                error = exception.Message,
                stackTrace = exception.StackTrace
            };
        }
        else
        {
            responseBody = new
            {
                correlationId,
                message = GenericErrorMessage
            };
        }

        var jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        await context.Response.WriteAsync(
            JsonSerializer.Serialize(responseBody, jsonOptions));
    }

    private void RedirectToErrorPage(HttpContext context, string correlationId, Exception exception)
    {
        context.Response.Clear();

        if (_environment.IsDevelopment())
        {
            var encodedMessage = Uri.EscapeDataString(exception.Message);
            var encodedStackTrace = Uri.EscapeDataString(exception.StackTrace ?? string.Empty);
            context.Response.Redirect(
                $"/error?correlationId={correlationId}&message={encodedMessage}&stackTrace={encodedStackTrace}");
        }
        else
        {
            context.Response.Redirect($"/error?correlationId={correlationId}");
        }
    }
}

/// <summary>
/// Extension method to register the GlobalErrorHandlingMiddleware in the application pipeline.
/// </summary>
public static class GlobalErrorHandlingMiddlewareExtensions
{
    public static IApplicationBuilder UseGlobalErrorHandling(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<GlobalErrorHandlingMiddleware>();
    }
}
