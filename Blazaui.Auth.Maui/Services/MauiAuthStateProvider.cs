using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace Blazaui.Auth.Maui.Services;

public class MauiAuthStateProvider : AuthenticationStateProvider
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var token = await SecureStorage.Default.GetAsync("jwt_token");
        return new AuthenticationState(string.IsNullOrEmpty(token) ? Anonymous : BuildPrincipal(token));
    }

    public void NotifyTokenChanged(string? token)
    {
        var principal = string.IsNullOrEmpty(token) ? Anonymous : BuildPrincipal(token);
        NotifyAuthenticationStateChanged(Task.FromResult(new AuthenticationState(principal)));
    }

    // The signature is not verified — the token is only used here for UI state
    // (show login vs. dashboard); the real validation happens server-side in AddJwtBearer.
    private static ClaimsPrincipal BuildPrincipal(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3) return Anonymous;

        try
        {
            var payload = ParsePayload(parts[1]);
            if (IsExpired(payload)) return Anonymous;

            var claims = payload.Select(kv => new Claim(kv.Key, kv.Value?.ToString() ?? string.Empty));
            return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "jwt"));
        }
        catch
        {
            return Anonymous;
        }
    }

    private static bool IsExpired(Dictionary<string, object?> payload)
    {
        if (!payload.TryGetValue("exp", out var expValue) ||
            expValue is not JsonElement { ValueKind: JsonValueKind.Number } element)
            return false;

        return DateTimeOffset.FromUnixTimeSeconds(element.GetInt64()) <= DateTimeOffset.UtcNow;
    }

    private static Dictionary<string, object?> ParsePayload(string payload)
    {
        var base64 = payload.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
        return JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? new();
    }
}
