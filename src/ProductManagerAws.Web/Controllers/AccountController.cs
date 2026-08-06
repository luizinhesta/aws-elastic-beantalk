using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.ViewModels;
using IAuthenticationService = ProductManagerAws.Web.Services.IAuthenticationService;

namespace ProductManagerAws.Web.Controllers;

/// <summary>
/// Handles user authentication flows: login, logout, and mandatory password change.
/// </summary>
public class AccountController : Controller
{
    private readonly IAuthenticationService _authService;
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        IAuthenticationService authService,
        IUserRepository userRepository,
        IPasswordHasher<User> passwordHasher,
        ILogger<AccountController> logger)
    {
        _authService = authService;
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    /// <summary>
    /// GET /account/login — Displays the login form.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [Route("/account/login")]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    /// <summary>
    /// POST /account/login — Processes login credentials.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [Route("/account/login")]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _authService.AuthenticateAsync(model.Email, model.Password);

        if (!result.Success)
        {
            model.ErrorMessage = result.ErrorMessage ?? "Credenciais inválidas.";
            return View(model);
        }

        // Fetch user to get the Name for claims
        var user = await _userRepository.GetByIdAsync(result.UserId!);
        var userName = user?.Name ?? model.Email;

        // If user must change password, redirect to change password page
        if (result.MustChangePassword)
        {
            // Sign in with a temporary claim indicating password change is required
            await SignInUserAsync(result.UserId!, result.Role!, model.Email, userName, mustChangePassword: true);
            return RedirectToAction(nameof(ChangePassword));
        }

        // Sign in with full authentication
        await SignInUserAsync(result.UserId!, result.Role!, model.Email, userName, mustChangePassword: false);

        _logger.LogInformation("User {UserId} signed in successfully", result.UserId);

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Home");
    }

    /// <summary>
    /// POST /account/logout — Signs out the user and redirects to login.
    /// </summary>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [Route("/account/logout")]
    public async Task<IActionResult> Logout()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        if (!string.IsNullOrEmpty(userId))
        {
            await _authService.LogoutAsync(userId);
        }

        _logger.LogInformation("User {UserId} signed out", userId);

        return RedirectToAction(nameof(Login));
    }

    /// <summary>
    /// GET /account/change-password — Displays the change password form.
    /// Only accessible when user has MustChangePassword claim.
    /// </summary>
    [HttpGet]
    [Authorize]
    [Route("/account/change-password")]
    public IActionResult ChangePassword()
    {
        // Verify the user must change password
        var mustChange = User.FindFirstValue("MustChangePassword");
        if (!string.Equals(mustChange, "true", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "Home");
        }

        return View(new ChangePasswordViewModel());
    }

    /// <summary>
    /// POST /account/change-password — Processes password change.
    /// </summary>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [Route("/account/change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        // Verify the user must change password
        var mustChange = User.FindFirstValue("MustChangePassword");
        if (!string.Equals(mustChange, "true", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "Home");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return RedirectToAction(nameof(Login));
        }

        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        // Verify current password
        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, model.CurrentPassword);
        if (verificationResult == PasswordVerificationResult.Failed)
        {
            model.ErrorMessage = "A senha atual está incorreta.";
            return View(model);
        }

        // Update password
        user.PasswordHash = _passwordHasher.HashPassword(user, model.NewPassword);
        user.MustChangePassword = false;
        user.PasswordExpiresAt = null;
        user.UpdatedAt = DateTime.UtcNow.ToString("o");

        await _userRepository.PutAsync(user);

        _logger.LogInformation("User {UserId} changed password successfully", userId);

        // Re-sign in without MustChangePassword claim
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await SignInUserAsync(user.UserId, user.Role, user.Email, user.Name, mustChangePassword: false);

        return RedirectToAction("Index", "Home");
    }

    private async Task SignInUserAsync(string userId, string role, string email, string userName, bool mustChangePassword)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Role, role),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Name, userName)
        };

        if (mustChangePassword)
        {
            claims.Add(new Claim("MustChangePassword", "true"));
        }

        var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var authProperties = new AuthenticationProperties
        {
            IsPersistent = false,
            IssuedUtc = DateTimeOffset.UtcNow
        };

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(claimsIdentity),
            authProperties);
    }
}
