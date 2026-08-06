using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Logging;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// DynamoDB repository for StockMovement entities.
/// Table: {ambiente}-ProductManager-StockMovements
/// PK: ProductId
/// SK: CreatedAt#MovementId
/// </summary>
public class StockMovementRepository : DynamoDbRepository<StockMovement>, IStockMovementRepository
{
    public StockMovementRepository(IAmazonDynamoDB dynamoDb, EnvironmentConfig config, ILogger<StockMovementRepository> logger)
        : base(dynamoDb, config.DynamoDbStockTable, logger)
    {
    }

    protected override string PartitionKeyName => "ProductId";
    protected override string? SortKeyName => "CreatedAtMovementId";

    public async Task<IReadOnlyList<StockMovement>> GetByProductIdAsync(string productId)
    {
        // Query returns items in ascending sort key order by default.
        // We reverse for descending chronological order.
        var items = await QueryAsync(productId);
        return items.Reverse().ToList().AsReadOnly();
    }

    public override Dictionary<string, AttributeValue> Serialize(StockMovement item)
    {
        var attributes = new Dictionary<string, AttributeValue>
        {
            ["ProductId"] = new AttributeValue { S = item.ProductId },
            ["CreatedAtMovementId"] = new AttributeValue { S = item.CreatedAtMovementId },
            ["MovementType"] = new AttributeValue { S = item.MovementType },
            ["Reason"] = new AttributeValue { S = item.Reason },
            ["Quantity"] = ToNumberAttribute(item.Quantity),
            ["PreviousQuantity"] = ToNumberAttribute(item.PreviousQuantity),
            ["NewQuantity"] = ToNumberAttribute(item.NewQuantity),
            ["UserId"] = new AttributeValue { S = item.UserId },
            ["CreatedAt"] = new AttributeValue { S = item.CreatedAt }
        };

        return attributes;
    }

    public override StockMovement Deserialize(Dictionary<string, AttributeValue> attributes)
    {
        return new StockMovement
        {
            ProductId = GetString(attributes, "ProductId"),
            CreatedAtMovementId = GetString(attributes, "CreatedAtMovementId"),
            MovementType = GetString(attributes, "MovementType"),
            Reason = GetString(attributes, "Reason"),
            Quantity = GetInt(attributes, "Quantity"),
            PreviousQuantity = GetInt(attributes, "PreviousQuantity"),
            NewQuantity = GetInt(attributes, "NewQuantity"),
            UserId = GetString(attributes, "UserId"),
            CreatedAt = GetString(attributes, "CreatedAt")
        };
    }
}
