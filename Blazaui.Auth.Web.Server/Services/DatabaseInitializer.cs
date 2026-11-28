using Blazaui.Auth.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Blazaui.Auth.Web.Server.Services;

// A seam purely for testability: the integration test factory swaps this for an
// EnsureCreated()-based implementation (the shipped migrations were authored against
// SqlServer syntax and can't run against the Sqlite database tests use), without Program.cs
// needing to know "Testing" is a concept at all.
public interface IDatabaseInitializer
{
    void Initialize(AppDbContext db);
}

// Migrations run on startup so that after cloning the repo, "dotnet run" is enough on its
// own — no separate "dotnet ef database update" step needed.
public class MigratingDatabaseInitializer : IDatabaseInitializer
{
    public void Initialize(AppDbContext db) => db.Database.Migrate();
}
