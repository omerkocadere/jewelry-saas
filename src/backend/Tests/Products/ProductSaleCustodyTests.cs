using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.MarkAsAvailable;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// Which door hands a sold piece back, and which one refuses to.
/// </summary>
/// <remarks>
/// <para><b>A sold piece is in one of two custodies.</b> It went out <i>loose</i> — the quick sale on
/// the product screen, where the product row is the entire record — or it went out <i>on a fiş</i>,
/// where the drawer movement and the customer's ledger are the record and the product row is a
/// summary of it. "Müsait Yap" is the undo for the first. The second's undo is cancelling the fiş,
/// which also brings the money back.</para>
///
/// <para><b>What this pins.</b> Both doors ask only <c>State == Sold</c>, so the product screen's
/// revert reached straight past a completed fiş: the ring went back on the shelf, the fiş stayed
/// completed, and the drawer went on holding money for a piece the shop was about to sell again. The
/// refusal below is the whole fix, and the cancelled-fiş case is the half that would quietly invert
/// it — a voided document holds nothing, and a piece whose fiş was voided must still be revertible.
/// </para>
///
/// <para>Against a real server because the question is a query: which <i>completed</i> document
/// carries this product. No in-memory provider proves that predicate composes with the tenant filter
/// the documents are read through.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class ProductSaleCustodyTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    private const string FisNo = "2026-00042";

    [RequiresDockerFact]
    public async Task APieceHeldByACompletedFis_IsNotHandedBackFromTheProductScreen()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await HandBackAsync(productId);

        Assert.True(result.IsFailure);
        Assert.Equal("Product.MarkAsAvailable.HeldBySaleDocument", result.Error.Code);
    }

    /// <summary>The refusal names the fiş, because "no" without a next step leaves the seller stuck.</summary>
    [RequiresDockerFact]
    public async Task TheRefusalNamesTheFisToCancel()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await HandBackAsync(productId);

        Assert.Contains(FisNo, result.Error.MessageArgs ?? []);
    }

    [RequiresDockerFact]
    public async Task APieceSoldLoose_GoesBackOnTheShelf()
    {
        var productId = await SeedAsync(onNoFis: true);

        var result = await HandBackAsync(productId);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProductState.Active, await StateOfAsync(productId));
    }

    /// <summary>
    /// A voided fiş holds nothing.
    /// </summary>
    /// <remarks>
    /// Cancelling already put the piece back on the shelf; selling it loose afterwards is an ordinary
    /// quick sale, and the document it once rode on must not go on refusing the revert forever.
    /// </remarks>
    [RequiresDockerFact]
    public async Task ACancelledFisHoldsNothing()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Cancelled);

        var result = await HandBackAsync(productId);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProductState.Active, await StateOfAsync(productId));
    }

    /// <summary>
    /// The detail and scan screens read custody off the same query the refusal does.
    /// </summary>
    /// <remarks>
    /// Pinned so the two cannot drift apart — one of them forgetting the cancelled clause is the
    /// failure this file exists to prevent.
    /// </remarks>
    [RequiresDockerFact]
    public async Task TheScreensAreToldWhichFisHoldsThePiece()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var dto = await SaleFactsAsync(productId);

        Assert.Equal(FisNo, dto.SoldOnDocument?.DocumentNo);
    }

    [RequiresDockerFact]
    public async Task TheScreensAreToldNothingOfACancelledFis()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Cancelled);

        var dto = await SaleFactsAsync(productId);

        Assert.Null(dto.SoldOnDocument);
    }

    [RequiresDockerFact]
    public async Task APieceSoldLooseIsOnNoFisAtAll()
    {
        var productId = await SeedAsync(onNoFis: true);

        var dto = await SaleFactsAsync(productId);

        Assert.Null(dto.SoldOnDocument);
    }

    /// <summary>
    /// Custody for every role: a document number cannot be turned back into a cost, and the seller
    /// who may press "Müsait Yap" is exactly who has to be told the piece is handed back by the fiş.
    /// </summary>
    private async Task<ProductDto> SaleFactsAsync(int productId)
    {
        await using var db = fixture.CreateContext();

        var dto = new ProductDto { Id = productId, State = ProductState.Sold };

        await db.FillSaleAsync(dto, CancellationToken.None);

        return dto;
    }

    /// <summary>
    /// The seller meets the refusal too — it is a rule about the piece, not about the rank.
    /// </summary>
    /// <remarks>
    /// The endpoint is <c>AnyTenantRole</c>, so the counter reaches this command as readily as the
    /// owner does. A guard written against the owner alone would leave the hole open for the role
    /// that stands at the till all day.
    /// </remarks>
    [RequiresDockerFact]
    public async Task TheSellerIsRefusedTheSameWay()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await HandBackAsync(productId, Seller.OfTheStoreHolding(await StoreOfAsync(productId)));

        Assert.Equal("Product.MarkAsAvailable.HeldBySaleDocument", result.Error.Code);
    }

    /// <summary>
    /// A seller from another store is turned away before the fiş is ever named.
    /// </summary>
    /// <remarks>
    /// Order, not accident: the store check runs first, so someone with no business touching the
    /// piece learns nothing about which document holds it. A guard inserted above that check would
    /// hand a stranger a document number.
    /// </remarks>
    [RequiresDockerFact]
    public async Task AStrangerToTheStoreIsNotToldWhichFisHoldsIt()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await HandBackAsync(productId, Seller.OfTheStoreHolding(storeId: -1));

        Assert.Equal(ProductErrors.StoreForbidden.Code, result.Error.Code);
    }

    private async Task<int> StoreOfAsync(int productId)
    {
        await using var db = fixture.CreateContext();

        return await db.Products.Where(p => p.Id == productId).Select(p => p.StoreId).SingleAsync();
    }

    private async Task<Result> HandBackAsync(int productId, ICurrentUser? asUser = null)
    {
        await using var db = fixture.CreateContext();

        var handler = new MarkAsAvailableCommandHandler(db, asUser ?? new FakeCurrentUser());

        return await handler.Handle(new MarkAsAvailableCommand(productId), CancellationToken.None);
    }

    /// <summary>A StoreStaff on <see cref="Tenant"/>, assigned to one store.</summary>
    private sealed class Seller : ICurrentUser
    {
        public static Seller OfTheStoreHolding(int storeId) => new() { StoreId = storeId };

        public int? StoreId { get; private init; }
        public int? UserId => 2;
        public string? UserName => "tezgah";
        public string? Email => "tezgah@example.com";
        public string? FirstName => "Tezgah";
        public string? LastName => "Personeli";
        public string? PhoneNumber => null;
        public IEnumerable<string> Roles => ["StoreStaff"];
        public bool IsAuthenticated => true;
        public bool IsTenantAdmin => false;
        public bool IsSuperAdmin => false;
        public bool IsStoreStaff => true;
        public bool IsStockOfficer => false;
        public int? TenantId => Tenant;
        public int? ImpersonatorId => null;
    }

    private async Task<ProductState> StateOfAsync(int productId)
    {
        await using var db = fixture.CreateContext();

        return await db.Products.Where(p => p.Id == productId).Select(p => p.State).SingleAsync();
    }

    /// <summary>
    /// One shop, one sold ring, and — unless <paramref name="onNoFis"/> — one fiş carrying it.
    /// </summary>
    private async Task<int> SeedAsync(SaleDocumentStatus status = default, bool onNoFis = false)
    {
        await using var db = fixture.CreateContext();

        // Each test owns the tables it reads: a document left behind by a neighbour would be a fiş
        // this shop never wrote, and which document holds the piece is the entire question here.
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        // The tenant outlives the tables above it, and has to exist at all: `Stores` carries a real
        // foreign key to it.
        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        db.Vaults.Add(vault);

        var product = new Product
        {
            TenantId = Tenant,
            StoreId = store.Id,
            CategoryId = category.Id,
            Code = "YZK-0001",
            MetalType = MetalType.Gold,
            Purity = Karat.Karat22,
            GrossWeight = 5.20m,
            NetWeight = 5.20m,
        };
        product.MarkSold(42_000m, DisplayCurrency.TRY, Now, sellerId: null, sellerFullName: "Test User");
        db.Products.Add(product);
        await db.SaveChangesAsync();

        if (onNoFis)
            return product.Id;

        var fis = SaleDocument.Complete(
            FisNo,
            store.Id,
            vault.Id,
            customerId: null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            new SaleTotals(42_000m, 42_000m, 4.626m, 0m),
            [SaleDocumentItem.ForProduct(product, 42_000m, 4.626m, LegValuation.Unvalued)],
            [],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(null, null, null, CurrentAccountFineValue: 0m),
            new SaleDocumentContext(Now, null, "Test User")
        );
        fis.TenantId = Tenant;

        if (status == SaleDocumentStatus.Cancelled)
            fis.Cancel(Now, null, "Test User");

        db.SaleDocuments.Add(fis);
        await db.SaveChangesAsync();

        return product.Id;
    }
}
