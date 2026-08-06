namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for the user details page.
/// </summary>
public class UserDetailsViewModel
{
    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool MustChangePassword { get; set; }
    public string? PasswordExpiresAt { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}
