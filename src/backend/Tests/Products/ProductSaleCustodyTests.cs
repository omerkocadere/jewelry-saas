using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.MarkAsAvailable;
using KuyumSmart.Application.Products.UpdateProduct;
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
/// <para><b>What this pins.</b> Both doors asked only <c>State == Sold</c>, so the product screen's
/// revert reached straight past a completed fiş: the ring went back on the shelf, the fiş stayed
/// completed, and the drawer went on holding money for a piece the shop was about to sell again. The
/// refusal below is the whole fix, and the cancelled-fiş case is the half that would quietly invert
/// it — a voided document holds nothing, and a piece whose fiş was voided must still be revertible.
/// </para>
///
/// <para><b>Two doors un-sell a piece, and the second one was missed.</b> "Müsait Yap" is the obvious
/// one; the edit form's state dropdown is the other, and it cleared the sale stamp with nothing asked.
/// Both now read <c>ProductSaleLookup.CustodyRefusalAsync</c>, so each case below is asserted at both
/// — a rule enforced at one door and not the other is a rule about the screen, and the shelf a seller
/// trusts does not care which screen was open.</para>
///
/// <para><b>And the second thing a sale keeps hold of: the piece's register.</b> Both seals — the
/// row's <c>SoldFineValue</c> and the fiş leg's <c>FineValue</c> — are bare has figures whose register
/// is read live off <c>Product.MetalType</c>, so a sold piece's metal and pricing mode may not move
/// under them (<c>SoldPieceValuationLock</c>). That refusal comes out of the same handler, on the same
/// card, and is asserted here for the same reason the custody one is: through the whole command, so
/// the pin covers the call site and not just the rule.</para>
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

    /// <summary>The one code both doors return, so one wording covers one rule.</summary>
    private const string HeldByAFis = "Product.SaleCustody.HeldBySaleDocument";

    /// <summary>The refusal a sold piece earns for the two fields its sale owns.</summary>
    private const string SealedBasis = "Product.SaleCustody.SealedValuationBasis";

    [RequiresDockerFact]
    public async Task APieceHeldByACompletedFis_IsNotHandedBackFromTheProductScreen()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await HandBackAsync(productId);

        Assert.True(result.IsFailure);
        Assert.Equal(HeldByAFis, result.Error.Code);
    }

    // ── The edit form's state dropdown, the other door that un-sells a piece ───

    [RequiresDockerFact]
    public async Task APieceHeldByACompletedFis_IsNotUnsoldByEditingTheCard()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await SaveAsAsync(productId, ProductState.Active);

        Assert.True(result.IsFailure);
        Assert.Equal(HeldByAFis, result.Error.Code);
        // Refused before any write: the piece is still sold and still carries its stamp.
        Assert.Equal(ProductState.Sold, await StateOfAsync(productId));
    }

    /// <summary>The refusal names the fiş at this door too, because the next step is the same one.</summary>
    [RequiresDockerFact]
    public async Task TheEditFormsRefusalAlsoNamesTheFisToCancel()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await SaveAsAsync(productId, ProductState.Active);

        Assert.Contains(FisNo, result.Error.MessageArgs ?? []);
    }

    /// <summary>
    /// Archiving a piece a fiş holds is the same un-sell, so it is refused the same way.
    /// </summary>
    /// <remarks>
    /// The form offers four states and only one of them is <c>Sold</c>; a guard written against
    /// <c>Active</c> alone would leave the hole open behind the dropdown's other two entries.
    /// </remarks>
    [RequiresDockerFact]
    public async Task ArchivingAPieceAFisHolds_IsTheSameRefusal()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await SaveAsAsync(productId, ProductState.Archived);

        Assert.Equal(HeldByAFis, result.Error.Code);
    }

    /// <summary>
    /// Editing a piece a fiş holds is fine — as long as the edit leaves it sold.
    /// </summary>
    /// <remarks>
    /// The guard asks its question only on the transition that needs it, so correcting a sold piece's
    /// name or its sale price costs no query and is refused nothing. A guard on every save would have
    /// made the fiş number the price of renaming a ring.
    /// </remarks>
    [RequiresDockerFact]
    public async Task AnEditThatLeavesThePieceSold_IsNotRefused()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Completed);

        var result = await SaveAsAsync(productId, ProductState.Sold);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProductState.Sold, await StateOfAsync(productId));
    }

    [RequiresDockerFact]
    public async Task APieceSoldLoose_IsUnsoldByEditingTheCard()
    {
        var productId = await SeedAsync(onNoFis: true);
        // 5,20 g of 22K at 150 milyem: (0,150 + 0,916) × 5,20 = 5,543.
        Assert.Equal(5.543m, await SealOfAsync(productId));

        var result = await SaveAsAsync(productId, ProductState.Active);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProductState.Active, await StateOfAsync(productId));
        // The seal goes with the rest of the stamp: it belongs to a sale that no longer exists.
        Assert.Null(await SealOfAsync(productId));
    }

    // ── The register and the pricing mode, which the sale owns while the piece is sold ───

    /// <summary>
    /// Retyping a sold piece's metal would print its gold sale in the has gümüş register.
    /// </summary>
    /// <remarks>
    /// The sealed figure is a bare number of grams; the column it lands in is read live off the card.
    /// 5,543 g sealed at 916 milyem does not become has gümüş because somebody corrected a dropdown,
    /// and no rate converts the one register into the other, so there is nothing to recompute.
    /// </remarks>
    [RequiresDockerFact]
    public async Task RetypingTheMetalOfASoldPiece_IsRefused()
    {
        var productId = await SeedAsync(onNoFis: true);

        var result = await SaveAsAsync(productId, ProductState.Sold, metal: MetalType.Silver);

        Assert.True(result.IsFailure);
        Assert.Equal(SealedBasis, result.Error.Code);
        // Refused before any write: the card still says what the sale was made from.
        Assert.Equal((PricingMode.GramBased, MetalType.Gold), await BasisOfAsync(productId));
        Assert.Equal(5.543m, await SealOfAsync(productId));
    }

    /// <summary>
    /// Moving a sold piece to a fixed cost is the worse of the two edits, because it is silent.
    /// </summary>
    /// <remarks>
    /// The register becomes <c>null</c>, so the sale's has matches neither metal and leaves every total
    /// — and <c>Unvalued</c> stays <c>false</c>, because it asks for a gram-based row and the mode moved
    /// too. The report would lose the figure without reporting that it had lost anything.
    /// </remarks>
    [RequiresDockerFact]
    public async Task MovingASoldPieceToFixedCost_IsRefused()
    {
        var productId = await SeedAsync(onNoFis: true);

        var result = await SaveAsAsync(productId, ProductState.Sold, mode: PricingMode.FixedCost);

        Assert.True(result.IsFailure);
        Assert.Equal(SealedBasis, result.Error.Code);
        Assert.Equal((PricingMode.GramBased, MetalType.Gold), await BasisOfAsync(productId));
        Assert.Equal(5.543m, await SealOfAsync(productId));
    }

    /// <summary>
    /// Once the piece is off the books both fields are free again — which is how a mistyped register is
    /// actually corrected.
    /// </summary>
    /// <remarks>
    /// The same save clears the stamp, so there is no sealed has left for the new register to
    /// misdescribe: the piece goes back on the shelf, is retyped, and is sold again at whatever the card
    /// says that time (<c>SoldHasSealTests.SellingAgainAfterAnEdit_SealsWhatTheCardSaysThatTime</c>).
    /// </remarks>
    [RequiresDockerFact]
    public async Task RetypingTheMetalWhileUnsellingThePiece_IsAllowed()
    {
        var productId = await SeedAsync(onNoFis: true);

        var result = await SaveAsAsync(productId, ProductState.Active, metal: MetalType.Silver);

        Assert.True(result.IsSuccess);
        Assert.Equal((PricingMode.GramBased, MetalType.Silver), await BasisOfAsync(productId));
        Assert.Null(await SealOfAsync(productId));
    }

    /// <summary>A voided fiş holds neither the piece nor its register.</summary>
    /// <remarks>
    /// Two rules meet on this save and both have to let it through: custody, because the document is
    /// cancelled, and the lock, because the save is taking the piece back off the books anyway.
    /// </remarks>
    [RequiresDockerFact]
    public async Task ACancelledFisFreesTheRegisterToo()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Cancelled);

        var result = await SaveAsAsync(productId, ProductState.Active, metal: MetalType.Silver);

        Assert.True(result.IsSuccess);
        Assert.Equal((PricingMode.GramBased, MetalType.Silver), await BasisOfAsync(productId));
        Assert.Null(await SealOfAsync(productId));
    }

    [RequiresDockerFact]
    public async Task ACancelledFisHoldsNothing_AtTheEditFormToo()
    {
        var productId = await SeedAsync(SaleDocumentStatus.Cancelled);

        var result = await SaveAsAsync(productId, ProductState.Active);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProductState.Active, await StateOfAsync(productId));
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

        Assert.Equal(HeldByAFis, result.Error.Code);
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

    /// <summary>
    /// The edit form saving this piece into <paramref name="state"/> — everything else unchanged unless
    /// <paramref name="mode"/> or <paramref name="metal"/> retypes the two fields the sale owns.
    /// </summary>
    /// <remarks>
    /// <para>The whole command rather than the guard alone: what is being pinned is that the refusal sits
    /// ahead of the writes in a handler that does a dozen other things, and that it is asked on exactly
    /// the transitions that need it. A test against either helper would pass with its call site
    /// deleted.</para>
    ///
    /// <para>A retyped metal brings that metal's hallmark with it, because the form does: a 22 ayar mark
    /// under <c>Silver</c> is a card the validator refuses, and a test that saved one would be pinning a
    /// state no user can reach.</para>
    /// </remarks>
    private async Task<Result> SaveAsAsync(
        int productId,
        ProductState state,
        PricingMode? mode = null,
        MetalType? metal = null
    )
    {
        await using var db = fixture.CreateContext();

        var product = await db
            .Products.Where(p => p.Id == productId)
            .Select(p => new
            {
                p.Code,
                p.CategoryId,
                p.StoreId,
                p.Purity,
                p.GrossWeight,
                p.NetWeight,
                p.Workmanship,
                p.PricingMode,
                p.MetalType,
                p.ProfitMargin,
            })
            .SingleAsync();

        var requestedMode = mode ?? product.PricingMode;
        var requestedMetal = metal ?? product.MetalType;

        var handler = new UpdateProductCommandHandler(db, new FakeCurrentUser(), new NoImages());

        return await handler.Handle(
            new UpdateProductCommand
            {
                Id = productId,
                Code = product.Code,
                CategoryId = product.CategoryId,
                StoreId = product.StoreId,
                PricingMode = requestedMode,
                Purity = requestedMetal == MetalType.Silver ? Karat.Silver925 : product.Purity,
                GrossWeight = product.GrossWeight,
                NetWeight = product.NetWeight,
                Workmanship = product.Workmanship,
                MetalType = requestedMetal,
                ProfitMargin = product.ProfitMargin,
                // Required by the form whenever the mode is FixedCost, ignored otherwise.
                FixedCost = 42_000m,
                FixedCostCurrency = DisplayCurrency.TRY,
                State = state,
                // Required by the form whenever the state is Sold, ignored otherwise.
                SoldPrice = 42_000m,
                SoldCurrencyCode = DisplayCurrency.TRY,
            },
            CancellationToken.None
        );
    }

    /// <summary>No request in this file carries an image, so every member is unreachable.</summary>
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
            throw new NotSupportedException();

        public string SourceObjectKey(string imageKey) => throw new NotSupportedException();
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

    /// <summary>The has the piece's sale sealed, which a piece back on the shelf must not carry.</summary>
    private async Task<decimal?> SealOfAsync(int productId)
    {
        await using var db = fixture.CreateContext();

        return await db.Products.Where(p => p.Id == productId).Select(p => p.SoldFineValue).SingleAsync();
    }

    /// <summary>
    /// The pair the sealed has is meaningless without: whether there is a has at all, and which
    /// register it is in.
    /// </summary>
    private async Task<(PricingMode Mode, MetalType? Metal)> BasisOfAsync(int productId)
    {
        await using var db = fixture.CreateContext();

        return await db
            .Products.Where(p => p.Id == productId)
            .Select(p => ValueTuple.Create(p.PricingMode, p.MetalType))
            .SingleAsync();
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
            // A complete card, so MarkSold seals a has on it: what the edit form clears when it takes
            // the piece back is then a figure rather than a null that was always null.
            Workmanship = 0.150m,
            ProfitMargin = 30m,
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
            [SaleDocumentItem.ForProduct(product, 42_000m, 4.626m, LegValuation.Unvalued)],
            [FisLines.Taken(42_000m)],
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
