using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A service provider whose <see cref="ApplicationDbContext"/> runs on the fixture's database and takes its data
/// scope from the container, as the app's does — for a test of work that opens scopes of its own.
/// </summary>
/// <remarks>
/// Every <see cref="IInterceptor"/> the container holds goes on the context beside the app's
/// <see cref="TenantEntityInterceptor"/>: a test that watches what the work sends registers its spy as one.
/// </remarks>
internal static class FixtureServices
{
    /// <param name="fixture">The database.</param>
    /// <param name="more">Whatever else the work under test resolves.</param>
    public static ServiceProvider Create(SqlServerFixture fixture, Action<IServiceCollection>? more = null)
    {
        var services = new ServiceCollection().AddLogging().AddDataScope();
        services.AddScoped<TenantEntityInterceptor>();
        services.AddDbContext<ApplicationDbContext>(
            (provider, options) =>
                options
                    .UseSqlServer(fixture.ConnectionString)
                    .AddInterceptors(provider.GetRequiredService<TenantEntityInterceptor>())
                    .AddInterceptors(provider.GetServices<IInterceptor>())
        );
        services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
        more?.Invoke(services);

        return services.BuildServiceProvider(validateScopes: true);
    }
}
