using Microsoft.AspNetCore.Identity;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models.Entities;

namespace ProductManagerAws.Web.Infrastructure.Configuration;

/// <summary>
/// Hosted service that seeds the initial Admin user on application startup
/// when the Users table is empty.
/// </summary>
public class InitialAdminSeeder : IHostedService
{
    private readonly IUserRepository _userRepository;
    private readonly ILogger<InitialAdminSeeder> _logger;

    public InitialAdminSeeder(
        IUserRepository userRepository,
        ILogger<InitialAdminSeeder> logger)
    {
        _userRepository = userRepository;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("InitialAdminSeeder: Checking if initial admin user needs to be created");

        var existingUsers = await _userRepository.ScanAsync();

        if (existingUsers.Count > 0)
        {
            _logger.LogInformation(
                "InitialAdminSeeder: Users table already contains {Count} user(s). Skipping initial admin creation",
                existingUsers.Count);
            return;
        }

        _logger.LogInformation("InitialAdminSeeder: Users table is empty. Creating initial admin user");

        var adminName = Environment.GetEnvironmentVariable("INITIAL_ADMIN_NAME");
        var adminEmail = Environment.GetEnvironmentVariable("INITIAL_ADMIN_EMAIL");
        var adminPassword = Environment.GetEnvironmentVariable("INITIAL_ADMIN_PASSWORD");

        ValidateRequiredVariables(adminName, adminEmail, adminPassword);
        ValidateEmailFormat(adminEmail!);

        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        var passwordHasher = new PasswordHasher<User>();

        var adminUser = new User
        {
            UserId = Guid.NewGuid().ToString(),
            Name = adminName!,
            Email = adminEmail!,
            EmailNormalized = adminEmail!.Trim().ToLowerInvariant(),
            Role = "Admin",
            Status = "Active",
            MustChangePassword = true,
            FailedLoginAttempts = 0,
            CreatedAt = now,
            UpdatedAt = now
        };

        adminUser.PasswordHash = passwordHasher.HashPassword(adminUser, adminPassword!);

        await _userRepository.PutAsync(adminUser);

        _logger.LogInformation(
            "InitialAdminSeeder: Initial admin user created successfully with email {Email}",
            adminUser.EmailNormalized);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void ValidateRequiredVariables(string? name, string? email, string? password)
    {
        var missing = new List<string>();

        if (string.IsNullOrWhiteSpace(name))
            missing.Add("INITIAL_ADMIN_NAME");
        if (string.IsNullOrWhiteSpace(email))
            missing.Add("INITIAL_ADMIN_EMAIL");
        if (string.IsNullOrWhiteSpace(password))
            missing.Add("INITIAL_ADMIN_PASSWORD");

        if (missing.Count > 0)
        {
            var message = $"InitialAdminSeeder: Required environment variables are missing or empty: {string.Join(", ", missing)}. " +
                          "Cannot create initial admin user. The application will not start.";
            _logger.LogError(message);
            throw new InvalidOperationException(message);
        }
    }

    private void ValidateEmailFormat(string email)
    {
        // Simplified RFC 5322 validation:
        // - Must contain exactly one "@"
        // - Domain part (after @) must contain at least one "."
        // - No empty parts

        var atIndex = email.IndexOf('@');

        if (atIndex < 0)
        {
            LogAndThrowEmailError(email, "does not contain '@'");
            return;
        }

        // Check for exactly one "@"
        if (email.IndexOf('@', atIndex + 1) >= 0)
        {
            LogAndThrowEmailError(email, "contains more than one '@'");
            return;
        }

        var localPart = email[..atIndex];
        var domainPart = email[(atIndex + 1)..];

        // No empty local part
        if (string.IsNullOrWhiteSpace(localPart))
        {
            LogAndThrowEmailError(email, "has an empty local part (before '@')");
            return;
        }

        // No empty domain part
        if (string.IsNullOrWhiteSpace(domainPart))
        {
            LogAndThrowEmailError(email, "has an empty domain part (after '@')");
            return;
        }

        // Domain must contain at least one "."
        var dotIndex = domainPart.IndexOf('.');
        if (dotIndex < 0)
        {
            LogAndThrowEmailError(email, "domain does not contain a '.'");
            return;
        }

        // No empty parts around the dot in domain (e.g., "user@.com" or "user@domain.")
        var domainLabels = domainPart.Split('.');
        foreach (var label in domainLabels)
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                LogAndThrowEmailError(email, "domain contains empty label(s)");
                return;
            }
        }
    }

    private void LogAndThrowEmailError(string email, string reason)
    {
        var message = $"InitialAdminSeeder: INITIAL_ADMIN_EMAIL value '{email}' is not a valid email format ({reason}). " +
                      "The application will not start.";
        _logger.LogError(message);
        throw new InvalidOperationException(message);
    }
}
