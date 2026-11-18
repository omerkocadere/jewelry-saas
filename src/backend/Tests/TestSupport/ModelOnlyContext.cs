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

    /// <summary>
    /// A context in the default session's tenant on a model built for it alone, for a test of what EF logs while it
    /// builds the model or an ad-hoc <c>SqlQuery</c> type.
    /// </summary>
    /// <remarks>
    /// The shared model is built once per process and keeps every ad-hoc type added to it, so only the first context to
    /// compile a query over a type hears that type's warnings. A guard on such a warning would pass whenever another test
    /// compiled the query first, which in a whole run it usually has.
    /// </remarks>
    internal static ApplicationDbContext WithOwnModel(Action<DbContextOptionsBuilder> configure) =>
        Create(options =>
        {
            options.EnableServiceProviderCaching(false);
            configure(options);
        });
}
