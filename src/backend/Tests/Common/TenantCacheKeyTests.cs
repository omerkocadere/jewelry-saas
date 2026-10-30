using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The caching pipeline names a tenant-scoped entry, and the tags a command clears, by the data scope's shop — the
/// shop whose rows the handler read, which is not always the session's: a TV's board runs in the TV's shop, and a
/// runner scope in the shop it was opened for. A scope with no shop caches nothing and clears nothing.
/// </summary>
public class TenantCacheKeyTests
{
    private const string Tag = "board";

    /// <summary>A tenant-scoped query that caches under one tag.</summary>
    private sealed record ShopQuery : IQuery<int>, ICacheableQuery, ITenantScoped
    {
        IReadOnlyCollection<string>? ICacheableQuery.Tags => [Tag];
    }

    /// <summary>A tenant-scoped command that clears that tag.</summary>
    private sealed record ShopCommand : ICommand, ICacheInvalidating, ITenantScoped
    {
        public IReadOnlyCollection<string> InvalidationTags => [Tag];
    }

    [Fact]
    public async Task A_cached_query_is_keyed_and_tagged_by_the_scopes_shop()
    {
        var cache = new RecordingCache();

        var answer = await Caching(cache, DataScope.Shop(5))
            .Handle(new ShopQuery(), _ => Task.FromResult(Result.Success(42)), CancellationToken.None);

        Assert.Equal(42, answer.Value);
        var write = Assert.Single(cache.Writes);
        Assert.Equal(CacheTags.ForTenant(5, nameof(ShopQuery)), write.Key);
        Assert.Equal([CacheTags.All, CacheTags.ForTenant(5, Tag)], write.Tags);
    }

    [Theory]
    [InlineData(DataScopeKind.Platform)]
    [InlineData(DataScopeKind.None)]
    public async Task A_scope_with_no_shop_caches_nothing(DataScopeKind kind)
    {
        var cache = new RecordingCache();
        var ran = 0;

        for (var i = 0; i < 2; i++)
        {
            await Caching(cache, ScopeOf(kind))
                .Handle(
                    new ShopQuery(),
                    _ =>
                    {
                        ran++;
                        return Task.FromResult(Result.Success(42));
                    },
                    CancellationToken.None
                );
        }

        Assert.Equal(2, ran);
        Assert.Empty(cache.Writes);
    }

    [Fact]
    public async Task A_command_clears_the_scopes_shops_tags()
    {
        var cache = new RecordingCache();

        await Invalidation(cache, DataScope.Shop(5))
            .Handle(new ShopCommand(), _ => Task.FromResult(Result.Success()), CancellationToken.None);

        Assert.Equal([CacheTags.ForTenant(5, Tag)], cache.RemovedTags);
    }

    [Theory]
    [InlineData(DataScopeKind.Platform)]
    [InlineData(DataScopeKind.None)]
    public async Task A_scope_with_no_shop_clears_nothing(DataScopeKind kind)
    {
        var cache = new RecordingCache();

        await Invalidation(cache, ScopeOf(kind))
            .Handle(new ShopCommand(), _ => Task.FromResult(Result.Success()), CancellationToken.None);

        Assert.Empty(cache.RemovedTags);
    }

    private static DataScope ScopeOf(DataScopeKind kind) =>
        kind is DataScopeKind.Platform ? DataScope.Platform : DataScope.None;

    private static CachingBehaviour<ShopQuery, Result<int>> Caching(RecordingCache cache, DataScope scope) =>
        new(cache, TestDataScope.Of(scope), NullLogger<CachingBehaviour<ShopQuery, Result<int>>>.Instance);

    private static CacheInvalidationBehaviour<ShopCommand, Result> Invalidation(
        RecordingCache cache,
        DataScope scope
    ) => new(cache, TestDataScope.Of(scope), NullLogger<CacheInvalidationBehaviour<ShopCommand, Result>>.Instance);
}
