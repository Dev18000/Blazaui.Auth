using Blazaui.Auth.Core.Contracts;
using Microsoft.JSInterop;

namespace Blazaui.Auth.Web.Server.Services;

public class WebAuthService : IAuthService
{
    private readonly IJSRuntime _js;

    public WebAuthService(IJSRuntime js)
    {
        _js = js;
    }

    public bool RequiresReloadAfterSignIn => true;

    // Calls go through JS interop (fetch) instead of a server-side HttpClient so the
    // browser itself receives and stores the Set-Cookie response header — a request
    // made from the server would never reach the user's browser cookie jar.
    public Task<string?> LoginAsync(string email, string password) =>
        _js.InvokeAsync<string?>("blazauiAuth.auth", "/api/auth/login", new { email, password }).AsTask();

    public Task<string?> RegisterAsync(string email, string password, string? displayName) =>
        _js.InvokeAsync<string?>("blazauiAuth.auth", "/api/auth/register", new { email, password, displayName }).AsTask();

    public async Task LogoutAsync() =>
        await _js.InvokeVoidAsync("blazauiAuth.auth", "/api/auth/logout", new { });
}
