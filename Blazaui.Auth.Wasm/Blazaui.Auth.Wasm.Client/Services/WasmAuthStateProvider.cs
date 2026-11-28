using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Blazaui.Auth.Core.Dtos;
using Microsoft.AspNetCore.Components.Authorization;

namespace Blazaui.Auth.Wasm.Client.Services;

// Cookie-based, same idea as the server-side AuthenticationStateProvider Blazor Server
// uses: the cookie itself carries no claims the client can read, so state is resolved by
// asking the server (GET api/auth/me) instead of decoding a JWT locally.
public class WasmAuthStateProvider : AuthenticationStateProvider
{
    private const int MaxAttempts = 3;

    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
    private readonly IHttpClientFactory _httpClientFactory;
    private Task<AuthenticationState>? _cachedState;

    public WasmAuthStateProvider(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    // Cached so every <AuthorizeView>/<AuthorizeRouteView> on the page doesn't each
    // trigger their own round-trip to api/auth/me — only login/logout invalidate it.
    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        if (_cachedState is not null)
            return _cachedState;

        // The self-reference lets FetchStateAsync tell, once its retries are exhausted,
        // whether it's still the current cache entry before clearing it — see the comment
        // on FetchStateAsync for why that check matters.
        Task<AuthenticationState> myTask = null!;
        myTask = FetchStateAsync(() => ReferenceEquals(_cachedState, myTask));
        _cachedState = myTask;
        return myTask;
    }

    public void NotifyUserChanged()
    {
        _cachedState = null;
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    // Sets the cached state straight to Anonymous, with no new api/auth/me round-trip —
    // used by ApiCookieCredentialsHandler on a 401. Calling NotifyUserChanged() there
    // instead would re-fetch api/auth/me through the same handler, 401 again, and notify
    // again: an infinite loop. This mirrors MauiAuthStateProvider.NotifyTokenChanged(null),
    // which builds Anonymous locally for the same reason — no server round-trip on logout.
    //
    // This overwrites unconditionally, unlike FetchStateAsync's own cleanup — so a slow,
    // already-stale request that only now comes back with a 401 (its cookie was invalidated
    // before a since-completed login/logout already moved the user on) can momentarily stomp
    // a legitimately fresh cached state with Anonymous. In practice that's a brief, harmless
    // flash: the UI shows logged-out and may bounce to /login for a moment, then recovers on
    // the next real check (a navigation, a manual refresh, or another login/logout call).
    public void NotifyLoggedOut()
    {
        _cachedState = Task.FromResult(new AuthenticationState(Anonymous));
        NotifyAuthenticationStateChanged(_cachedState);
    }

    // A 401 is the only outcome that actually means "not authenticated" — that one gets
    // cached. A network failure or a 5xx means "don't know yet": retried a few times with
    // a short backoff, and if still unresolved, the result handed back is Anonymous (a
    // cascading parameter can't be left pending) but NOT cached, so the next access tries
    // again instead of being stuck showing "logged out" until the user manually refreshes.
    //
    // isStillCurrent guards that last step: while this loop was sleeping between retries, a
    // concurrent NotifyUserChanged()/NotifyLoggedOut() (e.g. the user logged in from another
    // tab's worth of UI, or a 401 arrived on an unrelated request) may have already replaced
    // _cachedState with a newer, legitimate Task. Blindly nulling the field here would
    // discard that newer state and force a redundant re-fetch — so only clear it if it's
    // still exactly the Task this call itself produced.
    private async Task<AuthenticationState> FetchStateAsync(Func<bool> isStillCurrent)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var outcome = await TryFetchOnceAsync();
            if (outcome is not null)
                return outcome;

            if (attempt < MaxAttempts)
                await Task.Delay(TimeSpan.FromMilliseconds(300 * attempt));
        }

        if (isStillCurrent())
            _cachedState = null;

        return new AuthenticationState(Anonymous);
    }

    // Returns null when the attempt didn't produce a trustworthy answer (network error,
    // timeout, or a 5xx) — the caller retries in that case instead of treating null as
    // "anonymous".
    private async Task<AuthenticationState?> TryFetchOnceAsync()
    {
        HttpResponseMessage response;
        try
        {
            var client = _httpClientFactory.CreateClient("ApiClient");
            response = await client.GetAsync("api/auth/me");
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException)
        {
            // HttpClient surfaces a request timeout as a canceled task, not an
            // HttpRequestException — same "don't know yet, retry" treatment as one.
            return null;
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
            return new AuthenticationState(Anonymous);

        if (!response.IsSuccessStatusCode)
            return null;

        MeResponse? me;
        try
        {
            me = await response.Content.ReadFromJsonAsync<MeResponse>();
        }
        catch (JsonException)
        {
            // A 200 with a body that isn't the JSON we expect — not a trustworthy answer
            // either way, same treatment as a network error: retry rather than conclude
            // anonymous from what might just be a malformed response.
            return null;
        }

        if (me is null)
            return new AuthenticationState(Anonymous);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, me.Id),
            new(ClaimTypes.Email, me.Email)
        };
        if (!string.IsNullOrEmpty(me.DisplayName))
            claims.Add(new Claim("displayName", me.DisplayName));

        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "cookie")));
    }
}
