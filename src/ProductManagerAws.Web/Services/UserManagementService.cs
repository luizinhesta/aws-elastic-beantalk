using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Manages user lifecycle: creation, blocking, unblocking, password reset, role updates, and deletion.
/// Integrates with AuditService for recording all management operations.
/// </summary>
public class UserManagementService : IUserManagementService
{
    private readonly IUserRepository _userRepository;
    private readonly IAuditService _auditService;
    private readonly IAuthenticationService _authService;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ILogger<UserManagementService> _logger;

    private const int MinPasswordLength = 12;
    private const int PasswordExpirationHours = 24;

    public UserManagementService(
        IUserRepository userRepository,
        IAuditService auditService,
        IAuthenticationService authService,
        IPasswordHasher<User> passwordHasher,
        ILogger<UserManagementService> logger)
    {
        _userRepository = userRepository;
        _auditService = auditService;
        _authService = authService;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    public async Task<Result<User>> CreateUserAsync(CreateUserRequest request, string adminUserId)
    {
        // Validate Name
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length < 2 || request.Name.Length > 100)
            return Result<User>.Failure("O nome deve ter entre 2 e 100 caracteres.");

        // Validate Email format (simplified RFC 5322)
        var normalizedEmail = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!IsValidEmail(normalizedEmail))
            return Result<User>.Failure("O email informado não é válido.");

        // Validate Role
        if (request.Role != AppRoles.Admin && request.Role != AppRoles.Viewer)
            return Result<User>.Failure("O perfil deve ser Admin ou Viewer.");

        // Check for duplicate email
        var existingUser = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (existingUser != null)
            return Result<User>.Failure("O email informado já está cadastrado.");

        // Generate password if not provided
        var password = string.IsNullOrWhiteSpace(request.Password)
            ? GenerateTemporaryPassword()
            : request.Password;

