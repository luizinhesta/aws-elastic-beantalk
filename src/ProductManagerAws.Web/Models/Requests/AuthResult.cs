namespace ProductManagerAws.Web.Models.Requests;

public record AuthResult(
    bool Success,
    string? UserId,
    string? Role,
    string? ErrorMessage,
    bool MustChangePassword);
