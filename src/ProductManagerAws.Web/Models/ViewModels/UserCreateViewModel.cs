using System.ComponentModel.DataAnnotations;

namespace ProductManagerAws.Web.Models.ViewModels;

/// <summary>
/// ViewModel for the user creation form.
/// </summary>
public class UserCreateViewModel
{
    [Required(ErrorMessage = "O nome é obrigatório.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 100 caracteres.")]
    [Display(Name = "Nome")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "O email é obrigatório.")]
    [EmailAddress(ErrorMessage = "O email informado não é válido.")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "O perfil é obrigatório.")]
    [Display(Name = "Perfil")]
    public string Role { get; set; } = "Viewer";

    [StringLength(100, MinimumLength = 8, ErrorMessage = "A senha deve ter entre 8 e 100 caracteres.")]
    [Display(Name = "Senha (opcional — gerada automaticamente se vazia)")]
    public string? Password { get; set; }
}
