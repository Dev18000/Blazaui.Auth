using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Blazaui.Auth.Core.Dtos;
using Microsoft.AspNetCore.Mvc.Testing;
using static Blazaui.Auth.Tests.TestRequests;

namespace Blazaui.Auth.Tests;

public class AuthControllerTests : IClassFixture<AuthWebApplicationFactory>
{
    private readonly AuthWebApplicationFactory _factory;

    public AuthControllerTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CookieFlow_RegisterThenMe_ReturnsAuthenticatedProfile()
    {
        // WebApplicationFactoryClientOptions.HandleCookies defaults to true, so the
        // cookie the server sets on register is carried automatically to the next
        // request on this same HttpClient — exactly what a browser would do.
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        var registerResponse = await PostAsync(client, "/api/auth/register?useCookies=true",
            new { email, password = "P@ssw0rd!", displayName = "Cookie User" });
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.Null(auth!.Token); // useCookies=true: the cookie is the credential, not a JWT.

        var meResponse = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var me = await meResponse.Content.ReadFromJsonAsync<MeResponse>();
        Assert.NotNull(me);
        Assert.Equal(email, me!.Email);
        Assert.Equal("Cookie User", me.DisplayName);
    }

    [Fact]
    public async Task BearerFlow_RegisterThenMe_ReturnsAuthenticatedProfile()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        var registerResponse = await PostAsync(client, "/api/auth/register",
            new { email, password = "P@ssw0rd!", displayName = "Bearer User" });
        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth?.Token); // no useCookies: the server must hand back a JWT.

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        var meResponse = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await meResponse.Content.ReadFromJsonAsync<MeResponse>();
        Assert.Equal(email, me!.Email);
    }

    [Fact]
    public async Task Login_MissingCsrfHeader_IsRejectedWithBadRequest()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();
        await PostAsync(client, "/api/auth/register", new { email, password = "P@ssw0rd!", displayName = (string?)null });

        // No X-Requested-With header this time — simulates a cross-site form post, which
        // can carry an ambient cookie but can't set a custom header.
        var response = await PostAsync(client, "/api/auth/login?useCookies=true",
            new { email, password = "P@ssw0rd!" }, withCsrfHeader: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Logout_WithCsrfHeader_Succeeds()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();
        await PostAsync(client, "/api/auth/register?useCookies=true",
            new { email, password = "P@ssw0rd!", displayName = (string?)null });

        var response = await PostAsync(client, "/api/auth/logout", new { });

        Assert.True(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Logout_WithoutCsrfHeader_IsRejectedWithBadRequest()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();
        await PostAsync(client, "/api/auth/register?useCookies=true",
            new { email, password = "P@ssw0rd!", displayName = (string?)null });

        var response = await PostAsync(client, "/api/auth/logout", new { }, withCsrfHeader: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Logout_WithStaleCookie_Returns401()
    {
        var client = _factory.CreateClient();

        // A garbage value for the Identity cookie isn't "no cookie" — it's a credential
        // that fails to decrypt/validate, which must land the caller back at "not
        // authenticated" (401 from [Authorize]), not throw or otherwise 500.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Cookie", ".AspNetCore.Identity.Application=stale-and-invalid-cookie-value");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_RepeatedFailures_EventuallyLocksOutTheAccount()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();
        await PostAsync(client, "/api/auth/register", new { email, password = "P@ssw0rd!", displayName = (string?)null });

        ErrorResponse? lastBody = null;
        HttpStatusCode? lastStatus = null;
        for (var attempt = 0; attempt < 10 && lastBody?.Errors.Any(e => e.Contains("заблокирован")) != true; attempt++)
        {
            var response = await PostAsync(client, "/api/auth/login", new { email, password = "wrong-password" });
            lastStatus = response.StatusCode;
            lastBody = response.StatusCode == HttpStatusCode.Unauthorized
                ? await response.Content.ReadFromJsonAsync<ErrorResponse>()
                : null;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, lastStatus);
        Assert.Contains(lastBody!.Errors, e => e.Contains("заблокирован"));
    }

    [Fact]
    public async Task Me_WithoutCredentials_Returns401WithoutRedirecting()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/api/auth/me");

        // The cookie scheme's default behavior is a 302 to the login page — Program.cs's
        // OnRedirectToLogin must override that for /api paths so an API caller gets a
        // plain status code back, not an HTML redirect it can't do anything with.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
