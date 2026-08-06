namespace ProductManagerAws.Web.Infrastructure.Configuration;

/// <summary>
/// Holds environment variable configuration values required for the application.
/// </summary>
public class EnvironmentConfig
{
    public string AwsRegion { get; init; } = string.Empty;
    public string DynamoDbUsersTable { get; init; } = string.Empty;
    public string DynamoDbProductsTable { get; init; } = string.Empty;
    public string DynamoDbStockTable { get; init; } = string.Empty;
    public string DynamoDbAuditTable { get; init; } = string.Empty;
    public string S3ProductsBucket { get; init; } = string.Empty;

    /// <summary>
    /// Required environment variable names for validation at startup.
    /// </summary>
    public static readonly string[] RequiredVariables =
    [
        "AWS_REGION",
        "DYNAMODB_USERS_TABLE",
        "DYNAMODB_PRODUCTS_TABLE",
        "DYNAMODB_STOCK_TABLE",
        "DYNAMODB_AUDIT_TABLE",
        "S3_PRODUCTS_BUCKET"
    ];

    /// <summary>
    /// Reads and validates all required environment variables.
    /// Throws InvalidOperationException with descriptive message if any are missing.
    /// </summary>
    public static EnvironmentConfig LoadAndValidate()
    {
        var missing = new List<string>();

        foreach (var variable in RequiredVariables)
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrWhiteSpace(value))
            {
                missing.Add(variable);
            }
        }

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"Required environment variables are missing or empty: {string.Join(", ", missing)}. " +
                "The application cannot start without these configurations.");
        }

        return new EnvironmentConfig
        {
            AwsRegion = Environment.GetEnvironmentVariable("AWS_REGION")!,
            DynamoDbUsersTable = Environment.GetEnvironmentVariable("DYNAMODB_USERS_TABLE")!,
            DynamoDbProductsTable = Environment.GetEnvironmentVariable("DYNAMODB_PRODUCTS_TABLE")!,
            DynamoDbStockTable = Environment.GetEnvironmentVariable("DYNAMODB_STOCK_TABLE")!,
            DynamoDbAuditTable = Environment.GetEnvironmentVariable("DYNAMODB_AUDIT_TABLE")!,
            S3ProductsBucket = Environment.GetEnvironmentVariable("S3_PRODUCTS_BUCKET")!
        };
    }
}
