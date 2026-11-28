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
            // Only clear the token if it still matches what this request sent: a login
            // that ran concurrently with this request may have already stored a newer
            // token by the time this 401 comes back, and clearing that one would sign
            // the user back out right after they just signed in.
            var current = await SecureStorage.Default.GetAsync("jwt_token");
            if (!string.IsNullOrEmpty(token) && token == current)
            {
                SecureStorage.Default.Remove("jwt_token");
                _authProvider.NotifyTokenChanged(null);
            }
        }

        return response;
    }
}
