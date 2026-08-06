using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Logging;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// DynamoDB repository for Product entities.
/// Table: {ambiente}-ProductManager-Products
/// PK: ProductId
/// GSIs: Sku-index, Name-index, Category-index
/// </summary>
public class ProductRepository : DynamoDbRepository<Product>, IProductRepository
{
    private readonly IAmazonDynamoDB _dynamoDbClient;
    private readonly string _tableName;
    private readonly ILogger<ProductRepository> _logger;

    public ProductRepository(IAmazonDynamoDB dynamoDb, EnvironmentConfig config, ILogger<ProductRepository> logger)
        : base(dynamoDb, config.DynamoDbProductsTable, logger)
    {
        _dynamoDbClient = dynamoDb;
        _tableName = config.DynamoDbProductsTable;
        _logger = logger;
    }

    protected override string PartitionKeyName => "ProductId";
    protected override string? SortKeyName => null;

    public async Task<Product?> GetBySkuAsync(string sku)
    {
        return await GetByIndexAsync("Sku-index", sku);
    }

    public async Task<IReadOnlyList<Product>> GetByCategoryAsync(string category)
    {
        return await QueryByIndexAsync("Category-index", category);
    }

    public async Task<IReadOnlyList<Product>> GetByNameAsync(string name)
    {
        return await QueryByIndexAsync("Name-index", name);
    }

    public override Dictionary<string, AttributeValue> Serialize(Product item)
    {
        var attributes = new Dictionary<string, AttributeValue>
        {
            ["ProductId"] = new AttributeValue { S = item.ProductId },
            ["Name"] = new AttributeValue { S = item.Name },
            ["Sku"] = new AttributeValue { S = item.Sku },
            ["Category"] = new AttributeValue { S = item.Category },
            ["Price"] = ToDecimalAttribute(item.Price),
            ["StockQuantity"] = ToNumberAttribute(item.StockQuantity),
            ["LowStockThreshold"] = ToNumberAttribute(item.LowStockThreshold),
            ["Status"] = new AttributeValue { S = item.Status },
            ["IsDeleted"] = ToBoolAttribute(item.IsDeleted),
            ["CreatedAt"] = new AttributeValue { S = item.CreatedAt },
            ["UpdatedAt"] = new AttributeValue { S = item.UpdatedAt }
        };

        if (item.Description != null)
        {
            attributes["Description"] = new AttributeValue { S = item.Description };
        }

        if (item.ImageUrl != null)
        {
            attributes["ImageUrl"] = new AttributeValue { S = item.ImageUrl };
        }

        return attributes;
    }

    public override Product Deserialize(Dictionary<string, AttributeValue> attributes)
    {
        return new Product
        {
            ProductId = GetString(attributes, "ProductId"),
            Name = GetString(attributes, "Name"),
            Sku = GetString(attributes, "Sku"),
            Category = GetString(attributes, "Category"),
            Description = GetNullableString(attributes, "Description"),
            Price = GetDecimal(attributes, "Price"),
            StockQuantity = GetInt(attributes, "StockQuantity"),
            LowStockThreshold = GetInt(attributes, "LowStockThreshold"),
            Status = GetString(attributes, "Status"),
            IsDeleted = GetBool(attributes, "IsDeleted"),
            ImageUrl = GetNullableString(attributes, "ImageUrl"),
            CreatedAt = GetString(attributes, "CreatedAt"),
            UpdatedAt = GetString(attributes, "UpdatedAt")
        };
    }

    /// <inheritdoc />
    public async Task<int?> UpdateStockAtomicAsync(string productId, int quantityDelta, bool isExit)
    {
        var updateExpression = "SET StockQuantity = StockQuantity + :delta, UpdatedAt = :updatedAt";
        var expressionAttributeValues = new Dictionary<string, AttributeValue>
        {
            [":delta"] = new AttributeValue { N = quantityDelta.ToString() },
            [":updatedAt"] = new AttributeValue { S = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") }
        };

        string? conditionExpression = null;
        if (isExit)
        {
            // Ensure stock won't go negative: current StockQuantity >= absolute value of delta
            var requiredStock = Math.Abs(quantityDelta);
            conditionExpression = "StockQuantity >= :requiredStock";
            expressionAttributeValues[":requiredStock"] = new AttributeValue { N = requiredStock.ToString() };
        }

        var request = new UpdateItemRequest
        {
            TableName = _tableName,
            Key = new Dictionary<string, AttributeValue>
            {
                ["ProductId"] = new AttributeValue { S = productId }
            },
            UpdateExpression = updateExpression,
            ExpressionAttributeValues = expressionAttributeValues,
            ConditionExpression = conditionExpression,
            ReturnValues = "ALL_OLD"
        };

        try
        {
            var response = await _dynamoDbClient.UpdateItemAsync(request);

            // Extract previous stock quantity from old attributes
            var previousStock = 0;
            if (response.Attributes.TryGetValue("StockQuantity", out var stockAttr) && stockAttr.N != null)
            {
                previousStock = int.Parse(stockAttr.N);
            }

            return previousStock;
        }
        catch (ConditionalCheckFailedException)
        {
            _logger.LogWarning(
                "Atomic stock update failed for product {ProductId}: insufficient stock for delta {Delta}.",
                productId, quantityDelta);
            return null;
        }
    }
}
