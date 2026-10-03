using System.ComponentModel.DataAnnotations;

namespace Blazaui.Auth.Core.Dtos;

public record LoginRequest(
    [Required(ErrorMessage = "Укажите email."), EmailAddress(ErrorMessage = "Некорректный email.")] string Email,
    [Required(ErrorMessage = "Укажите пароль.")] string Password);
