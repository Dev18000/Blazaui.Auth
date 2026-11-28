using System.Text;
using System.Text.Json;

namespace Blazaui.Auth.Core.Jwt;

// Pulled out of MauiAuthStateProvider as plain static logic so it's unit testable without
// a MAUI runtime (SecureStorage, etc.) in the loop. The signature is never verified here —
// this is only used client-side for UI state (show login vs. dashboard); the real
// validation happens server-side in AddJwtBearer.
public static class JwtExpiryChecker
{
    // A token with no "exp" claim, or one that isn't a valid number, is treated as
    // expired/invalid rather than as "never expires" — a malformed or stripped claim must
    // not grant indefinite access.
    public static bool IsExpired(Dictionary<string, object?> payload)
    {
        if (!payload.TryGetValue("exp", out var expValue) ||
            expValue is not JsonElement { ValueKind: JsonValueKind.Number } element ||
            !element.TryGetInt64(out var seconds))
            return true;

        return DateTimeOffset.FromUnixTimeSeconds(seconds) <= DateTimeOffset.UtcNow;
    }

    public static Dictionary<string, object?> ParsePayload(string payload)
    {
        var base64 = payload.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
        return JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? new();
    }
}
