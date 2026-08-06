using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.Configuration;

namespace ProductManagerAws.Web.ApiControllers;

/// <summary>
/// Health check endpoints for ALB and monitoring tools.
/// GET /health — fast liveness check (no external calls).
/// GET /health/ready — readiness check verifying DynamoDB, S3, and configuration.
/// </summary>
[Route("health")]
[ApiController]
[AllowAnonymous]
public class HealthController : ControllerBase
{
    private readonly IAmazonDynamoDB _dynamoDb;
    private readonly IAmazonS3 _s3;
    private readonly EnvironmentConfig _config;
    private readonly ILogger<HealthController> _logger;

    private static readonly TimeSpan ComponentTimeout = TimeSpan.FromSeconds(5);

    public HealthController(
        IAmazonDynamoDB dynamoDb,
        IAmazonS3 s3,
        EnvironmentConfig config,
        ILogger<HealthController> logger)
    {
        _dynamoDb = dynamoDb;
        _s3 = s3;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Liveness check. Returns 200 with application identity. No external calls.
    /// Should respond in less than 100ms.
    /// </summary>
    [HttpGet]
    public IActionResult GetHealth()
    {
        return Ok(new
        {
            status = "healthy",
            application = "Product Manager AWS"
        });
    }

    /// <summary>
    /// Readiness check. Verifies DynamoDB connectivity, S3 access, and required configurations.
    /// Returns 200 if all components are healthy, 503 if any component is unhealthy.
    /// Each component check has a 5-second timeout.
    /// </summary>
    [HttpGet("ready")]
    public async Task<IActionResult> GetReadiness()
    {
        var checks = new List<ComponentCheck>();

        // Run checks concurrently
        var dynamoDbTask = CheckDynamoDbAsync();
        var s3Task = CheckS3Async();
        var configCheck = CheckConfiguration();

        checks.Add(configCheck);

        try
        {
            await Task.WhenAll(dynamoDbTask, s3Task);
        }
        catch
        {
            // Individual exceptions are handled within each check method
        }

        checks.Add(dynamoDbTask.Result);
        checks.Add(s3Task.Result);

        var allHealthy = checks.All(c => c.Status == "healthy");
        var response = new
        {
            status = allHealthy ? "healthy" : "unhealthy",
            checks = checks.Select(c => new { component = c.Component, status = c.Status })
        };

        if (allHealthy)
        {
            return Ok(response);
        }

        return StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }

    private async Task<ComponentCheck> CheckDynamoDbAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(ComponentTimeout);
            await _dynamoDb.ListTablesAsync(new ListTablesRequest { Limit = 1 }, cts.Token);
            return new ComponentCheck("dynamodb", "healthy");
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("DynamoDB health check timed out after {Timeout}s", ComponentTimeout.TotalSeconds);
            return new ComponentCheck("dynamodb", "unhealthy");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "DynamoDB health check failed");
            return new ComponentCheck("dynamodb", "unhealthy");
        }
    }

    private async Task<ComponentCheck> CheckS3Async()
    {
        try
        {
            using var cts = new CancellationTokenSource(ComponentTimeout);
            await _s3.GetBucketLocationAsync(
                new GetBucketLocationRequest { BucketName = _config.S3ProductsBucket },
                cts.Token);
            return new ComponentCheck("s3", "healthy");
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("S3 health check timed out after {Timeout}s", ComponentTimeout.TotalSeconds);
            return new ComponentCheck("s3", "unhealthy");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "S3 health check failed");
            return new ComponentCheck("s3", "unhealthy");
        }
    }

    private ComponentCheck CheckConfiguration()
    {
        // Verify all required configuration values are present
        var requiredValues = new Dictionary<string, string>
        {
            ["AWS_REGION"] = _config.AwsRegion,
            ["DYNAMODB_USERS_TABLE"] = _config.DynamoDbUsersTable,
            ["DYNAMODB_PRODUCTS_TABLE"] = _config.DynamoDbProductsTable,
            ["DYNAMODB_STOCK_TABLE"] = _config.DynamoDbStockTable,
            ["DYNAMODB_AUDIT_TABLE"] = _config.DynamoDbAuditTable,
            ["S3_PRODUCTS_BUCKET"] = _config.S3ProductsBucket
        };

        foreach (var kvp in requiredValues)
        {
            if (string.IsNullOrWhiteSpace(kvp.Value))
            {
                _logger.LogWarning("Configuration health check failed: {Variable} is missing or empty", kvp.Key);
                return new ComponentCheck("configuration", "unhealthy");
            }
        }

        return new ComponentCheck("configuration", "healthy");
    }

    private record ComponentCheck(string Component, string Status);
}
