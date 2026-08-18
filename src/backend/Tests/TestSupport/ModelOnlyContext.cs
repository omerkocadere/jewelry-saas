using KuyumSmart.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Builds an <see cref="ApplicationDbContext"/> for tests that read the model or the SQL EF would
/// emit, rather than data.
/// </summary>
/// <remarks>
/// The connection string is never opened: <c>ToQueryString()</c> and model validation need a
/// configured provider, not a reachable server — so these tests run anywhere <c>dotnet test</c>
/// does, with no database and no fixture.
/// </remarks>
internal static class ModelOnlyContext
{
    internal static ApplicationDbContext Create(Action<DbContextOptionsBuilder>? configure = null)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(
            "Server=(local);Database=none;Trusted_Connection=True;TrustServerCertificate=True"
        );

        configure?.Invoke(builder);

        return new ApplicationDbContext(builder.Options, new FakeCurrentUser());
    }
}
