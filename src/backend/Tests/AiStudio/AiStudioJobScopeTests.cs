using KuyumSmart.Application;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// A render belongs to the tenant that asked for it. Its Hangfire job reads that tenant off the job's row — the one
/// read that crosses tenants — and runs the whole render there: the job, its source, the charge and the refund, the new
/// variation and its analytics fact, each through the tenant filter set to that tenant.
/// </summary>
/// <remarks>
/// Each test runs the job as Hangfire does, through <see cref="AiStudioRenderJob"/>, on a container wired as the app's,
/// with a double for every vendor. Another tenant has a wallet of its own, which must come out as it went in.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class AiStudioJobScopeTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// An upscale of a variation the tenant has since deleted: rendered as before — the deleted source still lends its
    /// look — charged to the tenant's own wallet, delivered into the tenant's library.
    /// </summary>
    [RequiresDockerFact]
    public async Task Ai_job_runs_in_its_tenant()
    {
        var spy = new StatementSpy();
        var storage = new RecordingStorage();
        await using var services = Services(spy, storage);
        var tenant = await TenantWithCreditsAsync(5m);
        var other = await TenantWithCreditsAsync(5m);
        var source = await DeletedVariationAsync(tenant);
        var job = await JobAsync(
            tenant,
            new AiStudioJob
            {
                Kind = AiStudioJobKind.Upscale,
                SourceAssetId = source.Id,
                SourceImageKey = source.AssetKey,
                VariationCount = 1,
            }
        );

        spy.Clear();
        await RunAsync(services, job);

        await using (var read = fixture.CreateContext(DataScope.Tenant(tenant)))
        {
            Assert.Equal(
                AiStudioJobStatus.Completed,
                (await read.AiStudioJobs.AsNoTracking().SingleAsync(j => j.Id == job)).Status
            );
            var delivered = await read.AiStudioAssets.AsNoTracking().SingleAsync(a => a.JobId == job);
            Assert.Equal(("recipe-of-the-source", "topaz"), (delivered.RecipeJson, delivered.ModelId));
            Assert.True(await read.AiStudioAssetEvents.AnyAsync(e => e.AssetId == delivered.Id));
        }
        Assert.Equal(5m - AiStudioChannels.UpscaleCreditCost, await RemainingAsync(tenant));
        Assert.Equal(5m, await RemainingAsync(other));
        Assert.Equal([(tenant, job, 1)], storage.Uploaded);
        AssertLookupThenTenant(spy.Sent, tenant, ["AiStudioJobs", "AiStudioAssets", "CreditLots"]);
    }

    /// <summary>
    /// A render a worker died in the middle of, delivered again by Hangfire: failed as interrupted and its charge given
    /// back to the tenant's own wallet, in the tenant's scope like the render itself.
    /// </summary>
    [RequiresDockerFact]
    public async Task An_interrupted_ai_job_is_failed_and_refunded_in_its_tenant()
    {
        var spy = new StatementSpy();
        var storage = new RecordingStorage();
        await using var services = Services(spy, storage);
        var tenant = await TenantWithCreditsAsync(5m);
        var other = await TenantWithCreditsAsync(5m);
        var job = await JobAsync(
            tenant,
            new AiStudioJob
            {
                Status = AiStudioJobStatus.Rendering,
                SourceImageKey = "sources/1.webp",
                VariationCount = 1,
                CreditsCharged = 1m,
            }
        );
        await using (var charge = services.CreateAsyncScope())
            Assert.True(
                (
                    await ActivatorUtilities
                        .CreateInstance<CreditWalletService>(charge.ServiceProvider)
                        .ConsumeAsync(tenant, 1m, $"ai-studio-job:{job}")
                ).IsSuccess
            );
        Assert.Equal(4m, await RemainingAsync(tenant));

        spy.Clear();
        await RunAsync(services, job);

        await using (var read = fixture.CreateContext(DataScope.Tenant(tenant)))
        {
            var failed = await read.AiStudioJobs.AsNoTracking().SingleAsync(j => j.Id == job);
            Assert.Equal(
                (AiStudioJobStatus.Failed, AiStudioErrors.RenderInterrupted.Code),
                (failed.Status, failed.FailureCode)
            );
        }
        Assert.Equal(5m, await RemainingAsync(tenant));
        Assert.Equal(5m, await RemainingAsync(other));
        Assert.Equal([(tenant, job)], storage.Cleared);
        AssertLookupThenTenant(spy.Sent, tenant, ["AiStudioJobs", "CreditLots", "CreditTransactions"]);
    }

    /// <summary>
    /// A platform admin reading a tenant's balance: the wallet reads that tenant's lots in that tenant's scope, not the
    /// platform's across every tenant.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_wallet_reads_its_own_tenant_whoever_asks()
    {
        var spy = new StatementSpy();
        await using var services = Services(spy, new RecordingStorage());
        var tenant = await TenantWithCreditsAsync(3m);
        await TenantWithCreditsAsync(7m);

        spy.Clear();
        await using var platform = services.CreateAsyncScope();
        platform.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.Platform);
        var balance = await ActivatorUtilities
            .CreateInstance<CreditWalletService>(platform.ServiceProvider)
            .GetBalanceAsync(tenant);

        Assert.Equal(3m, balance.TotalCredits);
        TenantReads.AssertEveryReadFilteredTo(fixture, tenant, spy.Sent, ["CreditLots"]);
        TenantReads.AssertNoTenantWrittenByHand(spy.Sent);
    }

    /// <summary>
    /// The first statement is the job's one read past the filter, which finds its tenant; every one after it reads
    /// through the filter set to that tenant, and names no tenant by hand.
    /// </summary>
    private void AssertLookupThenTenant(IReadOnlyList<SentStatement> sent, int tenant, IReadOnlyCollection<string> read)
    {
        Assert.True(TenantReads.ReadsPastTheFilter(sent[0], "AiStudioJobs"), $"Not the job's lookup:\n{sent[0].Sql}");
        TenantReads.AssertEveryReadFilteredTo(fixture, tenant, sent.Skip(1), read);
        TenantReads.AssertNoTenantWrittenByHand(sent.Skip(1));
    }

    private static Task RunAsync(ServiceProvider services, int job) =>
        ActivatorUtilities
            .CreateInstance<AiStudioRenderJob>(services)
            .RunAsync(job, redelivered: false, CancellationToken.None);

    /// <summary>The render as the app wires it, on the fixture's database, with the spy on every context.</summary>
    private ServiceProvider Services(StatementSpy spy, RecordingStorage storage) =>
        FixtureServices.Create(
            fixture,
            services =>
            {
                services.AddApplication();
                services.AddSingleton<IInterceptor>(spy);
                services.AddScoped<IInterceptor>(p => new AuditableEntityInterceptor(
                    p.GetRequiredService<TimeProvider>(),
                    FakeCurrentUser.Anonymous()
                ));
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now));
                services.AddOptions<AiStudioOptions>();
                services.AddScoped<IAiImageProvider, Upscaler>();
                services.AddSingleton<ISceneComposer, NoComposer>();
                services.AddSingleton<ICreativeSetPlanner, NoPlanner>();
                services.AddSingleton<IAiStudioAssetService>(storage);
                services.AddScoped<IAiStudioCreditService, CreditWalletService>();
                services.AddScoped<AiStudioJobRunner>();
            }
        );

    private async Task<int> TenantWithCreditsAsync(decimal credits)
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        db.CreditLots.Add(
            CreditLot.Create(
                tenant,
                credits,
                Now.AddDays(-1),
                Now.AddDays(30),
                CreditSource.Purchase,
                new CreditLotSnapshot("Paket", 1m)
            )
        );
        await db.SaveChangesAsync();
        return tenant;
    }

    /// <summary>A finished variation of the tenant's, deleted from its library since.</summary>
    private async Task<AiStudioAsset> DeletedVariationAsync(int tenant)
    {
        var job = await JobAsync(
            tenant,
            new AiStudioJob
            {
                Status = AiStudioJobStatus.Completed,
                SourceImageKey = "sources/0.webp",
                VariationCount = 1,
            }
        );
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        var asset = new AiStudioAsset
        {
            JobId = job,
            AssetKey = $"ai/{tenant}/{job}/1.webp",
            VariationNumber = 1,
            RecipeJson = "recipe-of-the-source",
            CreativeDirectionKey = "auto",
            IsDeleted = true,
        };
        db.AiStudioAssets.Add(asset);
        await db.SaveChangesAsync();
        return asset;
    }

    private async Task<int> JobAsync(int tenant, AiStudioJob job)
    {
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        job.CreativeDirectionKey = "auto";
        db.AiStudioJobs.Add(job);
        await db.SaveChangesAsync();
        return job.Id;
    }

    private async Task<decimal> RemainingAsync(int tenant)
    {
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        return await db.CreditLots.SumAsync(l => l.RemainingCredits);
    }

    /// <summary>The upscaler: a few bytes back for any source, its model and what the vendor billed.</summary>
    private sealed class Upscaler : IAiImageProvider
    {
        public decimal? VendorCreditsUsed => 0.25m;

        public string UpscaleModelId => "topaz";

        public Task<Result<Stream>> UpscaleAsync(string imageUrl, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<Stream>(new MemoryStream([1, 2, 3])));

        public string EditModelFor(AiImageTier tier) => throw new NotSupportedException();

        public Task<Result<ProviderImageInput>> PrepareSourceAsync(
            string imageUrl,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<Result<Stream>>> GenerateVariationsAsync(
            IReadOnlyList<ProviderImageInput> imageInputs,
            IReadOnlyList<RenderSpec> specs,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }

    /// <summary>An upscale composes nothing.</summary>
    private sealed class NoComposer : ISceneComposer
    {
        public IReadOnlyList<RenderVariation> Compose(CreativeBrief brief) => throw new NotSupportedException();

        public RenderVariation ComposeEdit(EditBrief brief) => throw new NotSupportedException();
    }

    /// <summary>An upscale plans nothing.</summary>
    private sealed class NoPlanner : ICreativeSetPlanner
    {
        public Task<CreativeSetResult> PlanSetAsync(CreativeSetRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>The bucket: remembers what was put in and what was cleared, under whose tenant.</summary>
    private sealed class RecordingStorage : IAiStudioAssetService
    {
        public List<(int Tenant, int Job, int Variation)> Uploaded { get; } = [];

        public List<(int Tenant, int Job)> Cleared { get; } = [];

        public string GetExternalDownloadUrl(string key) => $"https://bucket/{key}";

        public Task<Result<string>> UploadVariationAsync(
            int tenantId,
            int jobId,
            int variationNumber,
            Stream webp,
            CancellationToken cancellationToken
        )
        {
            Uploaded.Add((tenantId, jobId, variationNumber));
            return Task.FromResult(Result.Success($"ai/{tenantId}/{jobId}/{variationNumber}.webp"));
        }

        public Task DeleteJobAssetsAsync(
            int tenantId,
            int jobId,
            int variationCount,
            CancellationToken cancellationToken
        )
        {
            Cleared.Add((tenantId, jobId));
            return Task.CompletedTask;
        }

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

        public string GetAssetUrl(string assetKey) => throw new NotSupportedException();

        public string? GetAssetUrlOrNull(string? assetKey) => throw new NotSupportedException();
    }
}
