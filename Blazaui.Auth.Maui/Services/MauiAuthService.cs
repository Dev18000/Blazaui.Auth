using System.Net.Http.Json;
using System.Text.Json;
using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Core.Dtos;

namespace Blazaui.Auth.Maui.Services;

public class MauiAuthService : IAuthService
{
    private readonly HttpClient _http;
    private readonly HttpClient _apiClient;
    private readonly MauiAuthStateProvider _authProvider;

    public MauiAuthService(IHttpClientFactory httpClientFactory, MauiAuthStateProvider authProvider)
    {
        _http = httpClientFactory.CreateClient("AuthClient");
        _apiClient = httpClientFactory.CreateClient("ApiClient");
        _authProvider = authProvider;
    }

    public bool RequiresReloadAfterSignIn => false;

    public Task<string?> LoginAsync(string email, string password) =>
        SendAsync("api/auth/login", new LoginRequest(email, password));

    public Task<string?> RegisterAsync(string email, string password, string? displayName) =>
        SendAsync("api/auth/register", new RegisterRequest(email, password, displayName));

    // Stateless JWT: there's no server-side session for /api/auth/logout to invalidate for
    // a bearer client, so this is local-only and can't meaningfully fail.
    public Task<bool> LogoutAsync()
    {
        SecureStorage.Default.Remove("jwt_token");
        _authProvider.NotifyTokenChanged(null);
        return Task.FromResult(true);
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
            response = await _http.PostAsJsonAsync(url, request);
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

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null) return "Пустой ответ сервера.";
        // MAUI never passes useCookies=true, so the server always returns a token here —
        // null would mean a server/config mismatch, not a normal auth failure.
        if (auth.Token is null) return "Сервер не вернул токен.";

        await SecureStorage.Default.SetAsync("jwt_token", auth.Token);
        _authProvider.NotifyTokenChanged(auth.Token);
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
