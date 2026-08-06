using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Logging;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// DynamoDB repository for User entities.
/// Table: {ambiente}-ProductManager-Users
/// PK: UserId
/// GSI: EmailNormalized-index (PK: EmailNormalized)
/// </summary>
public class UserRepository : DynamoDbRepository<User>, IUserRepository
{
    public UserRepository(IAmazonDynamoDB dynamoDb, EnvironmentConfig config, ILogger<UserRepository> logger)
        : base(dynamoDb, config.DynamoDbUsersTable, logger)
    {
    }

    protected override string PartitionKeyName => "UserId";
    protected override string? SortKeyName => null;

    public async Task<User?> GetByEmailAsync(string email)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return await GetByIndexAsync("EmailNormalized-index", normalizedEmail);
    }

    public override Dictionary<string, AttributeValue> Serialize(User item)
    {
        var attributes = new Dictionary<string, AttributeValue>
        {
            ["UserId"] = new AttributeValue { S = item.UserId },
            ["Name"] = new AttributeValue { S = item.Name },
            ["Email"] = new AttributeValue { S = item.Email },
            ["EmailNormalized"] = new AttributeValue { S = item.EmailNormalized },
            ["PasswordHash"] = new AttributeValue { S = item.PasswordHash },
            ["Role"] = new AttributeValue { S = item.Role },
            ["Status"] = new AttributeValue { S = item.Status },
            ["FailedLoginAttempts"] = ToNumberAttribute(item.FailedLoginAttempts),
            ["MustChangePassword"] = ToBoolAttribute(item.MustChangePassword),
            ["CreatedAt"] = new AttributeValue { S = item.CreatedAt },
            ["UpdatedAt"] = new AttributeValue { S = item.UpdatedAt }
        };

        if (item.PasswordExpiresAt != null)
        {
            attributes["PasswordExpiresAt"] = new AttributeValue { S = item.PasswordExpiresAt };
        }

        return attributes;
    }

    public override User Deserialize(Dictionary<string, AttributeValue> attributes)
    {
        return new User
        {
            UserId = GetString(attributes, "UserId"),
            Name = GetString(attributes, "Name"),
            Email = GetString(attributes, "Email"),
            EmailNormalized = GetString(attributes, "EmailNormalized"),
            PasswordHash = GetString(attributes, "PasswordHash"),
            Role = GetString(attributes, "Role"),
            Status = GetString(attributes, "Status"),
            FailedLoginAttempts = GetInt(attributes, "FailedLoginAttempts"),
            MustChangePassword = GetBool(attributes, "MustChangePassword"),
            PasswordExpiresAt = GetNullableString(attributes, "PasswordExpiresAt"),
            CreatedAt = GetString(attributes, "CreatedAt"),
            UpdatedAt = GetString(attributes, "UpdatedAt")
        };
    }
}
