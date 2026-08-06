using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for user authentication, lockout management,
/// and session invalidation.
/// </summary>
public interface IAuthenticationService
{
    /// <summary>
    /// Authenticates a user by email and password.
    /// Returns a generic error message for any failure scenario
    /// (user not found, wrong password, account locked).
    /// </summary>
    Task<AuthResult> AuthenticateAsync(string email, string password);

    /// <summary>
    /// Logs out the specified user. Placeholder for cookie-based logout.
    /// </summary>
    Task LogoutAsync(string userId);

    /// <summary>
    /// Checks whether the account associated with the given email is locked.
    /// </summary>
    Task<bool> IsAccountLockedAsync(string email);

    /// <summary>
    /// Unlocks a user account, resetting failed login attempts and setting status to Active.
    /// </summary>
    Task UnlockAccountAsync(string userId);

    /// <summary>
    /// Invalidates all active sessions for the specified user.
    /// Placeholder — will be enhanced with session tracking later.
    /// </summary>
    Task InvalidateUserSessionsAsync(string userId);
}
