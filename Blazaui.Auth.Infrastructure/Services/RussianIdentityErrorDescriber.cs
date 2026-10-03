using Microsoft.AspNetCore.Identity;

namespace Blazaui.Auth.Infrastructure.Services;

public class RussianIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => new()
    { Code = nameof(DefaultError), Description = "Неизвестная ошибка." };

    public override IdentityError ConcurrencyFailure() => new()
    { Code = nameof(ConcurrencyFailure), Description = "Данные были изменены другим запросом. Повторите попытку." };

    public override IdentityError PasswordMismatch() => new()
    { Code = nameof(PasswordMismatch), Description = "Неверный пароль." };

    public override IdentityError InvalidToken() => new()
    { Code = nameof(InvalidToken), Description = "Недействительный токен." };

    public override IdentityError LoginAlreadyAssociated() => new()
    { Code = nameof(LoginAlreadyAssociated), Description = "Пользователь с таким логином уже существует." };

    public override IdentityError InvalidUserName(string? userName) => new()
    { Code = nameof(InvalidUserName), Description = $"Имя пользователя \"{userName}\" некорректно." };

    public override IdentityError InvalidEmail(string? email) => new()
    { Code = nameof(InvalidEmail), Description = $"Адрес \"{email}\" не является корректным email." };

    public override IdentityError DuplicateUserName(string userName) => new()
    { Code = nameof(DuplicateUserName), Description = $"Пользователь с именем \"{userName}\" уже зарегистрирован." };

    public override IdentityError DuplicateEmail(string email) => new()
    { Code = nameof(DuplicateEmail), Description = $"Пользователь с email \"{email}\" уже зарегистрирован." };

    public override IdentityError InvalidRoleName(string? role) => new()
    { Code = nameof(InvalidRoleName), Description = $"Имя роли \"{role}\" некорректно." };

    public override IdentityError DuplicateRoleName(string role) => new()
    { Code = nameof(DuplicateRoleName), Description = $"Роль \"{role}\" уже существует." };

    public override IdentityError UserAlreadyHasPassword() => new()
    { Code = nameof(UserAlreadyHasPassword), Description = "У пользователя уже задан пароль." };

    public override IdentityError UserLockoutNotEnabled() => new()
    { Code = nameof(UserLockoutNotEnabled), Description = "Блокировка для этого пользователя не включена." };

    public override IdentityError UserAlreadyInRole(string role) => new()
    { Code = nameof(UserAlreadyInRole), Description = $"Пользователь уже состоит в роли \"{role}\"." };

    public override IdentityError UserNotInRole(string role) => new()
    { Code = nameof(UserNotInRole), Description = $"Пользователь не состоит в роли \"{role}\"." };

    public override IdentityError PasswordTooShort(int length) => new()
    { Code = nameof(PasswordTooShort), Description = $"Пароль должен быть не короче {length} символов." };

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => new()
    { Code = nameof(PasswordRequiresUniqueChars), Description = $"Пароль должен содержать не менее {uniqueChars} различных символов." };

    public override IdentityError PasswordRequiresNonAlphanumeric() => new()
    { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "Пароль должен содержать хотя бы один не буквенно-цифровой символ." };

    public override IdentityError PasswordRequiresDigit() => new()
    { Code = nameof(PasswordRequiresDigit), Description = "Пароль должен содержать хотя бы одну цифру." };

    public override IdentityError PasswordRequiresLower() => new()
    { Code = nameof(PasswordRequiresLower), Description = "Пароль должен содержать хотя бы одну строчную букву." };

    public override IdentityError PasswordRequiresUpper() => new()
    { Code = nameof(PasswordRequiresUpper), Description = "Пароль должен содержать хотя бы одну заглавную букву." };
}
