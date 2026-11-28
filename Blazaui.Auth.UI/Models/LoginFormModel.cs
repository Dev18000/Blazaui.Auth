using System.ComponentModel.DataAnnotations;

namespace Blazaui.Auth.UI.Models;

// A form-only model, distinct from Core.Dtos.LoginRequest: that DTO's positional
// properties are init-only, which <InputText @bind-Value> can't assign to after
// construction, and EditForm/DataAnnotationsValidator need a mutable model to bind.
public class LoginFormModel
{
    [Required(ErrorMessage = "Укажите email."), EmailAddress(ErrorMessage = "Некорректный email.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите пароль.")]
    public string Password { get; set; } = string.Empty;
}
