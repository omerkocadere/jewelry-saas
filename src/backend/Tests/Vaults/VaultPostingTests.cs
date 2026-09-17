using KuyumSmart.Application.Sales.CancelSale;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The drawer's single writer, against a real server: two lines on one valuable in one save, and a
/// cancelled fiş putting the drawer back where it was.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because both rules are about rows: the second line of a valuable
/// the drawer has never held must find the balance row the first line opened in the same unit of work
/// — a fresh lookup would insert a duplicate against the unique index — and a cancellation must move
/// the stored balances back by exactly what the fiş moved them.</para>
///
/// <para>The fiş: the shop buys two lots of 22-ayar hurda, 2,60 g for ₺10.000 and 1,30 g for ₺5.000,
/// and pays ₺15.000 out of a drawer that opened the day with ₺20.000.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultPostingTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly ValuableRef Scrap22 = ValuableRef.ScrapGold(Karat.Karat22);
    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    private static readonly DateTimeOffset Morning = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    private sealed record Fis(int VaultId, int DocumentId);

    /// <summary>
    /// Seeds the drawer with its opening lira and the completed fiş, and posts the fiş through the writer.
    /// </summary>
    private async Task<Fis> SeedAndPostAsync()
    {
        await using var db = fixture.CreateContext();

        await ClearAsync(db);
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        db.Vaults.Add(vault);
        await db.SaveChangesAsync();

        var opening = VaultMovement.Create(
            vault.Id,
            Lira,
            20_000m,
            VaultMovementType.OpeningBalance,
            new VaultMovementContext(Morning.AddDays(-1), null, "Ayşe")
        );
        var till = VaultBalance.Open(vault.Id, Lira);
        Assert.True(till.TryApply(opening));
        db.VaultMovements.Add(opening);
        db.VaultBalances.Add(till);

        SaleDocumentItem[] items = [FisLines.Given(15_000m)];
        SaleDocumentTender[] tenders = [FisLines.Taken(10_000m, 2.60m), FisLines.Taken(5_000m, 1.30m)];

        var document = SaleDocument.Complete(
            "2026-00001",
            store.Id,
            vault.Id,
            customerId: null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            items,
            tenders,
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(Morning, null, "Ayşe")
        );
        db.SaleDocuments.Add(document);
        await db.SaveChangesAsync();

        // What CompleteSaleDocumentCommand writes after the document: every line through the writer,
        // then one save.
        var posting = new VaultPosting(db);
        var context = new VaultMovementContext(Morning, null, "Ayşe", VaultSourceKind.SaleDocument, document.Id);

        var movements = items
            .Select(item =>
                VaultMovement.Create(vault.Id, item.Asset!, item.Quantity, VaultMovementType.SaleItemOut, context)
            )
            .Concat(
                tenders.Select(tender =>
                    VaultMovement.Create(
                        vault.Id,
                        tender.Asset,
                        tender.SettledQuantity,
                        VaultMovementType.SaleTender,
                        context
                    )
                )
            );

        foreach (var movement in movements)
            Assert.True((await posting.ApplyAsync(movement, CancellationToken.None)).IsSuccess);

        await db.SaveChangesAsync();

        return new Fis(vault.Id, document.Id);
    }

    /// <summary>Clears what this class seeds that its neighbours do not clear themselves.</summary>
    /// <remarks>After the test as well as before it: a drawer with history cannot be deleted.</remarks>
    private static async Task ClearAsync(DbContext db) => await db.Set<VaultMovement>().ExecuteDeleteAsync();

    private async Task<Dictionary<ValuableRef, decimal>> BalancesAsync(int vaultId)
    {
        await using var db = fixture.CreateContext();

        var rows = await VaultBalanceRows.RowsAsync(
            db.VaultBalances.Where(b => b.VaultId == vaultId),
            CancellationToken.None
        );

        // One row per valuable — ToDictionary throws on the duplicate a second lookup would insert.
        return rows.ToDictionary(r => r.Asset, r => r.Quantity);
    }

    [RequiresDockerFact]
    public async Task TwoLinesOfOneValuable_InOneSave_ShareOneBalanceRow()
    {
        var fis = await SeedAndPostAsync();

        try
        {
            var balances = await BalancesAsync(fis.VaultId);

            // The hurda row did not exist before the fiş: the first lot opened it, the second found it.
            Assert.Equal(3.90m, balances[Scrap22]);
            Assert.Equal(5_000m, balances[Lira]);
            Assert.Equal(2, balances.Count);

            await using var db = fixture.CreateContext();
            Assert.Equal(3, await db.VaultMovements.CountAsync(m => m.SourceId == fis.DocumentId));
        }
        finally
        {
            await using var db = fixture.CreateContext();
            await ClearAsync(db);
        }
    }

    [RequiresDockerFact]
    public async Task CancellingTheFis_PutsTheDrawerBack()
    {
        var fis = await SeedAndPostAsync();

        try
        {
            var user = new FakeCurrentUser();

            await using (var context = fixture.CreateContext(user))
            {
                var handler = new CancelSaleDocumentCommandHandler(
                    context,
                    user,
                    new VaultPosting(context),
                    new FixedTimeProvider(Morning.AddHours(2))
                );

                var result = await handler.Handle(
                    new CancelSaleDocumentCommand(fis.DocumentId, "İade"),
                    CancellationToken.None
                );

                Assert.True(result.IsSuccess);
            }

            var balances = await BalancesAsync(fis.VaultId);

            // Back to the morning: the hurda row stays, at nothing, and the till holds its opening lira.
            Assert.Equal(0m, balances[Scrap22]);
            Assert.Equal(20_000m, balances[Lira]);

            await using var db = fixture.CreateContext();

            var reversals = await db
                .VaultMovements.Where(m => m.SourceId == fis.DocumentId && m.MovementType == VaultMovementType.Reversal)
                .Select(m => m.Quantity)
                .ToListAsync();

            // One undo per line, each the opposite quantity of its original.
            Assert.Equal([-2.60m, -1.30m, 15_000m], reversals.Order());
            Assert.Equal(
                SaleDocumentStatus.Cancelled,
                (await db.SaleDocuments.SingleAsync(d => d.Id == fis.DocumentId)).Status
            );
        }
        finally
        {
            await using var db = fixture.CreateContext();
            await ClearAsync(db);
        }
    }
}
