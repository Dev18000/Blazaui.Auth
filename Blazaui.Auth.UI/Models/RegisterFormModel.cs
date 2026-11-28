using System.ComponentModel.DataAnnotations;

namespace Blazaui.Auth.UI.Models;

// See LoginFormModel for why this isn't just Core.Dtos.RegisterRequest.
public class RegisterFormModel
{
    [Required(ErrorMessage = "Укажите email."), EmailAddress(ErrorMessage = "Некорректный email.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите пароль."), MinLength(6, ErrorMessage = "Пароль должен быть не короче 6 символов.")]
    public string Password { get; set; } = string.Empty;

    public string? DisplayName { get; set; }
}
