using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Core.Dtos;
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
        SendAsync("/api/auth/login?useCookies=true", new { email, password });

    public Task<string?> RegisterAsync(string email, string password, string? displayName) =>
        SendAsync("/api/auth/register?useCookies=true", new { email, password, displayName });

    public async Task<bool> LogoutAsync()
    {
        try
        {
            return await _js.InvokeAsync<bool>("blazauiAuth.logout", "/api/auth/logout");
        }
        catch (JSException)
        {
            return false;
        }
        catch (JSDisconnectedException)
        {
            // The circuit is gone — there's no UI left to update either way.
            return false;
        }
    }

    // Same reasoning as above: a server-side HttpClient wouldn't carry the browser's
    // cookie at all, so this goes through fetch too.
    public async Task<MeResponse?> GetMeAsync()
    {
        try
        {
            return await _js.InvokeAsync<MeResponse?>("blazauiAuth.getJson", "/api/auth/me");
        }
        catch (JSException)
        {
            return null;
        }
        catch (JSDisconnectedException)
        {
            return null;
        }
    }

    private async Task<string?> SendAsync(string url, object payload)
    {
        try
        {
            return await _js.InvokeAsync<string?>("blazauiAuth.auth", url, payload);
        }
        catch (JSException)
        {
            return "Сервер недоступен. Попробуйте позже.";
        }
        catch (JSDisconnectedException)
        {
            return "Сервер недоступен. Попробуйте позже.";
        }
    }
}
