namespace ProductManagerAws.Web.Infrastructure.Configuration;

/// <summary>
/// Contains authorization policy names and role constants used throughout the application.
/// These constants ensure consistency when applying authorization attributes to controllers and actions.
/// </summary>
public static class AuthorizationPolicies
{
    /// <summary>
    /// Policy requiring Admin role. Use for operations that modify data:
    /// CRUD operations, user management, audit viewing.
    /// </summary>
    public const string AdminOnly = "AdminOnly";

    /// <summary>
    /// Policy requiring either Admin or Viewer role. Use for read-only operations:
    /// dashboard, product listing, product details.
    /// </summary>
    public const string AdminOrViewer = "AdminOrViewer";
}

/// <summary>
/// Contains role name constants matching the roles stored in DynamoDB.
/// </summary>
public static class AppRoles
{
    /// <summary>
    /// Administrator role with full system access.
    /// </summary>
    public const string Admin = "Admin";

    /// <summary>
    /// Viewer role with read-only access to dashboard, product listing and details.
    /// </summary>
    public const string Viewer = "Viewer";
}
