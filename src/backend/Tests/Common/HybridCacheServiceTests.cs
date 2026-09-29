using KuyumSmart.Infrastructure.Services.Caching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// What a cache factory can see of the request that asked for it.
/// </summary>
/// <remarks>
/// Every tenant filter reads the shop from the request's <c>HttpContext</c>, which lives in an
/// <see cref="AsyncLocal{T}"/>. A factory that runs where that value does not flow runs with no shop —
/// and a query with no shop reads every shop's rows, then caches them under this shop's key.
/// </remarks>
public class HybridCacheServiceTests
{
    private static readonly AsyncLocal<string?> Ambient = new();

    [Fact]
    public async Task AFactory_SeesTheCallersAmbientContext_WhenTheCallerCanCancel()
    {
        var cache = Build();
        using var cancellable = new CancellationTokenSource();
        Ambient.Value = "shop-7";

        var seen = await cache.GetOrCreateAsync(
            "k:cancellable",
            _ => ValueTask.FromResult(Ambient.Value),
            cancellationToken: cancellable.Token
        );

        Assert.Equal("shop-7", seen);
    }

    [Fact]
    public async Task AFactory_SeesTheCallersAmbientContext_WhenTheCallerCannotCancel()
    {
        var cache = Build();
        Ambient.Value = "shop-7";

        var seen = await cache.GetOrCreateAsync("k:none", _ => ValueTask.FromResult(Ambient.Value));

        Assert.Equal("shop-7", seen);
    }

    /// <summary>
    /// Callers asking for the same key at once share one run of the factory. The first caller walking
    /// away must not cancel the run the others are waiting on.
    /// </summary>
    [Fact]
    public async Task TheFirstCallerLeaving_DoesNotCancelTheRunOthersShare()
    {
        var cache = Build();
        using var cancellable = new CancellationTokenSource();

        var cancellableFactory = await cache.GetOrCreateAsync(
            "k:token",
            token => ValueTask.FromResult(token.CanBeCanceled),
            cancellationToken: cancellable.Token
        );

        Assert.False(cancellableFactory);
    }

    private static HybridCacheService Build()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return new HybridCacheService(services.BuildServiceProvider().GetRequiredService<HybridCache>());
    }
}
