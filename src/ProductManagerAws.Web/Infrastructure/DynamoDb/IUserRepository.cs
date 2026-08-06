using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.DynamoDb;

/// <summary>
/// Typed repository interface for User entity operations.
/// </summary>
public interface IUserRepository : IDynamoDbRepository<User>
{
    /// <summary>
    /// Gets a user by their normalized email using the EmailNormalized GSI.
    /// </summary>
    Task<User?> GetByEmailAsync(string email);
}
