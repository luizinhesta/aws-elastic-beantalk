using Microsoft.Extensions.Logging.Console;
using ProductManagerAws.Web.Infrastructure.Configuration;

namespace ProductManagerAws.Web.Extensions;

/// <summary>
/// Extension methods for configuring structured JSON logging with sensitive data redaction.
/// </summary>
public static class LoggingExtensions
{
    /// <summary>
    /// Configures structured JSON logging for CloudWatch integration.
    /// - JSON format with Timestamp (ISO 8601), Level, Message, CorrelationId, UserId, SourceContext, EventName
    /// - Sensitive data filtering (passwords, hashes, tokens, cookies are never logged)
    /// - Log level: Debug for Development, Information for Production
    /// </summary>
    public static WebApplicationBuilder AddStructuredLogging(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();

        // Add console logging with our custom redacted JSON formatter
        builder.Logging.AddConsole(options =>
        {
            options.FormatterName = RedactedJsonConsoleFormatter.FormatterName;
        });

        builder.Services.AddSingleton<ConsoleFormatter, RedactedJsonConsoleFormatter>();
        builder.Services.Configure<RedactedJsonConsoleFormatterOptions>(options =>
        {
            options.UseUtcTimestamp = true;
            options.IncludeScopes = true;
        });

        // Configure log levels based on environment
        if (builder.Environment.IsDevelopment())
        {
            builder.Logging.SetMinimumLevel(LogLevel.Debug);
        }
        else
        {
            builder.Logging.SetMinimumLevel(LogLevel.Information);
        }

        // Reduce noise from framework internals
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Information);
        builder.Logging.AddFilter("System", LogLevel.Warning);

        return builder;
    }
}
