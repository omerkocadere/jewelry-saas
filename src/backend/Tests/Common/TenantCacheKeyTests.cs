using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The caching pipeline names a tenant-scoped entry, and the tags a command clears, by the data scope's tenant — the
/// tenant whose rows the handler read, which is not always the session's: a TV's board runs in the TV's tenant, and a
/// runner scope in the tenant it was opened for. A scope with no tenant caches nothing and clears nothing.
/// </summary>
public class TenantCacheKeyTests
{
    private const string Tag = "board";

    /// <summary>A tenant-scoped query that caches under one tag.</summary>
    private sealed record TenantQuery : IQuery<int>, ICacheableQuery, ITenantScoped
    {
        IReadOnlyCollection<string>? ICacheableQuery.Tags => [Tag];
    }

    /// <summary>A tenant-scoped command that clears that tag.</summary>
    private sealed record TenantCommand : ICommand, ICacheInvalidating, ITenantScoped
    {
        public IReadOnlyCollection<string> InvalidationTags => [Tag];
    }

    [Fact]
    public async Task A_cached_query_is_keyed_and_tagged_by_the_scopes_tenant()
    {
        var cache = new RecordingCache();

        var answer = await Caching(cache, DataScope.Tenant(5))
            .Handle(new TenantQuery(), _ => Task.FromResult(Result.Success(42)), CancellationToken.None);

        Assert.Equal(42, answer.Value);
        var write = Assert.Single(cache.Writes);
        Assert.Equal(CacheTags.ForTenant(5, nameof(TenantQuery)), write.Key);
        Assert.Equal([CacheTags.All, CacheTags.ForTenant(5, Tag)], write.Tags);
    }

    [Theory]
    [InlineData(DataScopeKind.Platform)]
    [InlineData(DataScopeKind.None)]
    public async Task A_scope_with_no_tenant_caches_nothing(DataScopeKind kind)
    {
        var cache = new RecordingCache();
        var ran = 0;

        for (var i = 0; i < 2; i++)
        {
            await Caching(cache, ScopeOf(kind))
                .Handle(
                    new TenantQuery(),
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
    public async Task A_command_clears_the_scopes_tenants_tags()
    {
        var cache = new RecordingCache();

        await Invalidation(cache, DataScope.Tenant(5))
            .Handle(new TenantCommand(), _ => Task.FromResult(Result.Success()), CancellationToken.None);

        Assert.Equal([CacheTags.ForTenant(5, Tag)], cache.RemovedTags);
    }

    [Theory]
    [InlineData(DataScopeKind.Platform)]
    [InlineData(DataScopeKind.None)]
    public async Task A_scope_with_no_tenant_clears_nothing(DataScopeKind kind)
    {
        var cache = new RecordingCache();

        await Invalidation(cache, ScopeOf(kind))
            .Handle(new TenantCommand(), _ => Task.FromResult(Result.Success()), CancellationToken.None);

        Assert.Empty(cache.RemovedTags);
    }

    private static DataScope ScopeOf(DataScopeKind kind) =>
        kind is DataScopeKind.Platform ? DataScope.Platform : DataScope.None;

    private static CachingBehaviour<TenantQuery, Result<int>> Caching(RecordingCache cache, DataScope scope) =>
        new(cache, TestDataScope.Of(scope), NullLogger<CachingBehaviour<TenantQuery, Result<int>>>.Instance);

    private static CacheInvalidationBehaviour<TenantCommand, Result> Invalidation(
        RecordingCache cache,
        DataScope scope
    ) => new(cache, TestDataScope.Of(scope), NullLogger<CacheInvalidationBehaviour<TenantCommand, Result>>.Instance);
}