        var now = DateTime.UtcNow.ToString("o");
        var user = new User
        {
            UserId = Guid.NewGuid().ToString(),
            Name = request.Name.Trim(),
            Email = request.Email!.Trim(),
            EmailNormalized = normalizedEmail,
            Role = request.Role,
            Status = "Active",
            FailedLoginAttempts = 0,
            MustChangePassword = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        user.PasswordHash = _passwordHasher.HashPassword(user, password);

        await _userRepository.PutAsync(user);

        // Record audit
        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "User",
            EntityId: user.UserId,
            Action: "Create",
            UserId: adminUserId,
            UserEmail: string.Empty,
            OldValues: null,
            NewValues: System.Text.Json.JsonSerializer.Serialize(new { user.Name, user.Email, user.Role, user.Status })));

        _logger.LogInformation("User created: UserId={UserId}, Email={Email}, Role={Role}, AdminId={AdminId}",
            user.UserId, user.Email, user.Role, adminUserId);

        return Result<User>.Success(user);
    }

    public async Task<Result> BlockUserAsync(string userId, string adminUserId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
            return Result.Failure("Usuário não encontrado.");

        if (user.Status == "Blocked")
            return Result.Failure("O usuário já está bloqueado.");

        var oldStatus = user.Status;
        user.Status = "Blocked";
        user.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _userRepository.UpdateAsync(user);

        // Invalidate sessions within 5 seconds
        await _authService.InvalidateUserSessionsAsync(userId);

        // Record audit
        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "User",
            EntityId: user.UserId,
            Action: "Block",
            UserId: adminUserId,
            UserEmail: string.Empty,
            OldValues: System.Text.Json.JsonSerializer.Serialize(new { Status = oldStatus }),
            NewValues: System.Text.Json.JsonSerializer.Serialize(new { Status = "Blocked" })));

        _logger.LogInformation("User blocked: UserId={UserId}, AdminId={AdminId}", userId, adminUserId);

        return Result.Success();
    }

    public async Task<Result> UnblockUserAsync(string userId, string adminUserId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
            return Result.Failure("Usuário não encontrado.");

        if (user.Status != "Blocked")
            return Result.Failure("O usuário não está bloqueado.");

        user.Status = "Active";
        user.FailedLoginAttempts = 0;
        user.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _userRepository.UpdateAsync(user);

        // Record audit
        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "User",
            EntityId: user.UserId,
            Action: "Unblock",
            UserId: adminUserId,
            UserEmail: string.Empty,
            OldValues: System.Text.Json.JsonSerializer.Serialize(new { Status = "Blocked" }),
            NewValues: System.Text.Json.JsonSerializer.Serialize(new { Status = "Active" })));

        _logger.LogInformation("User unblocked: UserId={UserId}, AdminId={AdminId}", userId, adminUserId);

        return Result.Success();
    }

    public async Task<Result<string>> ResetPasswordAsync(string userId, string adminUserId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
            return Result<string>.Failure("Usuário não encontrado.");

        var temporaryPassword = GenerateTemporaryPassword();
        user.PasswordHash = _passwordHasher.HashPassword(user, temporaryPassword);
        user.MustChangePassword = true;
        user.PasswordExpiresAt = DateTime.UtcNow.AddHours(PasswordExpirationHours).ToString("o");
        user.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _userRepository.UpdateAsync(user);

        // Record audit
        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "User",
            EntityId: user.UserId,
            Action: "ResetPassword",
            UserId: adminUserId,
            UserEmail: string.Empty,
            OldValues: null,
            NewValues: System.Text.Json.JsonSerializer.Serialize(new { MustChangePassword = true, PasswordExpiresAt = user.PasswordExpiresAt })));

        _logger.LogInformation("Password reset for user: UserId={UserId}, AdminId={AdminId}", userId, adminUserId);

        return Result<string>.Success(temporaryPassword);
    }

    public async Task<Result> UpdateRoleAsync(string userId, string newRole, string adminUserId)
    {
        if (newRole != AppRoles.Admin && newRole != AppRoles.Viewer)
            return Result.Failure("O perfil deve ser Admin ou Viewer.");

        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
            return Result.Failure("Usuário não encontrado.");

        if (user.Role == newRole)
            return Result.Failure($"O usuário já possui o perfil {newRole}.");

        // Prevent demotion of the last Admin
        if (user.Role == AppRoles.Admin && newRole == AppRoles.Viewer)
        {
            if (await IsLastAdminAsync())
                return Result.Failure("Não é possível rebaixar o último administrador do sistema.");
        }

        var oldRole = user.Role;
        user.Role = newRole;
        user.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _userRepository.UpdateAsync(user);

        // Record audit
        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "User",
            EntityId: user.UserId,
            Action: "UpdateRole",
            UserId: adminUserId,
            UserEmail: string.Empty,
            OldValues: System.Text.Json.JsonSerializer.Serialize(new { Role = oldRole }),
            NewValues: System.Text.Json.JsonSerializer.Serialize(new { Role = newRole })));

        _logger.LogInformation("User role updated: UserId={UserId}, OldRole={OldRole}, NewRole={NewRole}, AdminId={AdminId}",
            userId, oldRole, newRole, adminUserId);

        return Result.Success();
    }

    public async Task<Result> DeleteUserAsync(string userId, string adminUserId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null)
            return Result.Failure("Usuário não encontrado.");

        // Prevent deletion of the last Admin
        if (user.Role == AppRoles.Admin)
        {
            if (await IsLastAdminAsync())
                return Result.Failure("Não é possível remover o último administrador do sistema.");
        }

        // Prevent self-deletion
        if (userId == adminUserId)
            return Result.Failure("Não é possível remover o próprio usuário.");

        await _userRepository.DeleteAsync(userId);

        // Record audit
        await _auditService.RecordAsync(new AuditEntry(
            EntityType: "User",
            EntityId: user.UserId,
            Action: "Delete",
            UserId: adminUserId,
            UserEmail: string.Empty,
            OldValues: System.Text.Json.JsonSerializer.Serialize(new { user.Name, user.Email, user.Role, user.Status }),
            NewValues: null));

        _logger.LogInformation("User deleted: UserId={UserId}, AdminId={AdminId}", userId, adminUserId);

        return Result.Success();
    }

    public async Task<PagedResult<User>> ListUsersAsync(int page, int pageSize)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;

        var allUsers = await _userRepository.ScanAsync();

        var totalItems = allUsers.Count;
        var totalPages = (int)Math.Ceiling((double)totalItems / pageSize);

        var items = allUsers
            .OrderBy(u => u.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PagedResult<User>
        {
            Items = items,
            TotalItems = totalItems,
            CurrentPage = page,
            TotalPages = totalPages,
            PageSize = pageSize
        };
    }

    public async Task<User?> GetByIdAsync(string userId)
    {
        return await _userRepository.GetByIdAsync(userId);
    }

    #region Private Helpers

    private async Task<bool> IsLastAdminAsync()
    {
        var allUsers = await _userRepository.ScanAsync();
        var adminCount = allUsers.Count(u => u.Role == AppRoles.Admin && u.Status != "Deleted");
        return adminCount <= 1;
    }

    private static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var atIndex = email.IndexOf('@');
        if (atIndex <= 0 || atIndex == email.Length - 1)
            return false;

        var domain = email[(atIndex + 1)..];
        if (!domain.Contains('.'))
            return false;

        // No spaces allowed
        if (email.Contains(' '))
            return false;

        return true;
    }

    private static string GenerateTemporaryPassword()
    {
        const string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!@#$%&*";
        var password = new char[MinPasswordLength + 4]; // 16 chars for extra security
        using var rng = RandomNumberGenerator.Create();
        var bytes = new byte[password.Length];
        rng.GetBytes(bytes);

        for (int i = 0; i < password.Length; i++)
        {
            password[i] = chars[bytes[i] % chars.Length];
        }

        return new string(password);
    }

    #endregion
}
