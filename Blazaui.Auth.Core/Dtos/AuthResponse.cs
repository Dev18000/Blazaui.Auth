namespace Blazaui.Auth.Core.Dtos;

// Token is null when the client authenticated with useCookies=true — the cookie is the
// credential in that case, and handing out a JWT too would be redundant attack surface.
public record AuthResponse(string UserId, string Email, string? DisplayName, string? Token);
