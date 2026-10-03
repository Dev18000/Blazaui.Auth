using System.ComponentModel.DataAnnotations;

namespace Blazaui.Auth.Core.Dtos;

public record RegisterRequest(
    [Required(ErrorMessage = "Укажите email."), EmailAddress(ErrorMessage = "Некорректный email.")] string Email,
    [Required(ErrorMessage = "Укажите пароль."), MinLength(6, ErrorMessage = "Пароль должен быть не короче 6 символов.")] string Password,
    string? DisplayName);
