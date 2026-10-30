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
/// The AI Studio reads a platform admin makes of one tenant's rows — a tenant's credit ledger, a variation put forward
/// for the gallery — and the same ledger as a tenant's own admin reads it.
/// </summary>
/// <remarks>
/// The tenant filter answers a platform scope with no tenant's rows, so a platform read that forgot to say
/// <c>AcrossTenants()</c> finds none of the named tenant's rows and its case goes red.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class AiStudioPlatformReadsTests(SqlServerFixture fixture)
{
    static AiStudioPlatformReadsTests() => TypeAdapterConfig.GlobalSettings.Scan(typeof(GetCreditLedgerQuery).Assembly);

    [RequiresDockerFact]
    public async Task A_platform_admin_reads_the_ledger_of_the_tenant_it_names()
    {
        var tenant = await TenantWithMovementAsync("ours");
        await TenantWithMovementAsync("theirs");

        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        var ledger = await new GetCreditLedgerQueryHandler(db, FakeCurrentUser.SuperAdmin()).Handle(
            new GetCreditLedgerQuery { TenantId = tenant },
            CancellationToken.None
        );

        Assert.Equal(["ours"], ledger.Value.Items.Select(t => t.Reference));
    }

    [RequiresDockerFact]
    public async Task A_tenant_admin_reads_its_own_ledger_whichever_it_names()
    {
        var tenant = await TenantWithMovementAsync("ours");
        var other = await TenantWithMovementAsync("theirs");

        var admin = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(admin);
        var ledger = await new GetCreditLedgerQueryHandler(db, admin).Handle(
            new GetCreditLedgerQuery { TenantId = other },
            CancellationToken.None
        );

        Assert.Equal(["ours"], ledger.Value.Items.Select(t => t.Reference));
    }

    /// <summary>
    /// The curator promotes a variation of a tenant that is not the showcase one: found across tenants, and refused for
    /// whose it is — not for being missing.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_platform_admin_finds_any_tenants_variation_to_promote()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var showcase = await TenantSeed.TenantAsync(fixture);
        var variation = await VariationAsync(tenant, deleted: false);

        var result = await PromoteAsync(variation, showcase);

        Assert.Equal(AiStudioInspirationErrors.NotShowcaseTenant(variation).Code, result.Error.Code);
    }

    /// <summary>A variation the tenant deleted is not there to promote, the showcase tenant's own included.</summary>
    [RequiresDockerFact]
    public async Task A_deleted_variation_is_not_found_to_promote()
    {
        var showcase = await TenantSeed.TenantAsync(fixture);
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

    /// <summary>A tenant of its own with one movement in its ledger, told apart by its reference.</summary>
    private async Task<int> TenantWithMovementAsync(string reference)
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        db.CreditTransactions.Add(
            CreditTransaction.Create(tenant, null, CreditTransactionType.PromoGrant, 3m, reference)
        );
        await db.SaveChangesAsync();
        return tenant;
    }

    private async Task<int> VariationAsync(int tenant, bool deleted)
    {
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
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
            AssetKey = $"ai/{tenant}/{job.Id}/1.webp",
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
