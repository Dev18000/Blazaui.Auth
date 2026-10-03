namespace Blazaui.Auth.Core.Contracts;

public interface IAuthService
{
    // Blazor Server only sees the new auth cookie after a full page reload;
    // MAUI updates its state reactively via AuthenticationStateProvider, no reload needed.
    bool RequiresReloadAfterSignIn { get; }

    Task<string?> LoginAsync(string email, string password);
    Task<string?> RegisterAsync(string email, string password, string? displayName);
    Task LogoutAsync();
}
