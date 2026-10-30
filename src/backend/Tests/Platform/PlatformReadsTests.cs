using KuyumSmart.Application.Admin.Dashboard;
using KuyumSmart.Application.AiStudio.Stats;
using KuyumSmart.Application.AiStudio.Studio.Download;
using KuyumSmart.Application.AiStudio.Studio.Library;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.DTOs;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Products.BulkDelete;
using KuyumSmart.Application.Products.BulkPermanentDelete;
using KuyumSmart.Application.Products.DeleteProduct;
using KuyumSmart.Application.Products.EmptyTrash;
using KuyumSmart.Application.Products.Export;
using KuyumSmart.Application.Products.GetById;
using KuyumSmart.Application.Products.GetDeletedProducts;
using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Application.Products.RestoreProduct;
using KuyumSmart.Application.Products.Search;
using KuyumSmart.Application.Reports.GetProfitReport;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Application.Reports.GetSoldItems;
using KuyumSmart.Application.Reports.GetTenantReport;
using KuyumSmart.Application.Stores.GetStoreById;
using KuyumSmart.Application.Stores.GetStores;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using Mapster;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Platform;

/// <summary>
/// The platform's reads of tenant data: a SuperAdmin standing in no tenant reads every tenant's rows, narrows to the
/// one a request names, and never sees a soft-deleted row a tenant would not see.
/// </summary>
/// <remarks>
/// <para><b>One test per request a platform admin sends.</b> Each seeds two tenants of its own and asks from the
/// platform scope: both tenants' rows come back, or the one tenant named, and a purged piece, a deleted store or a
/// deleted render stays out.</para>
///
/// <para><b>A net for every platform read.</b> The tenant filter is one equality and answers a platform scope with no
/// tenant's rows, so a handler that forgot to say <c>AcrossTenants()</c> reads nothing, and its test here goes
/// red.</para>
///
/// <para><b>Each test runs in one transaction it rolls back</b>, so nothing it seeds reaches the shared container's
/// other classes. The dates are in 2041 and the codes carry a token of the test's own, so a read the shared rows could
/// also answer is narrowed to this test's.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class PlatformReadsTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2041, 3, 15, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly SaleDay = new(2041, 3, 14);

    private static readonly DateTimeOffset SoldAt = new(2041, 3, 14, 10, 0, 0, TimeSpan.Zero);

    /// <summary>The product screens map through Mapster's global settings, which the app fills at startup.</summary>
    static PlatformReadsTests() => TypeAdapterConfig.GlobalSettings.Scan(typeof(GetProductsQuery).Assembly);

    // ── Reports ─────────────────────────────────────────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task TenantReport_covers_every_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        await run.PieceAsync(a, "A1");
        await run.PieceAsync(b, "B1");
        await run.PieceAsync(b, "B2", purged: true);

        var report = await new GetTenantReportQueryHandler(run.Db, new FixedTimeProvider(Now)).Handle(
            new GetTenantReportQuery(),
            CancellationToken.None
        );

        Assert.True(report.IsSuccess);
        var shelves = report.Value.StoreDistribution;
        var aShelf = Assert.Single(shelves, s => s.StoreId == a.Store.Id);
        var bShelf = Assert.Single(shelves, s => s.StoreId == b.Store.Id);
        Assert.Equal((1, a.Store.Name), (aShelf.ProductCount, aShelf.StoreName));
        // The purged piece is not stock.
        Assert.Equal((1, b.Store.Name), (bShelf.ProductCount, bShelf.StoreName));
    }

    [RequiresDockerFact]
    public async Task SalesReport_names_other_tenants_sellers()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        await run.SaleAsync(a, "A1");
        await run.SaleAsync(b, "B1");
        await run.LeaveAsync(b.Person);

        var report = await new GetSalesReportQueryHandler(
            run.Db,
            SeededGoldCoinCatalog.Over(run.Db),
            new FixedTimeProvider(Now)
        ).Handle(new GetSalesReportQuery(), CancellationToken.None);

        Assert.True(report.IsSuccess);
        Assert.Contains(report.Value.ByStore, s => s.Id == a.Store.Id && s.Label == a.Store.Name);
        Assert.Contains(report.Value.ByStore, s => s.Id == b.Store.Id && s.Label == b.Store.Name);
        var stays = Assert.Single(report.Value.BySeller, s => s.Id == a.Person.Id);
        var left = Assert.Single(report.Value.BySeller, s => s.Id == b.Person.Id);
        Assert.Equal((a.SellerName, false), (stays.Label, stays.IsDeleted));
        // The other tenant's seller has left: the flag is read among every tenant's people, the label stays the fiş's.
        Assert.Equal((b.SellerName, true), (left.Label, left.IsDeleted));
    }

    [RequiresDockerFact]
    public async Task SoldItems_lists_every_tenants_lines()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        await run.SaleAsync(a, "A1");
        await run.SaleAsync(b, "B1");
        await run.LeaveAsync(b.Person);

        var page = await new GetSoldItemsQueryHandler(
            run.Db,
            SeededGoldCoinCatalog.Over(run.Db),
            new FixedTimeProvider(Now)
        ).Handle(
            new GetSoldItemsQuery
            {
                From = SaleDay,
                To = SaleDay,
                PageSize = 50,
            },
            CancellationToken.None
        );

        Assert.True(page.IsSuccess);
        var aLine = Assert.Single(page.Value.Items, i => i.StoreId == a.Store.Id);
        var bLine = Assert.Single(page.Value.Items, i => i.StoreId == b.Store.Id);
        Assert.Equal((a.Store.Name, false), (aLine.StoreName, aLine.SellerIsDeleted));
        Assert.Equal((b.Store.Name, true), (bLine.StoreName, bLine.SellerIsDeleted));
    }

    [RequiresDockerFact]
    public async Task ProfitReport_covers_every_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        await run.SaleAsync(a, "A1");
        await run.SaleAsync(b, "B1");

        var report = await new GetProfitReportQueryHandler(
            run.Db,
            FakeCurrentUser.SuperAdmin(),
            new FixedTimeProvider(Now)
        ).Handle(new GetProfitReportQuery(SaleDay, SaleDay), CancellationToken.None);

        Assert.True(report.IsSuccess);
        foreach (var tenant in new[] { a, b })
        {
            var row = Assert.Single(report.Value.ByStore, r => r.Id == tenant.Store.Id);
            var earned = Assert.Single(row.Profits);
            Assert.Equal(
                (SettlementUnit.TRY, PlatformRun.Earned, 1),
                (earned.Unit, earned.Amount, earned.DocumentCount)
            );
        }
    }

    // ── Products ────────────────────────────────────────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task ProductExport_narrows_to_the_named_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aPiece = await run.PieceAsync(a, "A1");
        var bPiece = await run.PieceAsync(b, "B1");
        await run.PieceAsync(b, "B2", purged: true);

        var every = await ExportAsync(run, new GetProductsExportQuery { ProductCode = run.Token });
        var named = await ExportAsync(run, new GetProductsExportQuery { ProductCode = run.Token, TenantId = b.Id });

        Assert.Equal([aPiece.Code, bPiece.Code], every.Select(r => r.Code).Order());
        var only = Assert.Single(named);
        // The other tenant's person is named on the row, read among every tenant's people.
        Assert.Equal((bPiece.Code, b.PersonName), (only.Code, only.CreatedByFullName));
    }

    /// <summary>
    /// Closed to the platform: its one caller is the link dialog, a tenant's write the platform's library never offers.
    /// </summary>
    [RequiresDockerFact]
    public async Task ProductSearch_answers_only_inside_a_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aPiece = await run.PieceAsync(a, "A1");
        await run.PieceAsync(b, "B1");
        var handler = new SearchProductsQueryHandler(run.Db);

        var refused = await new TenantValidationBehaviour<SearchProductsQuery, Result<List<ProductSearchDto>>>(
            FakeCurrentUser.SuperAdmin()
        ).Handle(
            new SearchProductsQuery(run.Token),
            _ => handler.Handle(new SearchProductsQuery(run.Token), CancellationToken.None),
            CancellationToken.None
        );
        await using var tenant = await run.InTenantAsync(a);
        var found = await new SearchProductsQueryHandler(tenant).Handle(
            new SearchProductsQuery(run.Token),
            CancellationToken.None
        );

        Assert.Equal(TenantErrors.MissingContext, refused.Error);
        Assert.Equal([aPiece.Id], found.Value.Select(p => p.Id));
    }

    [RequiresDockerFact]
    public async Task ProductList_covers_every_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aPiece = await run.PieceAsync(a, "A1");
        var bPiece = await run.PieceAsync(b, "B1");
        await run.PieceAsync(b, "B2", state: ProductState.Deleted);
        await run.PieceAsync(b, "B3", purged: true);
        var handler = new GetProductsQueryHandler(
            run.Db,
            FakeCurrentUser.SuperAdmin(),
            Rates(),
            new PrefixUrlSigner(),
            new FakeLocalizer()
        );

        var every = await handler.Handle(
            new GetProductsQuery { ProductCode = run.Token, PageSize = 50 },
            CancellationToken.None
        );
        var named = await handler.Handle(
            new GetProductsQuery
            {
                ProductCode = run.Token,
                TenantId = a.Id,
                PageSize = 50,
            },
            CancellationToken.None
        );

        Assert.True(every.IsSuccess, every.IsFailure ? every.Error.Code : null);
        // The trashed and the purged pieces are not on the list.
        Assert.Equal([aPiece.Id, bPiece.Id], every.Value.Items.Select(p => p.Id).Order());
        Assert.Equal(b.PersonName, Assert.Single(every.Value.Items, p => p.Id == bPiece.Id).CreatedByFullName);
        Assert.Equal([aPiece.Id], named.Value.Items.Select(p => p.Id));
    }

    [RequiresDockerFact]
    public async Task ProductById_reads_another_tenants_piece_and_is_not_its_owner()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (_, b) = await run.TwoTenantsAsync();
        var (piece, fis) = await run.SaleAsync(b, "B1");
        var platform = new GetProductByIdQueryHandler(
            run.Db,
            FakeCurrentUser.SuperAdmin(),
            Rates(),
            new PrefixUrlSigner(),
            new FakeLocalizer()
        );

        var read = await platform.Handle(new GetProductByIdQuery(piece.Id), CancellationToken.None);
        await using var tenant = await run.InTenantAsync(b);
        var own = await new GetProductByIdQueryHandler(
            tenant,
            FakeCurrentUser.OnTenant(b.Id),
            Rates(),
            new PrefixUrlSigner(),
            new FakeLocalizer()
        ).Handle(new GetProductByIdQuery(piece.Id), CancellationToken.None);

        Assert.True(read.IsSuccess, read.IsFailure ? read.Error.Code : null);
        Assert.False(read.Value.IsOwner);
        // The fiş that holds it is the piece's own tenant's, read across tenants with it.
        Assert.Equal(fis.DocumentNo, read.Value.SoldOnDocument?.DocumentNo);
        Assert.True(own.Value.IsOwner);
    }

    [RequiresDockerFact]
    public async Task Trash_lists_every_tenants_bin()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aBinned = await run.PieceAsync(a, "A1", state: ProductState.Deleted);
        var bBinned = await run.PieceAsync(b, "B1", state: ProductState.Deleted);
        await run.PieceAsync(b, "B2", state: ProductState.Deleted, purged: true);
        await run.PieceAsync(b, "B3");
        var handler = new GetDeletedProductsQueryHandler(
            run.Db,
            new FixedTimeProvider(Now),
            new PrefixUrlSigner(),
            new FakeLocalizer()
        );

        var every = await handler.Handle(
            new GetDeletedProductsQuery { ProductCode = run.Token, PageSize = 50 },
            CancellationToken.None
        );
        var named = await handler.Handle(
            new GetDeletedProductsQuery
            {
                ProductCode = run.Token,
                TenantId = b.Id,
                PageSize = 50,
            },
            CancellationToken.None
        );

        // The purged piece has left the bin, and the piece on the shelf was never in it.
        Assert.Equal([aBinned.Id, bBinned.Id], every.Value.Items.Select(p => p.Id).Order());
        Assert.Equal([bBinned.Id], named.Value.Items.Select(p => p.Id));
    }

    [RequiresDockerFact]
    public async Task DeleteProduct_bins_another_tenants_piece()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (_, b) = await run.TwoTenantsAsync();
        var piece = await run.PieceAsync(b, "B1");
        var gone = await run.PieceAsync(b, "B2", purged: true);
        var handler = new DeleteProductCommandHandler(run.Db, new RecordingCache(), new FixedTimeProvider(Now));

        var binned = await handler.Handle(new DeleteProductCommand(piece.Id), CancellationToken.None);
        var purged = await handler.Handle(new DeleteProductCommand(gone.Id), CancellationToken.None);

        Assert.True(binned.IsSuccess, binned.IsFailure ? binned.Error.Code : null);
        Assert.Equal(ProductState.Deleted, (await run.ReadBackAsync(piece.Id)).State);
        Assert.Equal(ProductErrors.NotFound(gone.Id).Code, purged.Error.Code);
    }

    [RequiresDockerFact]
    public async Task BulkDelete_bins_pieces_of_every_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aPiece = await run.PieceAsync(a, "A1");
        var bPiece = await run.PieceAsync(b, "B1");
        var gone = await run.PieceAsync(b, "B2", purged: true);

        var result = await new BulkDeleteProductsCommandHandler(
            run.Db,
            new RecordingCache(),
            new FixedTimeProvider(Now)
        ).Handle(new BulkDeleteProductsCommand([aPiece.Id, bPiece.Id, gone.Id]), CancellationToken.None);

        Assert.Equal(2, result.Value.DeletedCount);
        Assert.Equal(ProductState.Deleted, (await run.ReadBackAsync(aPiece.Id)).State);
        Assert.Equal(ProductState.Deleted, (await run.ReadBackAsync(bPiece.Id)).State);
    }

    [RequiresDockerFact]
    public async Task Restore_brings_back_another_tenants_piece()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (_, b) = await run.TwoTenantsAsync();
        var binned = await run.PieceAsync(b, "B1", state: ProductState.Deleted);
        var gone = await run.PieceAsync(b, "B2", state: ProductState.Deleted, purged: true);
        var handler = new RestoreProductCommandHandler(run.Db, new RecordingCache(), new FixedTimeProvider(Now));

        var restored = await handler.Handle(new RestoreProductCommand(binned.Id), CancellationToken.None);
        var purged = await handler.Handle(new RestoreProductCommand(gone.Id), CancellationToken.None);

        Assert.True(restored.IsSuccess, restored.IsFailure ? restored.Error.Code : null);
        Assert.Equal(ProductState.Draft, (await run.ReadBackAsync(binned.Id)).State);
        Assert.Equal(ProductErrors.RestoreNotInTrash(gone.Id).Code, purged.Error.Code);
    }

    [RequiresDockerFact]
    public async Task PermanentDelete_purges_pieces_of_every_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aBinned = await run.PieceAsync(a, "A1", state: ProductState.Deleted);
        var bBinned = await run.PieceAsync(b, "B1", state: ProductState.Deleted);

        var result = await new BulkPermanentDeleteProductsCommandHandler(
            run.Db,
            new RecordingCache(),
            new NoImages()
        ).Handle(new BulkPermanentDeleteProductsCommand([aBinned.Id, bBinned.Id]), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal(2, result.Value.DeletedCount);
        Assert.True((await run.ReadBackAsync(aBinned.Id)).IsDeleted);
        Assert.True((await run.ReadBackAsync(bBinned.Id)).IsDeleted);
    }

    [RequiresDockerFact]
    public async Task EmptyTrash_purges_only_the_named_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aBinned = await run.PieceAsync(a, "A1", state: ProductState.Deleted);
        var bBinned = await run.PieceAsync(b, "B1", state: ProductState.Deleted);
        var cache = new RecordingCache();
        var handler = new EmptyTrashCommandHandler(run.Db, cache, new NoImages());

        var unnamed = await handler.Handle(new EmptyTrashCommand(), CancellationToken.None);
        var emptied = await handler.Handle(new EmptyTrashCommand(TenantId: a.Id), CancellationToken.None);

        Assert.Equal(ProductErrors.EmptyTrashRequiresTenantSelection, unnamed.Error);
        Assert.Equal(1, emptied.Value.DeletedCount);
        Assert.True((await run.ReadBackAsync(aBinned.Id)).IsDeleted);
        var spared = await run.ReadBackAsync(bBinned.Id);
        Assert.Equal((ProductState.Deleted, false), (spared.State, spared.IsDeleted));
        Assert.Contains(CacheTags.ForTenant(a.Id, CacheTags.TenantReport), cache.RemovedTags);
        Assert.DoesNotContain(CacheTags.ForTenant(b.Id, CacheTags.TenantReport), cache.RemovedTags);
    }

    /// <summary>A tenant's admin empties their own bin, whichever tenant the request names.</summary>
    [RequiresDockerFact]
    public async Task EmptyTrash_of_a_tenant_never_reaches_the_tenant_it_names()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aBinned = await run.PieceAsync(a, "A1", state: ProductState.Deleted);
        var bBinned = await run.PieceAsync(b, "B1", state: ProductState.Deleted);
        var cache = new RecordingCache();
        await using var tenant = await run.InTenantAsync(a);

        var emptied = await new EmptyTrashCommandHandler(tenant, cache, new NoImages()).Handle(
            new EmptyTrashCommand(TenantId: b.Id),
            CancellationToken.None
        );

        Assert.Equal(1, emptied.Value.DeletedCount);
        Assert.True((await run.ReadBackAsync(aBinned.Id)).IsDeleted);
        var spared = await run.ReadBackAsync(bBinned.Id);
        Assert.Equal((ProductState.Deleted, false), (spared.State, spared.IsDeleted));
        Assert.Equal(
            [CacheTags.ForTenant(a.Id, CacheTags.TenantReport), CacheTags.ForTenant(a.Id, CacheTags.SalesReport)],
            cache.RemovedTags
        );
    }

    // ── Stores ──────────────────────────────────────────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task Stores_lists_every_tenants_stores()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var closed = await run.StoreAsync(b, deleted: true);

        var stores = await new GetStoresQueryHandler(run.Db).Handle(new GetStoresQuery(), CancellationToken.None);

        Assert.Contains(stores.Value, s => s.Id == a.Store.Id && s.TenantId == a.Id);
        Assert.Contains(stores.Value, s => s.Id == b.Store.Id && s.TenantId == b.Id);
        Assert.DoesNotContain(stores.Value, s => s.Id == closed.Id);
    }

    [RequiresDockerFact]
    public async Task StoreById_finds_another_tenants_store()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (_, b) = await run.TwoTenantsAsync();
        var closed = await run.StoreAsync(b, deleted: true);
        var handler = new GetStoreByIdQueryHandler(run.Db);

        var found = await handler.Handle(new GetStoreByIdQuery(b.Store.Id), CancellationToken.None);
        var deleted = await handler.Handle(new GetStoreByIdQuery(closed.Id), CancellationToken.None);

        Assert.True(found.IsSuccess, found.IsFailure ? found.Error.Code : null);
        Assert.Equal((b.Store.Name, b.Id), (found.Value.Name, found.Value.TenantId));
        Assert.Equal(StoreErrors.NotFound(closed.Id).Code, deleted.Error.Code);
    }

    // ── AI Studio ───────────────────────────────────────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task AiLibrary_keeps_soft_deleted_variations_hidden()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var aRender = await run.RenderAsync(a);
        var bRender = await run.RenderAsync(b);
        await run.RenderAsync(a, deleted: true);
        var handler = new GetAiStudioLibraryQueryHandler(
            run.Db,
            new KeyedAssets(),
            new FakeLocalizer(),
            FakeCurrentUser.SuperAdmin()
        );

        var every = await handler.Handle(
            new GetAiStudioLibraryQuery { CreativeDirectionKey = run.Direction, PageSize = 50 },
            CancellationToken.None
        );
        var named = await handler.Handle(
            new GetAiStudioLibraryQuery
            {
                CreativeDirectionKey = run.Direction,
                TenantId = b.Id,
                PageSize = 50,
            },
            CancellationToken.None
        );

        Assert.True(every.IsSuccess, every.IsFailure ? every.Error.Code : null);
        Assert.Equal([aRender.Id, bRender.Id], every.Value.Items.Select(i => i.Id).Order());
        Assert.Equal(b.Name, Assert.Single(every.Value.Items, i => i.Id == bRender.Id).TenantName);
        Assert.Equal([bRender.Id], named.Value.Items.Select(i => i.Id));
    }

    [RequiresDockerFact]
    public async Task AiDownload_exports_another_tenants_asset_without_voting_for_it()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        var render = await run.RenderAsync(b);
        var gone = await run.RenderAsync(a, deleted: true);
        var votes = new RecordingPublisher();
        var handler = new DownloadAiStudioAssetQueryHandler(
            run.Db,
            new KeyedAssets(),
            new AiStudioAssetEventNotifier(votes, NullLogger<AiStudioAssetEventNotifier>.Instance),
            FakeCurrentUser.SuperAdmin()
        );

        var exported = await handler.Handle(new DownloadAiStudioAssetQuery(render.Id), CancellationToken.None);
        var deleted = await handler.Handle(new DownloadAiStudioAssetQuery(gone.Id), CancellationToken.None);

        Assert.True(exported.IsSuccess, exported.IsFailure ? exported.Error.Code : null);
        // The curator's download is not the tenant's like.
        Assert.Empty(votes.Published);
        Assert.Equal(AiStudioErrors.AssetNotFound(gone.Id).Code, deleted.Error.Code);
    }

    [RequiresDockerFact]
    public async Task AiLikeStats_count_every_tenants_renders()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        await run.RenderAsync(a);
        await run.RenderAsync(b);

        var rows = await new GetAiStudioLikeStatsQueryHandler(run.Db).Handle(
            new GetAiStudioLikeStatsQuery(StatsDimension.Direction, From: Now.AddDays(-2), To: Now),
            CancellationToken.None
        );

        var direction = Assert.Single(rows.Value, r => r.Value == run.Direction);
        Assert.Equal(2, direction.Produced);
    }

    // ── The platform's own figures ──────────────────────────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task Dashboard_counts_every_tenant()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        await run.PieceAsync(a, "A1");
        await run.PieceAsync(b, "B1");
        await run.PieceAsync(b, "B2", purged: true);
        await run.StoreAsync(b, deleted: true);
        await run.SubscribeAsync(a);
        await run.SubscribeAsync(b);
        // The newest two tenants on the platform, so the "recent tenants" card lists both.
        await run
            .Db.Tenants.Where(t => t.Id == a.Id || t.Id == b.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Created, Now));
        var stores = await run.Db.Stores.AcrossTenants().CountAsync();
        var products = await run.Db.Products.AcrossTenants().CountAsync();
        var subscriptions = await run.Db.Subscriptions.AcrossTenants().CountAsync();

        var figures = await new GetDashboardStatisticsQueryHandler(
            run.Db,
            new UserStatisticsService(run.Db),
            new FixedTimeProvider(Now),
            Options.Create(
                new SubscriptionOptions
                {
                    GracePeriodDays = 7,
                    SuspensionPeriodDays = 30,
                    DefaultTrialDays = 30,
                }
            )
        ).Handle(new GetDashboardStatisticsQuery(), CancellationToken.None);

        Assert.True(figures.IsSuccess, figures.IsFailure ? figures.Error.Code : null);
        var dto = figures.Value;
        Assert.True(subscriptions >= 2);
        Assert.Equal((stores, products), (dto.TotalStores, dto.TotalProducts));
        Assert.Equal(
            subscriptions,
            dto.ActiveSubscriptions + dto.OverdueSubscriptions + dto.SuspendedSubscriptions + dto.InactiveSubscriptions
        );
        // Each tenant's own stores and people, counted across tenants; the closed store is not one.
        var aRecent = Assert.Single(dto.RecentTenants, t => t.Id == a.Id);
        var bRecent = Assert.Single(dto.RecentTenants, t => t.Id == b.Id);
        Assert.Equal((1, 1), (aRecent.StoreCount, aRecent.UserCount));
        Assert.Equal((1, 1), (bRecent.StoreCount, bRecent.UserCount));
    }

    [RequiresDockerFact]
    public async Task UserNames_resolve_other_tenants_people_in_platform_only()
    {
        await using var run = await PlatformRun.StartAsync(fixture);
        var (a, b) = await run.TwoTenantsAsync();
        await run.LeaveAsync(b.Person);
        int?[] ids = [a.Person.Id, b.Person.Id];

        var names = await ((IApplicationDbContext)run.Db).Users.ResolveAsync(ids);
        var left = await ((IApplicationDbContext)run.Db).Users.DeletedIdsAsync(ids);
        await using var tenant = await run.InTenantAsync(a);
        var ownNames = await ((IApplicationDbContext)tenant).Users.ResolveAsync(ids);
        var ownLeft = await ((IApplicationDbContext)tenant).Users.DeletedIdsAsync(ids);

        Assert.Equal(new UserDisplay(a.PersonName, false), names.Get(a.Person.Id));
        Assert.Equal(new UserDisplay(b.PersonName, true), names.Get(b.Person.Id));
        Assert.Equal([b.Person.Id], left);
        // A tenant names its own people, and nobody else's.
        Assert.Null(ownNames.GetOrNull(b.Person.Id));
        Assert.Empty(ownLeft);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────────────────────

    private static async Task<List<ProductExportRow>> ExportAsync(PlatformRun run, GetProductsExportQuery query)
    {
        var sheet = new RecordingSheet();
        var result = await new GetProductsExportQueryHandler(
            run.Db,
            FakeCurrentUser.SuperAdmin(),
            Rates(),
            new FakeLocalizer(),
            sheet,
            sheet
        ).Handle(query, CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return [.. sheet.Rows.Cast<ProductExportRow>()];
    }

    /// <summary>A feed that quotes both metals and no currency pair: enough to price a piece in lira.</summary>
    private static StubExchangeRateService Rates() =>
        new(gramRate: 7_000m, silverGramRate: 60m, pairs: new Dictionary<CurrencyCode, (decimal, decimal)>());

    /// <summary>
    /// One test's seeding: a platform context in a transaction that is rolled back on dispose, and the token its codes
    /// and its render direction carry.
    /// </summary>
    private sealed class PlatformRun : IAsyncDisposable
    {
        /// <summary>What a sale here earns: a piece bought for ₺500, sold for ₺800.</summary>
        public const decimal Earned = 300m;

        private const decimal Cost = 500m;

        private const decimal Price = 800m;

        private readonly IDbContextTransaction _transaction;

        private PlatformRun(ApplicationDbContext db, IDbContextTransaction transaction)
        {
            Db = db;
            _transaction = transaction;
        }

        public ApplicationDbContext Db { get; }

        /// <summary>Seven characters every product code of the test starts with: a code is nine at most.</summary>
        public string Token { get; } = $"P{Guid.NewGuid():N}"[..7].ToUpperInvariant();

        /// <summary>The creative direction every render of the test is made in.</summary>
        public string Direction { get; } = $"platform-{Guid.NewGuid():N}";

        public static async Task<PlatformRun> StartAsync(SqlServerFixture fixture)
        {
            await EnsureTenantOneAsync(fixture);
            var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
            var transaction = await db.Database.BeginTransactionAsync();
            return new PlatformRun(db, transaction);
        }

        /// <summary>Two tenants, each with a store and a person in it.</summary>
        public async Task<(SeededTenant A, SeededTenant B)> TwoTenantsAsync() =>
            (await TenantAsync("A"), await TenantAsync("B"));

        /// <summary>A piece on <paramref name="tenant"/>'s shelf, entered by its person.</summary>
        /// <param name="suffix">Two characters after the token, so each piece's code is its own.</param>
        /// <param name="purged">Purged from the bin: soft-deleted, which no platform read but the sales' may see.</param>
        public async Task<Product> PieceAsync(
            SeededTenant tenant,
            string suffix,
            ProductState state = ProductState.Active,
            bool purged = false
        )
        {
            var piece = new Product
            {
                TenantId = tenant.Id,
                StoreId = tenant.Store.Id,
                CategoryId = (await CategoryAsync()).Id,
                Code = Token + suffix,
                State = state,
                TrashedAt = state == ProductState.Deleted ? Now.AddDays(-1) : null,
                IsDeleted = purged,
                Created = Now.AddDays(-5),
                CreatedBy = tenant.Person.Id,
                PricingMode = PricingMode.GramBased,
                MetalType = MetalType.Gold,
                Purity = Karat.Karat22,
                GrossWeight = 10m,
                NetWeight = 10m,
                Workmanship = 0.100m,
            };
            Db.Products.Add(piece);
            await Db.SaveChangesAsync();
            return piece;
        }

        /// <summary>
        /// A watch bought for ₺500 sold for ₺800 by <paramref name="tenant"/>'s person, on a completed fiş of the
        /// tenant's own drawer, the day before <see cref="Now"/>.
        /// </summary>
        public async Task<(Product Piece, SaleDocument Fis)> SaleAsync(SeededTenant tenant, string suffix)
        {
            var piece = new Product
            {
                TenantId = tenant.Id,
                StoreId = tenant.Store.Id,
                CategoryId = (await CategoryAsync()).Id,
                Code = Token + suffix,
                Created = Now.AddDays(-30),
                CreatedBy = tenant.Person.Id,
                PricingMode = PricingMode.FixedCost,
                FixedCostInfo = new FixedCostInfo(Cost, DisplayCurrency.TRY),
            };
            var drawer = Vault.OpenDrawer($"Kasa {suffix}", tenant.Store.Id);
            drawer.TenantId = tenant.Id;
            Db.Products.Add(piece);
            Db.Vaults.Add(drawer);
            await Db.SaveChangesAsync();

            SaleDocumentItem[] items =
            [
                SaleDocumentItem.ForFixedCostProduct(
                    piece,
                    Price,
                    DisplayCurrency.TRY,
                    new Dictionary<DisplayCurrency, decimal?>()
                ),
            ];
            var fis = SaleDocument.Complete(
                $"{Token}-{suffix}",
                tenant.Store.Id,
                drawer.Id,
                counterpartyId: null,
                DisplayCurrency.TRY,
                SaleKind.FixedCost,
                items,
                [FisLines.Taken(Price)],
                LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
                new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
                new SaleDocumentContext(SoldAt, tenant.Person.Id, tenant.SellerName),
                IdentificationStamps.Small
            );
            fis.TenantId = tenant.Id;
            piece.MarkSold(Price, DisplayCurrency.TRY, SoldAt, tenant.Person.Id, tenant.SellerName);
            Db.SaleDocuments.Add(fis);
            await Db.SaveChangesAsync();
            return (piece, fis);
        }

        /// <summary>A second store of <paramref name="tenant"/>'s, closed when <paramref name="deleted"/>.</summary>
        public async Task<Store> StoreAsync(SeededTenant tenant, bool deleted)
        {
            var store = new Store
            {
                TenantId = tenant.Id,
                Name = $"Kapanan {Token}",
                IsDeleted = deleted,
            };
            Db.Stores.Add(store);
            await Db.SaveChangesAsync();
            return store;
        }

        /// <summary>
        /// A variation of a render job of <paramref name="tenant"/>'s, made in <see cref="Direction"/>, and its
        /// "produced" fact — or a deleted one, with none.
        /// </summary>
        public async Task<AiStudioAsset> RenderAsync(SeededTenant tenant, bool deleted = false)
        {
            var job = new AiStudioJob
            {
                TenantId = tenant.Id,
                SourceImageKey = $"sources/{Guid.NewGuid():N}.webp",
                CreativeDirectionKey = Direction,
                Status = AiStudioJobStatus.Completed,
                VariationCount = 1,
            };
            Db.AiStudioJobs.Add(job);
            await Db.SaveChangesAsync();

            var asset = new AiStudioAsset
            {
                TenantId = tenant.Id,
                JobId = job.Id,
                AssetKey = $"variations/{Guid.NewGuid():N}.webp",
                VariationNumber = 1,
                CreativeDirectionKey = Direction,
                IsDeleted = deleted,
            };
            Db.AiStudioAssets.Add(asset);
            await Db.SaveChangesAsync();

            if (!deleted)
            {
                Db.AiStudioAssetEvents.Add(
                    new AiStudioAssetEvent
                    {
                        TenantId = tenant.Id,
                        AssetId = asset.Id,
                        JobId = job.Id,
                        EventType = AiStudioAssetEventType.Produced,
                        OccurredAt = Now.AddDays(-1),
                        CreativeDirectionKey = Direction,
                    }
                );
                await Db.SaveChangesAsync();
            }

            return asset;
        }

        /// <summary>A subscription of <paramref name="tenant"/>'s on a plan of its own.</summary>
        public async Task SubscribeAsync(SeededTenant tenant)
        {
            var plan = SubscriptionPlan.Create($"Plan {Guid.NewGuid():N}", TenantModules.Core, null);
            Db.SubscriptionPlans.Add(plan);
            await Db.SaveChangesAsync();

            Db.Subscriptions.Add(
                Subscription.Create(tenant.Id, plan, BillingCycle.Monthly, DateOnly.FromDateTime(Now.UtcDateTime), 2)
            );
            await Db.SaveChangesAsync();
        }

        /// <summary>The person's account is deleted: they have left the tenant.</summary>
        public async Task LeaveAsync(ApplicationUser person)
        {
            person.IsDeleted = true;
            await Db.SaveChangesAsync();
        }

        /// <summary>A piece as it now stands, whatever the handler did to it: binned, restored or purged.</summary>
        public Task<Product> ReadBackAsync(int id) =>
            Db.Products.AcrossTenants().WithDeleted().AsNoTracking().SingleAsync(p => p.Id == id);

        /// <summary>
        /// A context in <paramref name="tenant"/>'s scope on this run's connection and transaction, so it sees what the
        /// run seeded and nothing is held open against it.
        /// </summary>
        /// <remarks>
        /// It saves as the app does: new rows stamped with the tenant, and a removed piece soft-deleted rather than
        /// gone.
        /// </remarks>
        public async Task<ApplicationDbContext> InTenantAsync(SeededTenant tenant)
        {
            var scope = TestDataScope.Of(DataScope.Tenant(tenant.Id));
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(Db.Database.GetDbConnection())
                .AddInterceptors(
                    new TenantEntityInterceptor(scope),
                    new SoftDeleteInterceptor(TimeProvider.System, FakeCurrentUser.OnTenant(tenant.Id))
                )
                .Options;
            var context = new ApplicationDbContext(options, scope);
            await context.Database.UseTransactionAsync(_transaction.GetDbTransaction());
            return context;
        }

        public async ValueTask DisposeAsync()
        {
            await _transaction.DisposeAsync();
            await Db.DisposeAsync();
        }

        /// <summary>
        /// The container's first tenant, committed before any of this class's own: the classes that seed through the
        /// default session stand in tenant 1, and make it only when no tenant exists at all.
        /// </summary>
        /// <remarks>
        /// A rolled-back insert still spends the identity value it took. Run first on a fresh container, this class
        /// would leave the table empty and the next id past 1, and every one of those classes would then seed a store
        /// for a tenant that is not there.
        /// </remarks>
        private static async Task EnsureTenantOneAsync(SqlServerFixture fixture)
        {
            await using var db = fixture.CreateContext();
            if (await db.Tenants.AnyAsync())
                return;

            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        private async Task<SeededTenant> TenantAsync(string letter)
        {
            var tenant = new Tenant { Name = $"Platform {letter} {Token}" };
            Db.Tenants.Add(tenant);
            await Db.SaveChangesAsync();

            var store = new Store { TenantId = tenant.Id, Name = $"Vitrin {letter} {Token}" };
            var login = $"u{Guid.NewGuid():N}"[..16];
            var person = new ApplicationUser
            {
                UserName = login,
                NormalizedUserName = login.ToUpperInvariant(),
                Email = $"{login}@example.com",
                NormalizedEmail = $"{login}@EXAMPLE.COM".ToUpperInvariant(),
                FirstName = "Satıcı",
                LastName = $"{letter} {Token}",
                TenantId = tenant.Id,
            };
            Db.Stores.Add(store);
            Db.Users.Add(person);
            await Db.SaveChangesAsync();

            return new SeededTenant(tenant.Id, tenant.Name, store, person);
        }

        /// <summary>Categories are the platform's: any one there is will do, and one is made only when there are none.</summary>
        private async Task<Category> CategoryAsync()
        {
            var category = await Db.Categories.FirstOrDefaultAsync();
            if (category is not null)
                return category;

            category = new Category { Code = "PLT", Name = "Platform" };
            Db.Categories.Add(category);
            await Db.SaveChangesAsync();
            return category;
        }
    }

    /// <summary>A tenant of a test's: its row, its store, and the one person who works there.</summary>
    private sealed record SeededTenant(int Id, string Name, Store Store, ApplicationUser Person)
    {
        /// <summary>How the person's name reads on a screen.</summary>
        public string PersonName => $"{Person.FirstName} {Person.LastName}";

        /// <summary>The name a fiş of theirs carries: the snapshot taken at the sale, not the account's.</summary>
        public string SellerName => $"Kasada {Person.LastName}";
    }

    /// <summary>A spreadsheet that keeps the rows it was handed rather than writing them.</summary>
    private sealed class RecordingSheet : IExportBuilder
    {
        public List<object> Rows { get; } = [];

        public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
        {
            Rows.AddRange(rows.Cast<object>());
            return [];
        }
    }

    /// <summary>Asset storage that names every key and hands back a few bytes for any download.</summary>
    private sealed class KeyedAssets : IAiStudioAssetService
    {
        public string GetAssetUrl(string assetKey) => $"url:{assetKey}";

        public string? GetAssetUrlOrNull(string? assetKey) => string.IsNullOrEmpty(assetKey) ? null : $"url:{assetKey}";

        public Task<Result<Stream>> ExportForDownloadAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<Stream>(new MemoryStream([1, 2, 3])));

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

        public Task<Result> DeleteAsync(string key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteJobAssetsAsync(
            int tenantId,
            int jobId,
            int variationCount,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public string GetExternalDownloadUrl(string key) => throw new NotSupportedException();
    }

    /// <summary>A bus that keeps what was published to it, for the analytics a download may or may not write.</summary>
    private sealed class RecordingPublisher : IPublisher
    {
        public List<object> Published { get; } = [];

        public Task Publish(object notification, CancellationToken cancellationToken = default)
        {
            Published.Add(notification);
            return Task.CompletedTask;
        }

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification
        {
            Published.Add(notification);
            return Task.CompletedTask;
        }
    }

    /// <summary>Image storage with nothing in it: the pieces purged here have no photographs.</summary>
    private sealed class NoImages : IProductImageService
    {
        public Task<Result<string>> UploadProductImageAsync(
            int tenantId,
            int productId,
            Stream imageStream,
            string fileName,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task DeleteProductImagesAsync(List<string> imageKeys, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public string SourceObjectKey(string imageKey) => throw new NotSupportedException();
    }
}
