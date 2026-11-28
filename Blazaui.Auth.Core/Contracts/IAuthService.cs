using Blazaui.Auth.Core.Dtos;

namespace Blazaui.Auth.Core.Contracts;

public interface IAuthService
{
    // Blazor Server only sees the new auth cookie after a full page reload;
    // MAUI updates its state reactively via AuthenticationStateProvider, no reload needed.
    bool RequiresReloadAfterSignIn { get; }

    Task<string?> LoginAsync(string email, string password);
    Task<string?> RegisterAsync(string email, string password, string? displayName);

    // false means the server-side sign-out is not confirmed (network error or an
    // unexpected non-401 failure) — callers must not treat the user as logged out
    // or navigate away from the current page on a false result.
    Task<bool> LogoutAsync();

    // Each platform calls api/auth/me over whatever transport it already authenticates
    // with (JS fetch + cookie, Bearer HttpClient, cookie HttpClient) — null means
    // either "not authenticated" or "request failed", callers don't need to tell which.
    Task<MeResponse?> GetMeAsync();
}
