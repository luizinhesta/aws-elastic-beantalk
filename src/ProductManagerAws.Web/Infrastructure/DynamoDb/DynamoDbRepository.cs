using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Logging;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// Generic DynamoDB repository implementing CRUD operations with serialization,
/// deserialization, and retry policy with exponential backoff.
/// </summary>
/// <typeparam name="T">The entity type.</typeparam>
public abstract class DynamoDbRepository<T> : IDynamoDbRepository<T> where T : class, new()
{
    private readonly IAmazonDynamoDB _dynamoDb;
    private readonly ILogger _logger;
    private readonly string _tableName;

    private const int MaxRetries = 3;
    private const int BaseDelayMs = 100;

    /// <summary>
    /// Transient DynamoDB error codes that warrant a retry.
    /// </summary>
    private static readonly HashSet<string> TransientErrorCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "ProvisionedThroughputExceededException",
        "InternalServerError",
        "ServiceUnavailable",
        "ThrottlingException",
        "RequestLimitExceeded"
    };

    protected DynamoDbRepository(IAmazonDynamoDB dynamoDb, string tableName, ILogger logger)
    {
        _dynamoDb = dynamoDb ?? throw new ArgumentNullException(nameof(dynamoDb));
        _tableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Gets the partition key attribute name for the table.
    /// </summary>
    protected abstract string PartitionKeyName { get; }

    /// <summary>
    /// Gets the sort key attribute name for the table, or null if the table has no sort key.
    /// </summary>
    protected abstract string? SortKeyName { get; }

    /// <summary>
    /// Serializes an entity to a DynamoDB attribute dictionary.
    /// </summary>
    public abstract Dictionary<string, AttributeValue> Serialize(T item);

    /// <summary>
    /// Deserializes a DynamoDB attribute dictionary to an entity.
    /// </summary>
    public abstract T Deserialize(Dictionary<string, AttributeValue> attributes);

    public async Task<T?> GetByIdAsync(string partitionKey, string? sortKey = null)
    {
        var key = new Dictionary<string, AttributeValue>
        {
            [PartitionKeyName] = new AttributeValue { S = partitionKey }
        };

        if (sortKey != null && SortKeyName != null)
        {
            key[SortKeyName] = new AttributeValue { S = sortKey };
        }

        var request = new GetItemRequest
        {
            TableName = _tableName,
            Key = key
        };

        var response = await ExecuteWithRetryAsync(() => _dynamoDb.GetItemAsync(request));

        if (response.Item == null || response.Item.Count == 0)
            return null;

        return Deserialize(response.Item);
    }

    public async Task<IReadOnlyList<T>> QueryAsync(string partitionKey, string? sortKeyPrefix = null)
    {
        var expressionValues = new Dictionary<string, AttributeValue>
        {
            [":pk"] = new AttributeValue { S = partitionKey }
        };

        var keyCondition = $"{PartitionKeyName} = :pk";

        if (sortKeyPrefix != null && SortKeyName != null)
        {
            keyCondition += $" AND begins_with({SortKeyName}, :sk)";
            expressionValues[":sk"] = new AttributeValue { S = sortKeyPrefix };
        }

        var request = new QueryRequest
        {
            TableName = _tableName,
            KeyConditionExpression = keyCondition,
            ExpressionAttributeValues = expressionValues
        };

        var response = await ExecuteWithRetryAsync(() => _dynamoDb.QueryAsync(request));

        return response.Items.Select(Deserialize).ToList().AsReadOnly();
    }

    public async Task<IReadOnlyList<T>> QueryByIndexAsync(string indexName, string partitionKey, string? sortKeyValue = null)
    {
        var expressionValues = new Dictionary<string, AttributeValue>
        {
            [":pk"] = new AttributeValue { S = partitionKey }
        };

        // Determine the partition key attribute name for the GSI from the index name
        var gsiPartitionKeyName = GetGsiPartitionKeyName(indexName);
        var keyCondition = $"{gsiPartitionKeyName} = :pk";

        if (sortKeyValue != null)
        {
            var gsiSortKeyName = GetGsiSortKeyName(indexName);
            if (gsiSortKeyName != null)
            {
                keyCondition += $" AND {gsiSortKeyName} = :sk";
                expressionValues[":sk"] = new AttributeValue { S = sortKeyValue };
            }
        }

        var request = new QueryRequest
        {
            TableName = _tableName,
            IndexName = indexName,
            KeyConditionExpression = keyCondition,
            ExpressionAttributeValues = expressionValues
        };

        var response = await ExecuteWithRetryAsync(() => _dynamoDb.QueryAsync(request));

        return response.Items.Select(Deserialize).ToList().AsReadOnly();
    }

    public async Task<IReadOnlyList<T>> ScanAsync(Dictionary<string, string>? filterExpressions = null)
    {
        var request = new ScanRequest
        {
            TableName = _tableName
        };

        if (filterExpressions != null && filterExpressions.Count > 0)
        {
            var filterParts = new List<string>();
            var expressionValues = new Dictionary<string, AttributeValue>();

            int i = 0;
            foreach (var (key, value) in filterExpressions)
            {
                var placeholder = $":val{i}";
                filterParts.Add($"{key} = {placeholder}");
                expressionValues[placeholder] = new AttributeValue { S = value };
                i++;
            }

            request.FilterExpression = string.Join(" AND ", filterParts);
            request.ExpressionAttributeValues = expressionValues;
        }

        var allItems = new List<T>();
        ScanResponse response;

        do
        {
            response = await ExecuteWithRetryAsync(() => _dynamoDb.ScanAsync(request));
            allItems.AddRange(response.Items.Select(Deserialize));
            request.ExclusiveStartKey = response.LastEvaluatedKey;
        } while (response.LastEvaluatedKey != null && response.LastEvaluatedKey.Count > 0);

        return allItems.AsReadOnly();
    }

    public async Task PutAsync(T item)
    {
        var attributes = Serialize(item);

        var request = new PutItemRequest
        {
            TableName = _tableName,
            Item = attributes
        };

        await ExecuteWithRetryAsync(() => _dynamoDb.PutItemAsync(request));
    }

    public async Task UpdateAsync(T item)
    {
        // For simplicity and atomicity, use PutItem which replaces the entire item
        await PutAsync(item);
    }

    public async Task DeleteAsync(string partitionKey, string? sortKey = null)
    {
        var key = new Dictionary<string, AttributeValue>
        {
            [PartitionKeyName] = new AttributeValue { S = partitionKey }
        };

        if (sortKey != null && SortKeyName != null)
        {
            key[SortKeyName] = new AttributeValue { S = sortKey };
        }

        var request = new DeleteItemRequest
        {
            TableName = _tableName,
            Key = key
        };

        await ExecuteWithRetryAsync(() => _dynamoDb.DeleteItemAsync(request));
    }

    public async Task<T?> GetByIndexAsync(string indexName, string partitionKey)
    {
        var results = await QueryByIndexAsync(indexName, partitionKey);
        return results.FirstOrDefault();
    }

    /// <summary>
    /// Gets the GSI partition key attribute name. Override in typed repositories if needed.
    /// Default implementation derives it from the index name (e.g., "EmailNormalized-index" → "EmailNormalized").
    /// </summary>
    protected virtual string GetGsiPartitionKeyName(string indexName)
    {
        // Convention: index name is "{AttributeName}-index"
        var suffix = "-index";
        if (indexName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return indexName[..^suffix.Length];
        }
        return indexName;
    }

    /// <summary>
    /// Gets the GSI sort key attribute name. Override in typed repositories if needed.
    /// Returns null by default (no sort key on GSI).
    /// </summary>
    protected virtual string? GetGsiSortKeyName(string indexName)
    {
        return null;
    }

    /// <summary>
    /// Executes a DynamoDB operation with exponential backoff retry policy.
    /// Retries up to 3 times for transient errors.
    /// </summary>
    private async Task<TResult> ExecuteWithRetryAsync<TResult>(Func<Task<TResult>> operation)
    {
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (AmazonDynamoDBException ex) when (IsTransientError(ex) && attempt < MaxRetries - 1)
            {
                var delay = BaseDelayMs * (int)Math.Pow(2, attempt);
                _logger.LogWarning(
                    ex,
                    "Transient DynamoDB error on attempt {Attempt}/{MaxRetries} for table {TableName}. Retrying in {Delay}ms.",
                    attempt + 1, MaxRetries, _tableName, delay);
                await Task.Delay(delay);
            }
        }

        // This line should never be reached due to the exception being thrown on the last attempt,
        // but satisfies the compiler
        throw new InvalidOperationException("Retry loop exited unexpectedly.");
    }

    /// <summary>
    /// Executes a DynamoDB operation with exponential backoff retry policy (void return).
    /// </summary>
    protected async Task ExecuteWithRetryAsync(Func<Task> operation)
    {
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                await operation();
                return;
            }
            catch (AmazonDynamoDBException ex) when (IsTransientError(ex) && attempt < MaxRetries - 1)
            {
                var delay = BaseDelayMs * (int)Math.Pow(2, attempt);
                _logger.LogWarning(
                    ex,
                    "Transient DynamoDB error on attempt {Attempt}/{MaxRetries} for table {TableName}. Retrying in {Delay}ms.",
                    attempt + 1, MaxRetries, _tableName, delay);
                await Task.Delay(delay);
            }
        }
    }

    private static bool IsTransientError(AmazonDynamoDBException ex)
    {
        return TransientErrorCodes.Contains(ex.ErrorCode);
    }

    #region Serialization Helpers

    /// <summary>
    /// Converts a string value to an AttributeValue. Returns null for empty/null strings.
    /// </summary>
    protected static AttributeValue? ToStringAttribute(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return null;
        return new AttributeValue { S = value };
    }

    /// <summary>
    /// Converts a numeric value to an AttributeValue.
    /// </summary>
    protected static AttributeValue ToNumberAttribute(int value)
    {
        return new AttributeValue { N = value.ToString() };
    }

    /// <summary>
    /// Converts a decimal value to an AttributeValue.
    /// </summary>
    protected static AttributeValue ToDecimalAttribute(decimal value)
    {
        return new AttributeValue { N = value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
    }

    /// <summary>
    /// Converts a boolean value to an AttributeValue.
    /// </summary>
    protected static AttributeValue ToBoolAttribute(bool value)
    {
        return new AttributeValue { BOOL = value };
    }

    /// <summary>
    /// Reads a string from an attribute dictionary. Returns empty string if not found.
    /// </summary>
    protected static string GetString(Dictionary<string, AttributeValue> attributes, string key)
    {
        if (attributes.TryGetValue(key, out var attr) && attr.S != null)
            return attr.S;
        return string.Empty;
    }

    /// <summary>
    /// Reads a nullable string from an attribute dictionary. Returns null if not found.
    /// </summary>
    protected static string? GetNullableString(Dictionary<string, AttributeValue> attributes, string key)
    {
        if (attributes.TryGetValue(key, out var attr) && attr.S != null)
            return attr.S;
        return null;
    }

    /// <summary>
    /// Reads an integer from an attribute dictionary. Returns 0 if not found.
    /// </summary>
    protected static int GetInt(Dictionary<string, AttributeValue> attributes, string key)
    {
        if (attributes.TryGetValue(key, out var attr) && attr.N != null)
            return int.Parse(attr.N);
        return 0;
    }

    /// <summary>
    /// Reads a decimal from an attribute dictionary. Returns 0 if not found.
    /// </summary>
    protected static decimal GetDecimal(Dictionary<string, AttributeValue> attributes, string key)
    {
        if (attributes.TryGetValue(key, out var attr) && attr.N != null)
            return decimal.Parse(attr.N, System.Globalization.CultureInfo.InvariantCulture);
        return 0m;
    }

    /// <summary>
    /// Reads a boolean from an attribute dictionary. Returns false if not found.
    /// </summary>
    protected static bool GetBool(Dictionary<string, AttributeValue> attributes, string key)
    {
        if (attributes.TryGetValue(key, out var attr))
            return attr.BOOL;
        return false;
    }

    #endregion
}
