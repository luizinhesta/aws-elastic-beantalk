using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Infrastructure.Configuration;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Implementation of IDashboardService that queries DynamoDB for dashboard indicators.
/// </summary>
public class DashboardService : IDashboardService
{
    private readonly IProductRepository _productRepository;
    private readonly IUserRepository _userRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ILogger<DashboardService> _logger;

    public DashboardService(
        IProductRepository productRepository,
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        ILogger<DashboardService> logger)
    {
        _productRepository = productRepository;
        _userRepository = userRepository;
        _auditLogRepository = auditLogRepository;
        _logger = logger;
    }

    public async Task<DashboardData> GetDashboardAsync(string userRole)
    {
        _logger.LogInformation("Calculating dashboard indicators for role {Role}", userRole);

        var products = await _productRepository.ScanAsync();
        var activeProducts = products.Where(p => !p.IsDeleted);

        var totalActive = activeProducts.Count(p => p.Status == "Active");
        var totalInactive = activeProducts.Count(p => p.Status == "Inactive");
        var outOfStock = activeProducts.Count(p => p.StockQuantity == 0 && p.Status == "Active");
        var lowStock = activeProducts.Count(p => p.StockQuantity > 0 && p.StockQuantity <= p.LowStockThreshold && p.Status == "Active");
        var totalCategories = activeProducts.Where(p => p.Status == "Active").Select(p => p.Category).Where(c => !string.IsNullOrEmpty(c)).Distinct().Count();

        int? totalUsers = null;
        IReadOnlyList<RecentChange>? recentChanges = null;
        IReadOnlyList<RecentProduct>? recentProducts = null;

        if (userRole == AppRoles.Admin)
        {
            var users = await _userRepository.ScanAsync();
            totalUsers = users.Count;

            // Recent products (last 5 created)
            recentProducts = products
                .Where(p => !p.IsDeleted)
                .OrderByDescending(p => p.CreatedAt)
                .Take(5)
                .Select(p => new RecentProduct(p.Name, p.CreatedAt))
                .ToList();

            // Recent audit entries (last 5)
            try
            {
                var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
                var auditLogs = await _auditLogRepository.GetByDateAsync(today);
                recentChanges = auditLogs
                    .OrderByDescending(a => a.CreatedAt)
                    .Take(5)
                    .Select(a => new RecentChange(
                        a.CreatedAt,
                        a.UserEmail ?? "Sistema",
                        $"{a.Action} - {a.EntityTypeEntityId}"))
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load recent audit logs for dashboard");
                recentChanges = new List<RecentChange>();
            }
        }

        return new DashboardData(
            TotalActiveProducts: totalActive,
            TotalInactiveProducts: totalInactive,
            TotalOutOfStockProducts: outOfStock,
            TotalLowStockProducts: lowStock,
            TotalCategories: totalCategories,
            TotalUsers: totalUsers,
            RecentChanges: recentChanges,
            RecentProducts: recentProducts
        );
    }
}
