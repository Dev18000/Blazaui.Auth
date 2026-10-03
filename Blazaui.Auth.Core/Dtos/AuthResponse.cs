namespace Blazaui.Auth.Core.Dtos;

public record AuthResponse(string UserId, string Email, string? DisplayName, string Token);
