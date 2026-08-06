using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Logging;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// DynamoDB repository for AuditLog entities.
/// Table: {ambiente}-ProductManager-AuditLogs
/// PK: EntityType#EntityId
/// SK: CreatedAt#AuditId
/// GSI: CreatedAt-index (PK: date partition, SK: CreatedAt)
/// </summary>
public class AuditLogRepository : DynamoDbRepository<AuditLog>, IAuditLogRepository
{
    public AuditLogRepository(IAmazonDynamoDB dynamoDb, EnvironmentConfig config, ILogger<AuditLogRepository> logger)
        : base(dynamoDb, config.DynamoDbAuditTable, logger)
    {
    }

    protected override string PartitionKeyName => "EntityTypeEntityId";
    protected override string? SortKeyName => "CreatedAtAuditId";

    public async Task<IReadOnlyList<AuditLog>> GetByEntityAsync(string entityType, string entityId)
    {
        var partitionKey = $"{entityType}#{entityId}";
        var items = await QueryAsync(partitionKey);
        // Return in descending order (most recent first)
        return items.Reverse().ToList().AsReadOnly();
    }

    public async Task<IReadOnlyList<AuditLog>> GetByDateAsync(string datePartition)
    {
        return await QueryByIndexAsync("CreatedAt-index", datePartition);
    }

    protected override string GetGsiPartitionKeyName(string indexName)
    {
        if (indexName == "CreatedAt-index")
            return "DatePartition";
        return base.GetGsiPartitionKeyName(indexName);
    }

    protected override string? GetGsiSortKeyName(string indexName)
    {
        if (indexName == "CreatedAt-index")
            return "CreatedAt";
        return base.GetGsiSortKeyName(indexName);
    }

    public override Dictionary<string, AttributeValue> Serialize(AuditLog item)
    {
        var attributes = new Dictionary<string, AttributeValue>
        {
            ["EntityTypeEntityId"] = new AttributeValue { S = item.EntityTypeEntityId },
            ["CreatedAtAuditId"] = new AttributeValue { S = item.CreatedAtAuditId },
            ["Action"] = new AttributeValue { S = item.Action },
            ["UserId"] = new AttributeValue { S = item.UserId },
            ["UserEmail"] = new AttributeValue { S = item.UserEmail },
            ["CreatedAt"] = new AttributeValue { S = item.CreatedAt }
        };

        // Add DatePartition for the GSI (derived from CreatedAt date portion)
        if (!string.IsNullOrEmpty(item.CreatedAt) && item.CreatedAt.Length >= 10)
        {
            attributes["DatePartition"] = new AttributeValue { S = item.CreatedAt[..10] };
        }

        if (item.OldValues != null)
        {
            attributes["OldValues"] = new AttributeValue { S = item.OldValues };
        }

        if (item.NewValues != null)
        {
            attributes["NewValues"] = new AttributeValue { S = item.NewValues };
        }

        return attributes;
    }

    public override AuditLog Deserialize(Dictionary<string, AttributeValue> attributes)
    {
        return new AuditLog
        {
            EntityTypeEntityId = GetString(attributes, "EntityTypeEntityId"),
            CreatedAtAuditId = GetString(attributes, "CreatedAtAuditId"),
            Action = GetString(attributes, "Action"),
            UserId = GetString(attributes, "UserId"),
            UserEmail = GetString(attributes, "UserEmail"),
            OldValues = GetNullableString(attributes, "OldValues"),
            NewValues = GetNullableString(attributes, "NewValues"),
            CreatedAt = GetString(attributes, "CreatedAt")
        };
    }
}
