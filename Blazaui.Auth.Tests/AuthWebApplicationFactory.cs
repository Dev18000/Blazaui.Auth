using Blazaui.Auth.Infrastructure.Data;
using Blazaui.Auth.Web.Server.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Blazaui.Auth.Tests;

// Swaps the real SQL Server connection string for a Sqlite in-memory database that lives
// for the lifetime of this factory — an integration test suite has no business depending
// on (or standing up) an actual SQL Server instance.
public class AuthWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public AuthWebApplicationFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:SecretKey"] = "integration-test-secret-key-needs-32-bytes-min",
                ["JwtSettings:Issuer"] = "Blazaui.Auth.Tests",
                ["JwtSettings:Audience"] = "Blazaui.Auth.Tests.Clients",
                ["JwtSettings:ExpiryMinutes"] = "60",
                ["ConnectionStrings:DefaultConnection"] = "DataSource=unused-but-required;",
                ["Cors:Origins:0"] = "https://localhost:7157",
                // High enough that a whole test class's worth of login/register calls never
                // collides with the production-sized limit this is meant to test around,
                // not the limiter itself.
                ["RateLimiting:Auth:PermitLimit"] = "1000"
            });
        });

        builder.ConfigureServices(services =>
        {
            // RemoveAll<DbContextOptions<AppDbContext>>() alone isn't enough: EF Core
            // composes every registered IDbContextOptionsConfiguration<T> when building
            // options, so without removing that too, the original UseSqlServer(...) call
            // from Program.cs still gets applied alongside UseSqlite(...) here, and EF
            // refuses to run with two providers configured on the same context.
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options
                .UseSqlite(_connection)
                // The migration snapshot was authored against SqlServer; EF computes a
                // different fingerprint for the same model under Sqlite and would
                // otherwise refuse to migrate a model it thinks has unmigrated changes —
                // irrelevant here since this database only exists for this test run.
                .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

            // The shipped migrations contain SqlServer-specific column type strings (e.g.
            // "nvarchar(450)") baked in at scaffold time, which Sqlite can't execute — so
            // this test database is schema-created straight from the current model instead
            // of migrated. Program.cs itself stays unaware "Testing" is a concept at all.
            services.RemoveAll<IDatabaseInitializer>();
            services.AddScoped<IDatabaseInitializer, EnsureCreatedDatabaseInitializer>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
        }
    }

    private sealed class EnsureCreatedDatabaseInitializer : IDatabaseInitializer
    {
        public void Initialize(AppDbContext db) => db.Database.EnsureCreated();
    }
}
