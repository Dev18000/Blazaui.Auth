using System.Net;
using static Blazaui.Auth.Tests.TestRequests;

namespace Blazaui.Auth.Tests;

public class RateLimitTests : IClassFixture<RateLimitedAuthWebApplicationFactory>
{
    private readonly RateLimitedAuthWebApplicationFactory _factory;

    public RateLimitTests(RateLimitedAuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Login_ExceedingPermitLimit_Returns429()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt < 5 && last?.StatusCode != HttpStatusCode.TooManyRequests; attempt++)
        {
            last = await PostAsync(client, "/api/auth/login", new { email, password = "wrong-password" });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
    }

    [Fact]
    public async Task Me_IsNotSubjectToTheLoginRateLimit()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        // Burn through the whole login/register budget first...
        HttpResponseMessage? lastLogin = null;
        for (var attempt = 0; attempt < 3; attempt++)
            lastLogin = await PostAsync(client, "/api/auth/login", new { email, password = "wrong-password" });

        // ...confirm the budget is actually exhausted (otherwise the next assertion would
        // pass for the wrong reason — /me "not rate limited" proves nothing if login never
        // got rate limited in the first place)...
        Assert.Equal(HttpStatusCode.TooManyRequests, lastLogin!.StatusCode);

        // ...then GET api/auth/me must still answer normally (401 for "not logged in"),
        // not 429 — it isn't rate-limited at all, see [EnableRateLimiting] placement on
        // AuthController.
        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
