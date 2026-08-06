using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Requests;
using ProductManagerAws.Web.Models.ViewModels;
using ProductManagerAws.Web.Services;

namespace ProductManagerAws.Web.Controllers;

/// <summary>
/// MVC controller for user management operations. Restricted to Admin only.
/// Provides CRUD, block/unblock, password reset, and role management.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class UsersController : Controller
{
    private readonly IUserManagementService _userManagementService;
    private readonly ILogger<UsersController> _logger;

    private const int PageSize = 20;

    public UsersController(
        IUserManagementService userManagementService,
        ILogger<UsersController> logger)
    {
        _userManagementService = userManagementService;
        _logger = logger;
    }

    /// <summary>
    /// GET /Users — Lists all users with pagination.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1)
    {
        if (page < 1) page = 1;

        var users = await _userManagementService.ListUsersAsync(page, PageSize);

        var viewModel = new UserIndexViewModel
        {
            Users = users,
            CurrentPage = page
        };

        return View(viewModel);
    }

    /// <summary>
    /// GET /Users/Details/{id} — Shows user details.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Details(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return RedirectToAction(nameof(Index));

        var user = await _userManagementService.GetByIdAsync(id);
        if (user == null)
        {
            TempData["ErrorMessage"] = "Usuário não encontrado.";
            return RedirectToAction(nameof(Index));
        }

        var viewModel = new UserDetailsViewModel
        {
            UserId = user.UserId,
            Name = user.Name,
            Email = user.Email,
            Role = user.Role,
            Status = user.Status,
            MustChangePassword = user.MustChangePassword,
            PasswordExpiresAt = user.PasswordExpiresAt,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.UpdatedAt
        };

        return View(viewModel);
    }

    /// <summary>
    /// GET /Users/Create — Shows the user creation form.
    /// </summary>
    [HttpGet]
    public IActionResult Create()
    {
        return View(new UserCreateViewModel());
    }

    /// <summary>
    /// POST /Users/Create — Creates a new user.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserCreateViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var adminUserId = GetUserId();
        var request = new CreateUserRequest(
            Name: model.Name,
            Email: model.Email,
            Role: model.Role,
            Password: model.Password);

        var result = await _userManagementService.CreateUserAsync(request, adminUserId);

        if (!result.IsSuccess)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage!);
            return View(model);
        }

        TempData["SuccessMessage"] = "Usuário criado com sucesso.";
        return RedirectToAction(nameof(Details), new { id = result.Value!.UserId });
    }

    /// <summary>
    /// POST /Users/Block/{id} — Blocks a user (destructive action with confirmation).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Block(string id)
    {
        var adminUserId = GetUserId();
        var result = await _userManagementService.BlockUserAsync(id, adminUserId);

        if (!result.IsSuccess)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = "Usuário bloqueado com sucesso.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// POST /Users/Unblock/{id} — Unblocks a user.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unblock(string id)
    {
        var adminUserId = GetUserId();
        var result = await _userManagementService.UnblockUserAsync(id, adminUserId);

        if (!result.IsSuccess)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = "Usuário desbloqueado com sucesso.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// POST /Users/ResetPassword/{id} — Resets user password (destructive action with confirmation).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string id)
    {
        var adminUserId = GetUserId();
        var result = await _userManagementService.ResetPasswordAsync(id, adminUserId);

        if (!result.IsSuccess)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = $"Senha redefinida com sucesso. Nova senha temporária: {result.Value}";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// GET /Users/UpdateRole/{id} — Shows the role update form.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> UpdateRole(string id)
    {
        var user = await _userManagementService.GetByIdAsync(id);
        if (user == null)
        {
            TempData["ErrorMessage"] = "Usuário não encontrado.";
            return RedirectToAction(nameof(Index));
        }

        var viewModel = new UserUpdateRoleViewModel
        {
            UserId = user.UserId,
            UserName = user.Name,
            CurrentRole = user.Role,
            NewRole = user.Role == AppRoles.Admin ? AppRoles.Viewer : AppRoles.Admin
        };

        return View(viewModel);
    }

    /// <summary>
    /// POST /Users/UpdateRole — Updates the user role.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateRole(UserUpdateRoleViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var adminUserId = GetUserId();
        var result = await _userManagementService.UpdateRoleAsync(model.UserId, model.NewRole, adminUserId);

        if (!result.IsSuccess)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage!);
            // Reload user data for the view
            var user = await _userManagementService.GetByIdAsync(model.UserId);
            if (user != null)
            {
                model.UserName = user.Name;
                model.CurrentRole = user.Role;
            }
            return View(model);
        }

        TempData["SuccessMessage"] = "Perfil do usuário atualizado com sucesso.";
        return RedirectToAction(nameof(Details), new { id = model.UserId });
    }

    /// <summary>
    /// POST /Users/Delete/{id} — Deletes a user (destructive action with confirmation).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var adminUserId = GetUserId();
        var result = await _userManagementService.DeleteUserAsync(id, adminUserId);

        if (!result.IsSuccess)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = "Usuário removido com sucesso.";
        return RedirectToAction(nameof(Index));
    }

    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }
}
