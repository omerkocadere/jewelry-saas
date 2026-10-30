using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The real <see cref="ExchangeRateService"/> over a test's own rate rows, built by hand as one request
/// would be handed it.
/// </summary>
/// <remarks>
/// What outlives a request — the snapshot cache, the feed's version, the lock table — is passed in, so
/// a test builds one service per "request" and shares those between them, exactly as the running app does.
/// </remarks>
internal static class LiveExchangeRates
{
    /// <param name="now">
    /// The moment the rate table is read at: rows older than the freshness window before it are not seen.
    /// </param>
    /// <param name="options">The <c>ExchangeRate</c> section as this request reads it; the defaults unless given.</param>
    /// <param name="environment">
    /// The environment the process runs in. Production unless a test names another: what a tenant gets is
    /// what a test reads, and a Development-only switch has to be asked for.
    /// </param>
    public static ExchangeRateService Service(
        ApplicationDbContext db,
        DateTimeOffset now,
        HybridCache cache,
        RateFeed feed,
        RateLocks locks,
        ExchangeRateOptions? options = null,
        string? environment = null
    )
    {
        var store = new RateStore(db, new FixedTimeProvider(now));
        var snapshot = new FixedOptionsSnapshot<ExchangeRateOptions>(options ?? new ExchangeRateOptions());

        return new ExchangeRateService(
            new OneStoreRunner(store),
            db,
            snapshot,
            cache,
            feed,
            locks,
            new NamedEnvironment(environment ?? Environments.Production)
        );
    }

    /// <summary>A throwaway in-process HybridCache, unconnected to any other test's.</summary>
    public static HybridCache NewCache()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    /// <summary>
    /// Hands the seeded <see cref="RateStore"/> to the cache factory, which resolves one per load in the platform's
    /// scope.
    /// </summary>
    /// <remarks>
    /// The service takes a runner rather than a store because a HybridCache load outlives the request that started
    /// it — see <c>ExchangeRateService.LoadAsync</c>. A test has one store and one context, so every "scope" here is
    /// the same thing; hand-written rather than a container, so it cannot quietly resolve anything the production
    /// factory does not ask for, and a tenant's scope, which the load never opens, throws.
    /// </remarks>
    private sealed class OneStoreRunner(RateStore store) : IDataScopeRunner, IServiceProvider
    {
        public Task InTenantAsync(int tenantId, Func<IServiceProvider, Task> work) =>
            throw new InvalidOperationException("The rate snapshot is the platform's; no tenant's scope loads it.");

        public Task<T> InTenantAsync<T>(int tenantId, Func<IServiceProvider, Task<T>> work) =>
            throw new InvalidOperationException("The rate snapshot is the platform's; no tenant's scope loads it.");

        public Task InPlatformAsync(Func<IServiceProvider, Task> work) => work(this);

        public Task<T> InPlatformAsync<T>(Func<IServiceProvider, Task<T>> work) => work(this);

        public object? GetService(Type serviceType) => serviceType == typeof(RateStore) ? store : null;
    }

    /// <summary>
    /// An <see cref="IOptionsSnapshot{T}"/> over one fixed value, for constructing
    /// <see cref="ExchangeRateService"/> outside DI.
    /// </summary>
    private sealed class FixedOptionsSnapshot<T>(T value) : IOptionsSnapshot<T>
        where T : class
    {
        public T Value { get; } = value;

        public T Get(string? name) => Value;
    }

    /// <summary>A host that is nothing but its environment's name — all the rate service asks of one.</summary>
    private sealed class NamedEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "KuyumSmart";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
