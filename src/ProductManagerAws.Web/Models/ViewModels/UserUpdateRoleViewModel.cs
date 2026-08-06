using System.ComponentModel.DataAnnotations;

namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for the user role update form.
/// </summary>
public class UserUpdateRoleViewModel
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public string CurrentRole { get; set; } = string.Empty;

    [Required(ErrorMessage = "O perfil é obrigatório.")]
    [Display(Name = "Novo Perfil")]
    public string NewRole { get; set; } = string.Empty;
}
