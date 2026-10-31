using KuyumSmart.Application.Common.Tenancy;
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
    /// <summary>A context in the default session's tenant, <see cref="FakeCurrentUser.DefaultTenant"/>.</summary>
    internal static ApplicationDbContext Create(Action<DbContextOptionsBuilder>? configure = null) =>
        Create(DataScope.Tenant(FakeCurrentUser.DefaultTenant), configure);

    /// <summary>A context in <paramref name="scope"/>.</summary>
    internal static ApplicationDbContext Create(DataScope scope, Action<DbContextOptionsBuilder>? configure = null)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(
            "Server=(local);Database=none;Trusted_Connection=True;TrustServerCertificate=True"
        );

        configure?.Invoke(builder);

        return new ApplicationDbContext(builder.Options, TestDataScope.Of(scope));
    }
}
