using KuyumSmart.Application.AiStudio.Credits.GetLedger;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Promote;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;
using Mapster;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The AI Studio reads a platform admin makes of one shop's rows — a shop's credit ledger, a variation put forward for
/// the gallery — and the same ledger as a shop's own admin reads it.
/// </summary>
/// <remarks>
/// Under the tenant filter as it stands a platform scope still reads every shop, so the platform cases pass whether or
/// not the read says so; once the filter answers a platform scope with nothing, a read that leans on the old reading
/// finds none of the named shop's rows.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class AiStudioPlatformReadsTests(SqlServerFixture fixture)
{
    static AiStudioPlatformReadsTests() => TypeAdapterConfig.GlobalSettings.Scan(typeof(GetCreditLedgerQuery).Assembly);

    [RequiresDockerFact]
    public async Task A_platform_admin_reads_the_ledger_of_the_shop_it_names()
    {
        var shop = await ShopWithMovementAsync("ours");
        await ShopWithMovementAsync("theirs");

        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        var ledger = await new GetCreditLedgerQueryHandler(db, FakeCurrentUser.SuperAdmin()).Handle(
            new GetCreditLedgerQuery { TenantId = shop },
            CancellationToken.None
        );

        Assert.Equal(["ours"], ledger.Value.Items.Select(t => t.Reference));
    }

    [RequiresDockerFact]
    public async Task A_shop_admin_reads_its_own_ledger_whichever_it_names()
    {
        var shop = await ShopWithMovementAsync("ours");
        var other = await ShopWithMovementAsync("theirs");

        var admin = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(admin);
        var ledger = await new GetCreditLedgerQueryHandler(db, admin).Handle(
            new GetCreditLedgerQuery { TenantId = other },
            CancellationToken.None
        );

        Assert.Equal(["ours"], ledger.Value.Items.Select(t => t.Reference));
    }

    /// <summary>
    /// The curator promotes a variation of a shop that is not the showcase one: found across shops, and refused for
    /// whose it is — not for being missing.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_platform_admin_finds_any_shops_variation_to_promote()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var showcase = await ShopSeed.ShopAsync(fixture);
        var variation = await VariationAsync(shop, deleted: false);

        var result = await PromoteAsync(variation, showcase);

        Assert.Equal(AiStudioInspirationErrors.NotShowcaseTenant(variation).Code, result.Error.Code);
    }

    /// <summary>A variation the shop deleted is not there to promote, the showcase shop's own included.</summary>
    [RequiresDockerFact]
    public async Task A_deleted_variation_is_not_found_to_promote()
    {
        var showcase = await ShopSeed.ShopAsync(fixture);
        var variation = await VariationAsync(showcase, deleted: true);

        var result = await PromoteAsync(variation, showcase);

        Assert.Equal(AiStudioErrors.AssetNotFound(variation).Code, result.Error.Code);
    }

    private async Task<Result<int>> PromoteAsync(int variation, int showcase)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        return await new PromoteAssetToInspirationCommandHandler(
            db,
            new NoCopies(),
            Options.Create(new AiStudioInspirationOptions { ShowcaseTenantId = showcase })
        ).Handle(new PromoteAssetToInspirationCommand(variation), CancellationToken.None);
    }

    /// <summary>A shop of its own with one movement in its ledger, told apart by its reference.</summary>
    private async Task<int> ShopWithMovementAsync(string reference)
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        db.CreditTransactions.Add(
            CreditTransaction.Create(shop, null, CreditTransactionType.PromoGrant, 3m, reference)
        );
        await db.SaveChangesAsync();
        return shop;
    }

    private async Task<int> VariationAsync(int shop, bool deleted)
    {
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        var job = new AiStudioJob
        {
            Status = AiStudioJobStatus.Completed,
            SourceImageKey = "sources/1.webp",
            CreativeDirectionKey = "auto",
            VariationCount = 1,
        };
        db.AiStudioJobs.Add(job);
        await db.SaveChangesAsync();
        var asset = new AiStudioAsset
        {
            JobId = job.Id,
            AssetKey = $"ai/{shop}/{job.Id}/1.webp",
            VariationNumber = 1,
            CreativeDirectionKey = "auto",
            IsDeleted = deleted,
        };
        db.AiStudioAssets.Add(asset);
        await db.SaveChangesAsync();
        return asset.Id;
    }

    /// <summary>The refusals come before any copy is made.</summary>
    private sealed class NoCopies : IAiStudioAssetService
    {
        public Task<Result<string>> UploadSourceAsync(
            int tenantId,
            int jobId,
            Stream source,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<string>> CopySourceAsync(
            int tenantId,
            int jobId,
            string fromObjectKey,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<string>> CopyToInspirationAsync(string fromAssetKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<string>> UploadVariationAsync(
            int tenantId,
            int jobId,
            int variationNumber,
            Stream webp,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<string>> UploadDirectionCoverAsync(
            string directionKey,
            Stream source,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<Result<Stream>> FetchAsync(string key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<Stream>> ExportForDownloadAsync(string key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> DeleteAsync(string key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteJobAssetsAsync(
            int tenantId,
            int jobId,
            int variationCount,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public string GetAssetUrl(string assetKey) => throw new NotSupportedException();

        public string? GetAssetUrlOrNull(string? assetKey) => throw new NotSupportedException();

        public string GetExternalDownloadUrl(string key) => throw new NotSupportedException();
    }
}
