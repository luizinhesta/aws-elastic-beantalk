using Microsoft.AspNetCore.Identity;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Implements authentication logic including password verification,
/// failed attempt tracking with account lockout after 5 consecutive failures,
/// and uniform generic error messages for all failure scenarios.
/// </summary>
public class AuthenticationService : IAuthenticationService
{
    private const int MaxFailedAttempts = 5;
    private const string GenericErrorMessage = "Invalid email or password.";
    private const string ActiveStatus = "Active";
    private const string BlockedStatus = "Blocked";

    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ILogger<AuthenticationService> _logger;

    public AuthenticationService(
        IUserRepository userRepository,
        IPasswordHasher<User> passwordHasher,
        ILogger<AuthenticationService> logger)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<AuthResult> AuthenticateAsync(string email, string password)
    {
        // Look up user by normalized email
        var user = await _userRepository.GetByEmailAsync(email);

        // User not found — return generic failure
        if (user is null)
        {
            _logger.LogWarning("Authentication failed for email (user not found)");
            return Failure();
        }

        // Account is blocked — return same generic failure
        if (string.Equals(user.Status, BlockedStatus, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Authentication failed for user {UserId} (account blocked)", user.UserId);
            return Failure();
        }

        // Verify password using ASP.NET Core PasswordHasher
        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);

        if (verificationResult == PasswordVerificationResult.Failed)
        {
            // Increment failed attempts
            user.FailedLoginAttempts++;

            // Lock account if threshold reached
            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.Status = BlockedStatus;
                _logger.LogWarning(
                    "Account locked for user {UserId} after {Attempts} consecutive failed attempts",
                    user.UserId,
                    user.FailedLoginAttempts);
            }

            user.UpdatedAt = DateTime.UtcNow.ToString("o");
            await _userRepository.PutAsync(user);

            _logger.LogWarning("Authentication failed for user {UserId} (invalid password)", user.UserId);
            return Failure();
        }

        // Password correct — reset failed attempts
        user.FailedLoginAttempts = 0;
        user.UpdatedAt = DateTime.UtcNow.ToString("o");
        await _userRepository.PutAsync(user);

        _logger.LogInformation("User {UserId} authenticated successfully", user.UserId);

        return new AuthResult(
            Success: true,
            UserId: user.UserId,
            Role: user.Role,
            ErrorMessage: null,
            MustChangePassword: user.MustChangePassword);
    }

    /// <inheritdoc />
    public Task LogoutAsync(string userId)
    {
        // Placeholder — actual sign-out happens in cookie middleware.
        _logger.LogInformation("User {UserId} logged out", userId);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<bool> IsAccountLockedAsync(string email)
    {
        var user = await _userRepository.GetByEmailAsync(email);

        if (user is null)
        {
            return false;
        }

        return string.Equals(user.Status, BlockedStatus, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public async Task UnlockAccountAsync(string userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);

        if (user is null)
        {
            _logger.LogWarning("Attempt to unlock non-existent user {UserId}", userId);
            return;
        }

        user.Status = ActiveStatus;
        user.FailedLoginAttempts = 0;
        user.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _userRepository.PutAsync(user);

        _logger.LogInformation("Account unlocked for user {UserId}", userId);
    }

    /// <inheritdoc />
    public Task InvalidateUserSessionsAsync(string userId)
    {
        // Placeholder — will be enhanced later with session tracking.
        _logger.LogInformation("Sessions invalidated for user {UserId}", userId);
        return Task.CompletedTask;
    }

    private static AuthResult Failure() =>
        new(Success: false, UserId: null, Role: null, ErrorMessage: GenericErrorMessage, MustChangePassword: false);
}
