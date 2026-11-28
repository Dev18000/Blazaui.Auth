using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Core.Dtos;

namespace Blazaui.Auth.Wasm.Client.Services;

public class WasmAuthService : IAuthService
{
    private readonly HttpClient _authClient;
    private readonly HttpClient _apiClient;
    private readonly WasmAuthStateProvider _authProvider;

    public WasmAuthService(IHttpClientFactory httpClientFactory, WasmAuthStateProvider authProvider)
    {
        _authClient = httpClientFactory.CreateClient("AuthClient");
        _apiClient = httpClientFactory.CreateClient("ApiClient");
        _authProvider = authProvider;
    }

    // The cascading AuthenticationState updates reactively once NotifyUserChanged() runs
    // its fresh api/auth/me round-trip — no full page reload needed, same as MAUI.
    public bool RequiresReloadAfterSignIn => false;

    public Task<string?> LoginAsync(string email, string password) =>
        SendAsync("api/auth/login?useCookies=true", new LoginRequest(email, password));

    public Task<string?> RegisterAsync(string email, string password, string? displayName) =>
        SendAsync("api/auth/register?useCookies=true", new RegisterRequest(email, password, displayName));

    public async Task<bool> LogoutAsync()
    {
        try
        {
            var response = await _apiClient.PostAsync("api/auth/logout", content: null);
            if (response.IsSuccessStatusCode)
            {
                _authProvider.NotifyUserChanged();
                return true;
            }

            // A 401 here was already handled by ApiCookieCredentialsHandler (it called
            // NotifyLoggedOut()), and still counts as "already signed out" to this caller.
            return response.StatusCode == HttpStatusCode.Unauthorized;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }

    public async Task<MeResponse?> GetMeAsync()
    {
        try
        {
            var response = await _apiClient.GetAsync("api/auth/me");
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<MeResponse>()
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException)
        {
            return null;
        }
        catch (JsonException)
        {
            // A 200 with a body that isn't the JSON we expect (e.g. a proxy's HTML error
            // page) — treat the same as any other "couldn't get a trustworthy answer".
            return null;
        }
    }

    private async Task<string?> SendAsync<TRequest>(string url, TRequest request)
    {
        HttpResponseMessage response;
        try
        {
            response = await _authClient.PostAsJsonAsync(url, request);
        }
        catch (HttpRequestException)
        {
            return "Сервер недоступен. Попробуйте позже.";
        }
        catch (TaskCanceledException)
        {
            return "Сервер недоступен. Попробуйте позже.";
        }

        if (!response.IsSuccessStatusCode)
            return await ExtractErrorAsync(response);

        _authProvider.NotifyUserChanged();
        return null;
    }

    private static async Task<string> ExtractErrorAsync(HttpResponseMessage response)
    {
        try
        {
            var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (payload.TryGetProperty("errors", out var errors))
                return string.Join(" ", errors.EnumerateArray().Select(e => e.GetString()));
        }
        catch
        {
            // response body isn't JSON — fall through to the generic error message below
        }

        return "Не удалось выполнить запрос.";
    }
}
