using System.Security.Claims;

namespace ProductManagerAws.Web.Middleware;

/// <summary>
/// Middleware that generates or propagates the X-Correlation-Id header on each request.
/// Stores the correlation ID in HttpContext.Items and adds it to the ILogger scope
/// so all log entries during the request include CorrelationId and UserId (when authenticated).
/// </summary>
public class CorrelationIdMiddleware
{
    private const string CorrelationIdHeaderName = "X-Correlation-Id";
    private const string CorrelationIdItemKey = "CorrelationId";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // 1. Check if X-Correlation-Id header exists in the incoming request
        var correlationId = context.Request.Headers[CorrelationIdHeaderName].FirstOrDefault();

        // 2. If not present, generate a new UUID v4
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString();
        }

        // 3. Store in HttpContext.Items for use by other middleware/services
        context.Items[CorrelationIdItemKey] = correlationId;

        // 4. Add correlation ID to the response headers
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationIdHeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // 5. Build the scope dictionary with CorrelationId and optionally UserId
        var scopeState = new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlationId
        };

        // Include UserId when the user is authenticated
        var userId = context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrEmpty(userId))
        {
            scopeState["UserId"] = userId;
        }

        // 6. Create ILogger scope that includes CorrelationId (and UserId) in all log entries
        using (_logger.BeginScope(scopeState))
        {
            await _next(context);
        }
    }
}

/// <summary>
/// Extension method to register the CorrelationIdMiddleware in the application pipeline.
/// </summary>
public static class CorrelationIdMiddlewareExtensions
{
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<CorrelationIdMiddleware>();
    }
}
