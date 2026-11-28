using System.Net;

namespace Blazaui.Auth.Wasm.Client.Services;

// Only attached to "ApiClient" (api/auth/me, logout, and future protected endpoints) —
// deliberately NOT to "AuthClient" (login/register), where a 401 just means "wrong
// password" and resetting auth state there would be meaningless noise, not a session
// expiry signal.
public class ApiCookieCredentialsHandler : CookieCredentialsHandler
{
    private readonly WasmAuthStateProvider _authProvider;

    public ApiCookieCredentialsHandler(WasmAuthStateProvider authProvider)
    {
        _authProvider = authProvider;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            // The cookie expired or was revoked — reset the cached auth state instead of
            // leaving the UI stuck showing "authorized" while every call 401s, same as
            // JwtAuthHandler does for MAUI. NotifyLoggedOut() (not NotifyUserChanged())
            // because this response IS the request that would re-trigger the same 401 —
            // re-fetching api/auth/me here would recurse through this same handler forever.
            _authProvider.NotifyLoggedOut();
        }

        return response;
    }
}
