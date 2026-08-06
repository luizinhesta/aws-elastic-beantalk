using System.Text.RegularExpressions;

namespace ProductManagerAws.Web.Infrastructure.Configuration;

/// <summary>
/// Redacts sensitive data from log messages to prevent passwords, hashes, tokens,
/// and cookies from appearing in log output (Requirement 16.3).
/// </summary>
public static partial class SensitiveDataRedactor
{
    public const string RedactedValue = "[REDACTED]";

    /// <summary>
    /// Keys that represent sensitive data and must never appear in logs.
    /// Normalized to lowercase without separators for matching.
    /// </summary>
    private static readonly string[] SensitiveKeyPatterns =
    [
        "password",
        "passwordhash",
        "passwd",
        "secret",
        "token",
        "accesstoken",
        "refreshtoken",
        "cookie",
        "setcookie",
        "authorization",
        "credential",
        "apikey"
    ];

    /// <summary>
    /// Regex to match key=value or key:value patterns with sensitive keys in log messages.
    /// Matches patterns like: Password=abc123, password: "secret", token=xyz
    /// </summary>
    [GeneratedRegex(
        @"(?i)(password[\w]*|passwd|secret|token|access[_-]?token|refresh[_-]?token|cookie|set[_-]?cookie|authorization|credential|api[_-]?key)\s*[=:]\s*""?([^""\s,;}\]]+)""?",
        RegexOptions.Compiled)]
    private static partial Regex SensitiveKeyValueRegex();

    /// <summary>
    /// Checks if a key name represents sensitive data that should be redacted.
    /// </summary>
    public static bool IsSensitiveKey(string? key)
    {
        if (string.IsNullOrEmpty(key))
            return false;

        var normalizedKey = key
            .Replace("-", "", StringComparison.Ordinal)
            .Replace("_", "", StringComparison.Ordinal)
            .ToLowerInvariant();

        return SensitiveKeyPatterns.Any(pattern => normalizedKey.Contains(pattern, StringComparison.Ordinal));
    }

    /// <summary>
    /// Redacts sensitive key-value patterns from a log message string.
    /// </summary>
    public static string RedactMessage(string? message)
    {
        if (string.IsNullOrEmpty(message))
            return message ?? string.Empty;

        return SensitiveKeyValueRegex().Replace(message, match =>
        {
            var key = match.Groups[1].Value;
            return $"{key}={RedactedValue}";
        });
    }
}
