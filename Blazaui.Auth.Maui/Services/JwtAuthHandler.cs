using System.Net;
using System.Net.Http.Headers;

namespace Blazaui.Auth.Maui.Services;

public class JwtAuthHandler : DelegatingHandler
{
    private readonly MauiAuthStateProvider _authProvider;

    public JwtAuthHandler(MauiAuthStateProvider authProvider)
    {
        _authProvider = authProvider;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await SecureStorage.Default.GetAsync("jwt_token");
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            // The server expired or revoked the token — sign ourselves out here
            // instead of leaving the UI stuck showing "authorized" while every call fails.
            SecureStorage.Default.Remove("jwt_token");
            _authProvider.NotifyTokenChanged(null);
        }

        return response;
    }
}
