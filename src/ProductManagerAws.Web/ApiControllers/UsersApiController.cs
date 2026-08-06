using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Models.Requests;
using ProductManagerAws.Web.Services;

namespace ProductManagerAws.Web.ApiControllers;

/// <summary>
/// REST API controller for user management operations.
/// All endpoints require Admin role authorization.
/// </summary>
[Route("api/admin/users")]
[ApiController]
[IgnoreAntiforgeryToken]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class UsersApiController : ControllerBase
{
    private readonly IUserManagementService _userManagementService;
    private readonly ILogger<UsersApiController> _logger;

    private const int MaxPageSize = 50;
    private const int DefaultPageSize = 20;

    public UsersApiController(
        IUserManagementService userManagementService,
        ILogger<UsersApiController> logger)
    {
        _userManagementService = userManagementService;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/admin/users — Lists users with pagination.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = DefaultPageSize)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = DefaultPageSize;
        if (pageSize > MaxPageSize) pageSize = MaxPageSize;

        var result = await _userManagementService.ListUsersAsync(page, pageSize);

        return Ok(new
        {
            items = result.Items.Select(u => MapUserToResponse(u)),
            totalItems = result.TotalItems,
            currentPage = result.CurrentPage,
            totalPages = result.TotalPages,
            pageSize = result.PageSize
        });
    }

    /// <summary>
    /// GET /api/admin/users/{id} — Gets a user by ID.
    /// </summary>
    [HttpGet("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetById(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest(new { statusCode = 400, error = "O ID do usuário é obrigatório." });

        var user = await _userManagementService.GetByIdAsync(id);
        if (user == null)
            return NotFound(new { statusCode = 404, error = "Usuário não encontrado." });

        return Ok(MapUserToResponse(user));
    }

    /// <summary>
    /// POST /api/admin/users — Creates a new user.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Create([FromBody] CreateUserApiRequest request)
    {
        if (request == null)
            return BadRequest(new { statusCode = 400, error = "O corpo da requisição é obrigatório." });

        var adminUserId = GetUserId();
        var createRequest = new CreateUserRequest(
            Name: request.Name ?? string.Empty,
            Email: request.Email ?? string.Empty,
            Role: request.Role ?? string.Empty,
            Password: request.Password);

        var result = await _userManagementService.CreateUserAsync(createRequest, adminUserId);

        if (!result.IsSuccess)
        {
            if (result.ErrorMessage!.Contains("já está cadastrado"))
                return Conflict(new { statusCode = 409, error = result.ErrorMessage });

            return BadRequest(new { statusCode = 400, error = result.ErrorMessage });
        }

        var userResponse = MapUserToResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { id = result.Value!.UserId }, userResponse);
    }

    /// <summary>
    /// PUT /api/admin/users/{id} — Updates a user (role change).
    /// </summary>
    [HttpPut("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateUserApiRequest request)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest(new { statusCode = 400, error = "O ID do usuário é obrigatório." });

        if (request == null)
            return BadRequest(new { statusCode = 400, error = "O corpo da requisição é obrigatório." });

        var adminUserId = GetUserId();

        // Handle role update
        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            var roleResult = await _userManagementService.UpdateRoleAsync(id, request.Role, adminUserId);
            if (!roleResult.IsSuccess)
            {
                if (roleResult.ErrorMessage!.Contains("não encontrado"))
                    return NotFound(new { statusCode = 404, error = roleResult.ErrorMessage });

                if (roleResult.ErrorMessage.Contains("último administrador"))
                    return Conflict(new { statusCode = 409, error = roleResult.ErrorMessage });

                return BadRequest(new { statusCode = 400, error = roleResult.ErrorMessage });
            }
        }

        // Handle status changes (block/unblock)
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (request.Status.Equals("Blocked", StringComparison.OrdinalIgnoreCase))
            {
                var blockResult = await _userManagementService.BlockUserAsync(id, adminUserId);
                if (!blockResult.IsSuccess)
                {
                    if (blockResult.ErrorMessage!.Contains("não encontrado"))
                        return NotFound(new { statusCode = 404, error = blockResult.ErrorMessage });

                    return BadRequest(new { statusCode = 400, error = blockResult.ErrorMessage });
                }
            }
            else if (request.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                var unblockResult = await _userManagementService.UnblockUserAsync(id, adminUserId);
                if (!unblockResult.IsSuccess)
                {
                    if (unblockResult.ErrorMessage!.Contains("não encontrado"))
                        return NotFound(new { statusCode = 404, error = unblockResult.ErrorMessage });

                    return BadRequest(new { statusCode = 400, error = unblockResult.ErrorMessage });
                }
            }
            else
            {
                return BadRequest(new { statusCode = 400, error = "O status deve ser Active ou Blocked." });
            }
        }

        // Return updated user
        var user = await _userManagementService.GetByIdAsync(id);
        if (user == null)
            return NotFound(new { statusCode = 404, error = "Usuário não encontrado." });

        return Ok(MapUserToResponse(user));
    }

    /// <summary>
    /// DELETE /api/admin/users/{id} — Deletes a user.
    /// </summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest(new { statusCode = 400, error = "O ID do usuário é obrigatório." });

        var adminUserId = GetUserId();
        var result = await _userManagementService.DeleteUserAsync(id, adminUserId);

        if (!result.IsSuccess)
        {
            if (result.ErrorMessage!.Contains("não encontrado"))
                return NotFound(new { statusCode = 404, error = result.ErrorMessage });

            if (result.ErrorMessage.Contains("último administrador") || result.ErrorMessage.Contains("próprio usuário"))
                return Conflict(new { statusCode = 409, error = result.ErrorMessage });

            return BadRequest(new { statusCode = 400, error = result.ErrorMessage });
        }

        return Ok(new { statusCode = 200, message = "Usuário removido com sucesso." });
    }

    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }

    private static object MapUserToResponse(Models.Entities.User user)
    {
        return new
        {
            userId = user.UserId,
            name = user.Name,
            email = user.Email,
            role = user.Role,
            status = user.Status,
            mustChangePassword = user.MustChangePassword,
            createdAt = user.CreatedAt,
            updatedAt = user.UpdatedAt
        };
    }
}

/// <summary>
/// Request body for creating a user via API.
/// </summary>
public record CreateUserApiRequest
{
    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? Role { get; init; }
    public string? Password { get; init; }
}

/// <summary>
/// Request body for updating a user via API.
/// Supports role change and status change (block/unblock).
/// </summary>
public record UpdateUserApiRequest
{
    public string? Role { get; init; }
    public string? Status { get; init; }
}
