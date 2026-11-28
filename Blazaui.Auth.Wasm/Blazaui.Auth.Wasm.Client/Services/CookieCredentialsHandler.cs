using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Blazaui.Auth.Wasm.Client.Services;

// The C# equivalent of fetch(..., { credentials: 'include' }) — without this, the browser
// won't attach the cross-origin Identity cookie to requests this HttpClient sends to
// Web.Server, and won't store the Set-Cookie it gets back from login/register either.
public class CookieCredentialsHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        // Required by the server's CSRF check on every state-changing /api call — a
        // cross-site form can't set this header, a same-origin script can.
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        return base.SendAsync(request, cancellationToken);
    }
}
