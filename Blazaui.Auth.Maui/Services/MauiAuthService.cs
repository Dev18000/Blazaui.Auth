using System.Net.Http.Json;
using System.Text.Json;
using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Core.Dtos;

namespace Blazaui.Auth.Maui.Services;

public class MauiAuthService : IAuthService
{
    private readonly HttpClient _http;
    private readonly MauiAuthStateProvider _authProvider;

    public MauiAuthService(IHttpClientFactory httpClientFactory, MauiAuthStateProvider authProvider)
    {
        _http = httpClientFactory.CreateClient("AuthClient");
        _authProvider = authProvider;
    }

    public bool RequiresReloadAfterSignIn => false;

    public Task<string?> LoginAsync(string email, string password) =>
        SendAsync("api/auth/login", new LoginRequest(email, password));

    public Task<string?> RegisterAsync(string email, string password, string? displayName) =>
        SendAsync("api/auth/register", new RegisterRequest(email, password, displayName));

    public Task LogoutAsync()
    {
        SecureStorage.Default.Remove("jwt_token");
        _authProvider.NotifyTokenChanged(null);
        return Task.CompletedTask;
    }

    private async Task<string?> SendAsync<TRequest>(string url, TRequest request)
    {
        var response = await _http.PostAsJsonAsync(url, request);
        if (!response.IsSuccessStatusCode)
            return await ExtractErrorAsync(response);

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null) return "Пустой ответ сервера.";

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
            if (payload.TryGetProperty("error", out var error))
                return error.GetString() ?? "Не удалось выполнить запрос.";
        }
        catch
        {
            // response body isn't JSON — fall through to the generic error message below
        }

        return "Не удалось выполнить запрос.";
    }
}
