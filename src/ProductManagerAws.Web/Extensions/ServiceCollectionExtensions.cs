using Microsoft.AspNetCore.Identity;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Services;

namespace ProductManagerAws.Web.Extensions;

/// <summary>
/// Extension methods for registering application services in the DI container.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers DynamoDB repositories in the DI container.
    /// </summary>
    public static IServiceCollection AddDynamoDbRepositories(this IServiceCollection services)
    {
        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<IProductRepository, ProductRepository>();
        services.AddSingleton<IStockMovementRepository, StockMovementRepository>();
        services.AddSingleton<IAuditLogRepository, AuditLogRepository>();

        return services;
    }

    /// <summary>
    /// Registers application-layer services in the DI container.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<IAuthenticationService, AuthenticationService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<IImageService, ImageService>();
        services.AddScoped<IStockMovementService, StockMovementService>();
        services.AddScoped<IUserManagementService, UserManagementService>();
        services.AddScoped<IDashboardService, DashboardService>();

        return services;
    }
}
