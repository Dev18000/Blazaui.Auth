using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Blazaui.Auth.Tests;

public class ConfigurationValidationTests
{
    [Fact]
    public void Host_FailsToStart_WhenJwtSecretKeyIsTooShort()
    {
        using var factory = new ShortJwtKeyWebApplicationFactory();

        // ValidateOnStart runs its check when the host starts, which CreateClient()
        // triggers — a key under 32 bytes must stop the app from ever accepting a request,
        // not just produce tokens nothing can validate later.
        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }

    private sealed class ShortJwtKeyWebApplicationFactory : AuthWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            // Config sources added later win — this overrides just the base factory's key
            // with one under the 32-byte minimum, after everything else from the base
            // factory (which includes a valid-length key) is already applied.
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["JwtSettings:SecretKey"] = "too-short"
                });
            });
        }
    }
}
