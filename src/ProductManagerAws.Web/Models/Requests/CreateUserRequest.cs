namespace ProductManagerAws.Web.Models.Requests;

/// <summary>
/// Request for creating a new user in the system.
/// </summary>
public record CreateUserRequest(
    string Name,
    string Email,
    string Role,
    string? Password = null);
