using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace ProductManagerAws.Web.Infrastructure.Configuration;

/// <summary>
/// Custom console formatter that outputs structured JSON logs for CloudWatch
/// and automatically redacts sensitive data (passwords, hashes, tokens, cookies).
/// 
/// Output fields: Timestamp (ISO 8601), Level, Message, CorrelationId, UserId,
/// SourceContext, EventName, Exception (when present), Scopes (when present).
/// </summary>
public sealed class RedactedJsonConsoleFormatter : ConsoleFormatter
{
    public const string FormatterName = "redacted-json";

    private readonly IDisposable? _optionsReloadToken;
    private RedactedJsonConsoleFormatterOptions _options;

    public RedactedJsonConsoleFormatter(IOptionsMonitor<RedactedJsonConsoleFormatterOptions> options)
        : base(FormatterName)
    {
        _options = options.CurrentValue;
        _optionsReloadToken = options.OnChange(updatedOptions => _options = updatedOptions);
    }

    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
    {
        var message = logEntry.Formatter?.Invoke(logEntry.State, logEntry.Exception);
        if (message is null && logEntry.Exception is null)
            return;

        // Redact the formatted message
        var redactedMessage = message is not null
            ? SensitiveDataRedactor.RedactMessage(message)
            : null;

        using var output = new MemoryStream();
        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions
        {
            Indented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

        writer.WriteStartObject();

        // Timestamp in ISO 8601
        var timestamp = _options.UseUtcTimestamp
            ? DateTimeOffset.UtcNow
            : DateTimeOffset.Now;
        writer.WriteString("Timestamp", timestamp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));

        // Level
        writer.WriteString("Level", GetLogLevelString(logEntry.LogLevel));

        // EventId / EventName
        if (logEntry.EventId.Id != 0 || !string.IsNullOrEmpty(logEntry.EventId.Name))
        {
            writer.WriteString("EventName", logEntry.EventId.Name ?? logEntry.EventId.Id.ToString());
        }

        // SourceContext (category)
        writer.WriteString("SourceContext", logEntry.Category);

        // Message
        if (redactedMessage is not null)
        {
            writer.WriteString("Message", redactedMessage);
        }

        // Write structured state properties (redacted)
        if (logEntry.State is IReadOnlyCollection<KeyValuePair<string, object?>> stateProperties)
        {
            WriteRedactedState(writer, stateProperties);
        }

        // Write scopes (includes CorrelationId, UserId from CorrelationIdMiddleware)
        if (scopeProvider is not null && _options.IncludeScopes)
        {
            WriteScopeInformation(writer, scopeProvider);
        }

        // Exception
        if (logEntry.Exception is not null)
        {
            writer.WriteString("Exception", logEntry.Exception.ToString());
        }

        writer.WriteEndObject();
        writer.Flush();

        // Write the JSON line to output
        var json = Encoding.UTF8.GetString(output.ToArray());
        textWriter.WriteLine(json);
    }

    private static void WriteRedactedState(Utf8JsonWriter writer, IReadOnlyCollection<KeyValuePair<string, object?>> stateProperties)
    {
        foreach (var kvp in stateProperties)
        {
            // Skip the "{OriginalFormat}" entry as it's the message template
            if (kvp.Key == "{OriginalFormat}")
                continue;

            var value = SensitiveDataRedactor.IsSensitiveKey(kvp.Key)
                ? "[REDACTED]"
                : kvp.Value?.ToString();

            writer.WriteString(kvp.Key, value ?? "null");
        }
    }

    private static void WriteScopeInformation(Utf8JsonWriter writer, IExternalScopeProvider scopeProvider)
    {
        scopeProvider.ForEachScope((scope, state) =>
        {
            if (scope is IReadOnlyCollection<KeyValuePair<string, object?>> scopeItems)
            {
                foreach (var kvp in scopeItems)
                {
                    if (kvp.Key == "{OriginalFormat}")
                        continue;

                    var value = SensitiveDataRedactor.IsSensitiveKey(kvp.Key)
                        ? "[REDACTED]"
                        : kvp.Value?.ToString();

                    state.WriteString(kvp.Key, value ?? "null");
                }
            }
            else if (scope is not null)
            {
                state.WriteString("Scope", scope.ToString());
            }
        }, writer);
    }

    private static string GetLogLevelString(LogLevel logLevel) => logLevel switch
    {
        LogLevel.Trace => "Trace",
        LogLevel.Debug => "Debug",
        LogLevel.Information => "Information",
        LogLevel.Warning => "Warning",
        LogLevel.Error => "Error",
        LogLevel.Critical => "Critical",
        _ => "None"
    };

    public void Dispose()
    {
        _optionsReloadToken?.Dispose();
    }
}

/// <summary>
/// Options for the RedactedJsonConsoleFormatter.
/// </summary>
public class RedactedJsonConsoleFormatterOptions : ConsoleFormatterOptions
{
    /// <summary>
    /// Gets or sets whether to use UTC for timestamps. Default is true.
    /// </summary>
    public new bool UseUtcTimestamp { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to include scope information in log output. Default is true.
    /// </summary>
    public new bool IncludeScopes { get; set; } = true;
}
