using ProductManagerAws.Web.Models;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for user CRUD, blocking/unblocking, password reset, and role management.
/// All operations are audited and restricted to Admin users.
/// </summary>
public interface IUserManagementService
{
    /// <summary>
    /// Creates a new user with normalized email validation and duplicate check.
    /// </summary>
    Task<Result<User>> CreateUserAsync(CreateUserRequest request, string adminUserId);

    /// <summary>
    /// Blocks a user, changing status to Blocked and invalidating active sessions.
    /// </summary>
    Task<Result> BlockUserAsync(string userId, string adminUserId);

    /// <summary>
    /// Unblocks a user, changing status back to Active.
    /// </summary>
    Task<Result> UnblockUserAsync(string userId, string adminUserId);

    /// <summary>
    /// Resets user password to a temporary one (min 12 chars) with 24h expiration.
    /// Sets MustChangePassword to true.
    /// </summary>
    Task<Result<string>> ResetPasswordAsync(string userId, string adminUserId);

    /// <summary>
    /// Updates user role. Prevents demotion of the last Admin.
    /// </summary>
    Task<Result> UpdateRoleAsync(string userId, string newRole, string adminUserId);

    /// <summary>
    /// Deletes a user. Prevents deletion of the last Admin.
    /// </summary>
    Task<Result> DeleteUserAsync(string userId, string adminUserId);

    /// <summary>
    /// Lists users with pagination.
    /// </summary>
    Task<PagedResult<User>> ListUsersAsync(int page, int pageSize);

    /// <summary>
    /// Gets a user by ID.
    /// </summary>
    Task<User?> GetByIdAsync(string userId);
}
