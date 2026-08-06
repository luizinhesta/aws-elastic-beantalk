namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for calculating and providing dashboard indicators.
/// </summary>
public interface IDashboardService
{
    /// <summary>
    /// Gets dashboard data including product indicators and, for Admin users,
    /// additional information such as total users, recent changes, and recent products.
    /// </summary>
    /// <param name="userRole">The role of the authenticated user (Admin or Viewer).</param>
    /// <returns>Dashboard data with all calculated indicators.</returns>
    Task<DashboardData> GetDashboardAsync(string userRole);
}

/// <summary>
/// Represents dashboard indicators and optional admin-specific data.
/// </summary>
public record DashboardData(
    int TotalActiveProducts,
    int TotalInactiveProducts,
    int TotalOutOfStockProducts,
    int TotalLowStockProducts,
    int TotalCategories,
    int? TotalUsers,
    IReadOnlyList<RecentChange>? RecentChanges,
    IReadOnlyList<RecentProduct>? RecentProducts
);

/// <summary>
/// Represents a recent change/audit entry for the dashboard.
/// </summary>
public record RecentChange(
    string Date,
    string UserEmail,
    string Description
);

/// <summary>
/// Represents a recently created product for the dashboard.
/// </summary>
public record RecentProduct(
    string Name,
    string CreatedAt
);
