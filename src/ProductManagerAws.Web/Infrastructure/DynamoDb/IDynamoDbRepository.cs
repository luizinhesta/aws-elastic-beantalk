namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// Generic repository interface for DynamoDB operations.
/// </summary>
/// <typeparam name="T">The entity type.</typeparam>
public interface IDynamoDbRepository<T> where T : class, new()
{
    Task<T?> GetByIdAsync(string partitionKey, string? sortKey = null);
    Task<IReadOnlyList<T>> QueryAsync(string partitionKey, string? sortKeyPrefix = null);
    Task<IReadOnlyList<T>> QueryByIndexAsync(string indexName, string partitionKey, string? sortKeyValue = null);
    Task<IReadOnlyList<T>> ScanAsync(Dictionary<string, string>? filterExpressions = null);
    Task PutAsync(T item);
    Task UpdateAsync(T item);
    Task DeleteAsync(string partitionKey, string? sortKey = null);
    Task<T?> GetByIndexAsync(string indexName, string partitionKey);
}
