using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Blazaui.Auth.Tests;

// A separate, low-limit factory instead of just lowering AuthWebApplicationFactory's own
// limit: every other integration test relies on a budget large enough that an unrelated
// test class's login/register calls never trip it, which a shared low limit would defeat.
public class RateLimitedAuthWebApplicationFactory : AuthWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        // Config sources added later win — this overrides just the base factory's
        // PermitLimit, read lazily (see Program.cs's own comment on why this has to be
        // lazy to be seen at all), after everything else from the base is already applied.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:Auth:PermitLimit"] = "2",
                ["RateLimiting:Auth:WindowSeconds"] = "60"
            });
        });
    }
}
