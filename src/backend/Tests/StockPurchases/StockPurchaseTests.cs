using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Counterparties.DeleteCounterparty;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.StockPurchases.CancelStockPurchase;
using KuyumSmart.Application.StockPurchases.GetStockPurchaseById;
using KuyumSmart.Application.StockPurchases.GetStockPurchases;
using KuyumSmart.Application.StockPurchases.RecordStockPurchase;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.StockPurchases;

/// <summary>
/// A stock purchase against a real server: the grams it puts in a drawer, the debt it leaves on the
/// supplier's account, and both coming back out when it is cancelled.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because every claim here is about rows that have to agree: a
/// drawer balance and the movements behind it, an account balance and its entries, and one document
/// both sets point back at.</para>
///
/// <para>Two stores, Kuyumcukent and Avcılar, each with its kasa. A workshop, Ahmet Atölye, and a
/// customer, Mehmet Demir, each with a current account.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class StockPurchaseTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Morning = new(2026, 10, 6, 9, 0, 0, TimeSpan.Zero);

    private static readonly FakeCurrentUser Owner = new();

    private sealed record Seeded(
        int StoreId,
        int KasaId,
        int OtherStoreId,
        int OtherKasaId,
        int WorkshopId,
        int CounterpartyId
    );

    // Before each test and after it: the neighbours on this container delete stores, drawers and
    // customers without knowing a purchase can hold all three in place.
    public Task InitializeAsync() => ClearAsync();

    public Task DisposeAsync() => ClearAsync();

    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.StockPurchases.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.CurrentAccountEntries.ExecuteDeleteAsync();
        await db.CurrentAccounts.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
    }

    private async Task<Seeded> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        // A fiş's invoice holds the fiş in place, and a fiş its drawer: they go first, whichever test
        // left them.
        await db.Invoices.IgnoreQueryFilters().Where(i => i.SaleDocumentId != null).ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Counterparties.ExecuteDeleteAsync();
        await db.Vaults.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.IgnoreQueryFilters().ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var kuyumcukent = new Store { TenantId = Tenant, Name = "Kuyumcukent" };
        var avcilar = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.AddRange(kuyumcukent, avcilar);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenStoreDefault(kuyumcukent, "Kuyumcukent Kasası");
        var otherKasa = Vault.OpenStoreDefault(avcilar, "Avcılar Kasası");
        db.Vaults.AddRange(kasa, otherKasa);

        var workshop = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Ahmet Atölye",
            Type = CounterpartyType.Corporate,
            Role = CounterpartyRole.Workshop,
        };
        var counterparty = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
        };
        db.Counterparties.AddRange(workshop, counterparty);
        await db.SaveChangesAsync();

        foreach (var card in new[] { workshop, counterparty })
        {
            var account = CurrentAccount.Open(card.Id);
            account.TenantId = Tenant;
            db.CurrentAccounts.Add(account);
        }

        await db.SaveChangesAsync();

        return new Seeded(kuyumcukent.Id, kasa.Id, avcilar.Id, otherKasa.Id, workshop.Id, counterparty.Id);
    }

    private Task<Result<int>> RecordAsync(
        Seeded tenant,
        FakeCurrentUser asUser,
        int supplierId,
        params StockPurchaseLineInput[] lines
    ) => RecordIntoAsync(tenant.KasaId, asUser, supplierId, lines);

    private async Task<Result<int>> RecordIntoAsync(
        int vaultId,
        FakeCurrentUser asUser,
        int supplierId,
        params StockPurchaseLineInput[] lines
    )
    {
        await using var db = fixture.CreateContext(asUser);

        return await new RecordStockPurchaseCommandHandler(
            db,
            asUser,
            new VaultPosting(db),
            new FixedTimeProvider(Morning),
            FakeScreening.Passing()
        ).Handle(
            new RecordStockPurchaseCommand(supplierId, vaultId, lines, OccurredAt: null, Notes: null),
            CancellationToken.None
        );
    }

    private async Task<Result> CancelAsync(int purchaseId, FakeCurrentUser asUser)
    {
        await using var db = fixture.CreateContext(asUser);

        return await new CancelStockPurchaseCommandHandler(
            db,
            asUser,
            new VaultPosting(db),
            new FixedTimeProvider(Morning.AddHours(1))
        ).Handle(new CancelStockPurchaseCommand(purchaseId, Reason: null), CancellationToken.None);
    }

    private static StockPurchaseLineInput Line(decimal grams, decimal labourRate, SettlementUnit labourUnit) =>
        new(Karat.Karat14, grams, labourRate, labourUnit, PieceCount: null, Description: null);

    /// <summary>What the drawer holds of 14 ayar unbarcoded jewellery; zero for a row that was never opened.</summary>
    private async Task<decimal> InDrawerAsync(int vaultId)
    {
        await using var db = fixture.CreateContext();

        return await db
            .VaultBalances.Where(b =>
                b.VaultId == vaultId && b.Kind == ValuableKind.GoldJewelry && b.Purity == Karat.Karat14
            )
            .Select(b => b.Quantity)
            .SingleOrDefaultAsync();
    }

    /// <summary>The card's open balances by unit. Negative: the tenant owes.</summary>
    private async Task<Dictionary<SettlementUnit, decimal>> OwedAsync(int cardId)
    {
        await using var db = fixture.CreateContext();

        return await db
            .CurrentAccountBalances.Where(b =>
                db.CurrentAccounts.Any(a => a.Id == b.CurrentAccountId && a.CounterpartyId == cardId) && b.Balance != 0
            )
            .ToDictionaryAsync(b => b.Unit, b => b.Balance);
    }

    /// <summary>
    /// "Atölyeden 1.200 gram 14 ayar aldım, 40 milyem işçilik": the grams are in the drawer, and the
    /// workshop is owed 750 g of has and nothing else.
    /// </summary>
    [RequiresDockerFact]
    public async Task APurchaseInMilyem_FillsTheDrawer_AndOwesTheWorkshopHasAlone()
    {
        var tenant = await SeedAsync();

        var recorded = await RecordAsync(
            tenant,
            Owner,
            tenant.WorkshopId,
            Line(1_200m, 0.040m, SettlementUnit.PureGoldGram)
        );

        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);
        Assert.Equal(1_200.00m, await InDrawerAsync(tenant.KasaId));

        var owed = await OwedAsync(tenant.WorkshopId);
        Assert.Equal(-750.00m, Assert.Single(owed, b => b.Key == SettlementUnit.PureGoldGram).Value);
        Assert.Single(owed);
    }

    /// <summary>
    /// "Veya 3 dolara aldım": the same goods leave two debts — the metal in has, the labour in dollars.
    /// </summary>
    [RequiresDockerFact]
    public async Task APurchaseInDollars_OwesTheMetalInHas_AndTheLabourInDollars()
    {
        var tenant = await SeedAsync();

        var recorded = await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(1_200m, 3m, SettlementUnit.USD));

        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        var owed = await OwedAsync(tenant.WorkshopId);
        Assert.Equal(-702.00m, owed[SettlementUnit.PureGoldGram]);
        Assert.Equal(-3_600.00m, owed[SettlementUnit.USD]);
        Assert.Equal(2, owed.Count);
    }

    /// <summary>
    /// The list and the card read back what was recorded: the purchase's number, its weight and has,
    /// and what it owes — folded the way the posting folded it.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePurchase_ReadsBackWithItsLinesAndWhatItOwes()
    {
        var tenant = await SeedAsync();

        var id = (
            await RecordAsync(
                tenant,
                Owner,
                tenant.WorkshopId,
                Line(1_000m, 0.040m, SettlementUnit.PureGoldGram),
                Line(200m, 3m, SettlementUnit.USD)
            )
        ).Value;

        await using var db = fixture.CreateContext(Owner);

        var page = await new GetStockPurchasesQueryHandler(db, Owner).Handle(
            new GetStockPurchasesQuery { CounterpartyId = tenant.WorkshopId },
            CancellationToken.None
        );
        var row = Assert.Single(page.Value.Items);

        Assert.Equal(StockPurchase.NumberOf(id), row.Number);
        Assert.Equal("Ahmet Atölye", row.CounterpartyName);
        Assert.Equal(1_200.00m, row.Grams);
        Assert.Equal(702.000m, row.FineGrams);
        // 702 of metal and 40 of milyem labour in has; 600 dollars for the second line.
        Assert.Equal(742.00m, row.Debts.Single(d => d.Unit == SettlementUnit.PureGoldGram).Amount);
        Assert.Equal(600.00m, row.Debts.Single(d => d.Unit == SettlementUnit.USD).Amount);

        var card = await new GetStockPurchaseByIdQueryHandler(db, Owner).Handle(
            new GetStockPurchaseByIdQuery(id),
            CancellationToken.None
        );

        Assert.Equal(2, card.Value.Lines.Count);
        Assert.Equal(row.Debts, card.Value.Debts);
        Assert.Equal(1_200.00m, card.Value.Grams);
        Assert.Equal(702.000m, card.Value.FineGrams);
        Assert.Equal("Ahmet Atölye", card.Value.CounterpartyName);
        Assert.Equal("Kuyumcukent Kasası", card.Value.VaultName);
    }

    /// <summary>
    /// A card is removed once its account is settled and a drawer once it is emptied, and a purchase
    /// from last year still has to say whom it was bought from and where the goods were put. The card
    /// reads both names in the one query that reads the purchase, past the soft-delete filter.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePurchasesCard_StillNamesASupplierAndADrawerThatWereRemoved()
    {
        var tenant = await SeedAsync();
        var id = (
            await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(1_000m, 0.040m, SettlementUnit.PureGoldGram))
        ).Value;

        await SetRemovedAsync(tenant, removed: true);

        try
        {
            await using var db = fixture.CreateContext(Owner);

            var card = await new GetStockPurchaseByIdQueryHandler(db, Owner).Handle(
                new GetStockPurchaseByIdQuery(id),
                CancellationToken.None
            );

            Assert.Equal("Ahmet Atölye", card.Value.CounterpartyName);
            Assert.Equal("Kuyumcukent Kasası", card.Value.VaultName);
            Assert.Single(card.Value.Lines);
        }
        finally
        {
            // Put back, so the class's own clearing — which reads through the filter — still finds them.
            await SetRemovedAsync(tenant, removed: false);
        }
    }

    private async Task SetRemovedAsync(Seeded tenant, bool removed)
    {
        await using var db = fixture.CreateContext(Owner);

        await db
            .Counterparties.IgnoreQueryFilters()
            .Where(c => c.Id == tenant.WorkshopId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.IsDeleted, removed));
        await db
            .Vaults.IgnoreQueryFilters()
            .Where(v => v.Id == tenant.KasaId)
            .ExecuteUpdateAsync(set => set.SetProperty(v => v.IsDeleted, removed));
    }

    /// <summary>
    /// "625 gram has borçlandık, 1.000 gram ödedik": what the purchase came to does not move — a payment
    /// is matched to no purchase — and where the supplier stands now is the account's own figure, beside it.
    /// </summary>
    [RequiresDockerFact]
    public async Task APaymentLeavesWhatThePurchaseCameTo_AndMovesWhereTheSupplierStands()
    {
        var tenant = await SeedAsync();
        var recorded = await RecordAsync(
            tenant,
            Owner,
            tenant.WorkshopId,
            Line(1_000m, 0.040m, SettlementUnit.PureGoldGram)
        );
        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        // 585 of metal and 40 of milyem labour, in has.
        await using var before = fixture.CreateContext(Owner);
        var listed = await new GetStockPurchasesQueryHandler(before, Owner).Handle(
            new GetStockPurchasesQuery(),
            CancellationToken.None
        );
        var recordedRow = Assert.Single(listed.Value.Items);
        Assert.Equal(625.00m, Assert.Single(recordedRow.Debts).Amount);
        Assert.Equal(-625.00m, Assert.Single(recordedRow.CounterpartyBalances).Balance);

        await PayAsync(tenant.WorkshopId, SettlementUnit.PureGoldGram, 1_000m);

        await using var db = fixture.CreateContext(Owner);
        var page = await new GetStockPurchasesQueryHandler(db, Owner).Handle(
            new GetStockPurchasesQuery(),
            CancellationToken.None
        );
        var row = Assert.Single(page.Value.Items);

        // Still what the purchase created ...
        Assert.Equal(625.00m, Assert.Single(row.Debts).Amount);
        // ... and the account, which now owes the tenant the 375 it was overpaid.
        var standing = Assert.Single(row.CounterpartyBalances);
        Assert.Equal(SettlementUnit.PureGoldGram, standing.Unit);
        Assert.Equal(375.00m, standing.Balance);

        var card = await new GetStockPurchaseByIdQueryHandler(db, Owner).Handle(
            new GetStockPurchaseByIdQuery(recorded.Value),
            CancellationToken.None
        );

        Assert.Equal(625.00m, Assert.Single(card.Value.Debts).Amount);
        Assert.Equal(row.CounterpartyBalances, card.Value.CounterpartyBalances);
    }

    /// <summary>
    /// Paid to the gram, the supplier has no open balance — an empty list, not a row of zeros — and
    /// two suppliers each carry their own account, never a neighbour's.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASettledSupplierHasNoStanding_AndEachSupplierCarriesItsOwn()
    {
        var tenant = await SeedAsync();
        var second = await AddWorkshopAsync("Veysel Toptan");

        Assert.True(
            (
                await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(1_000m, 0.040m, SettlementUnit.PureGoldGram))
            ).IsSuccess
        );
        Assert.True(
            (await RecordAsync(tenant, Owner, second, Line(200m, 0.040m, SettlementUnit.PureGoldGram))).IsSuccess
        );

        await PayAsync(tenant.WorkshopId, SettlementUnit.PureGoldGram, 625m);

        await using var db = fixture.CreateContext(Owner);
        var page = await new GetStockPurchasesQueryHandler(db, Owner).Handle(
            new GetStockPurchasesQuery(),
            CancellationToken.None
        );

        var settled = page.Value.Items.Single(r => r.CounterpartyId == tenant.WorkshopId);
        var owing = page.Value.Items.Single(r => r.CounterpartyId == second);

        Assert.Empty(settled.CounterpartyBalances);
        // 200 g of 14 ayar is 117 of metal and 8 of labour, in has — and nothing of the neighbour's 625.
        Assert.Equal(-125.00m, Assert.Single(owing.CounterpartyBalances).Balance);
        // What the settled purchase came to is still on its row.
        Assert.Equal(625.00m, Assert.Single(settled.Debts).Amount);
    }

    /// <summary>A second workshop with a current account, beside the one <see cref="SeedAsync"/> made.</summary>
    private async Task<int> AddWorkshopAsync(string name)
    {
        await using var db = fixture.CreateContext();

        var workshop = new Counterparty
        {
            TenantId = Tenant,
            FullName = name,
            Type = CounterpartyType.Corporate,
            Role = CounterpartyRole.Workshop,
        };
        db.Counterparties.Add(workshop);
        await db.SaveChangesAsync();

        var account = CurrentAccount.Open(workshop.Id);
        account.TenantId = Tenant;
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();

        return workshop.Id;
    }

    /// <summary>The tenant pays a supplier in a metal register: no drawer is touched, the account moves.</summary>
    private async Task PayAsync(int supplierId, SettlementUnit unit, decimal amount)
    {
        await using var db = fixture.CreateContext(Owner);

        var paid = await new PostCurrentAccountEntryCommandHandler(
            db,
            Owner,
            new VaultPosting(db),
            new FixedTimeProvider(Morning.AddHours(2)),
            FakeScreening.Passing(),
            new LiraValuation(new StubExchangeRateService(null)),
            IdentificationGates.For(db, new FixedTimeProvider(Morning.AddHours(2)))
        ).Handle(
            new PostCurrentAccountEntryCommand(
                supplierId,
                unit,
                amount,
                CurrentAccountEntryType.Payment,
                Direction: null,
                OccurredAt: null,
                VaultId: null,
                Description: null
            ),
            CancellationToken.None
        );

        Assert.True(paid.IsSuccess, paid.IsFailure ? paid.Error.Code : null);
    }

    /// <summary>
    /// A supplier the screening holds is refused like a customer on a fiş: no goods in the drawer and no debt on the
    /// account (6415 md. 13/1), and the answer is the neutral one a seller may see.
    /// </summary>
    [RequiresDockerFact]
    public async Task APurchaseFromAHeldSupplier_IsRefused_AndWritesNothing()
    {
        var tenant = await SeedAsync();
        var screening = FakeScreening.Holding();
        await using var db = fixture.CreateContext(Owner);

        var recorded = await new RecordStockPurchaseCommandHandler(
            db,
            Owner,
            new VaultPosting(db),
            new FixedTimeProvider(Morning),
            screening
        ).Handle(
            new RecordStockPurchaseCommand(
                tenant.WorkshopId,
                tenant.KasaId,
                [Line(1_200m, 0.040m, SettlementUnit.PureGoldGram)],
                OccurredAt: null,
                Notes: null
            ),
            CancellationToken.None
        );

        Assert.Equal(ComplianceErrors.ApprovalRequired.Code, recorded.Error.Code);
        Assert.Equal([(tenant.WorkshopId, ScreeningTrigger.StockPurchase)], screening.Calls);
        Assert.Equal(0m, await InDrawerAsync(tenant.KasaId));
        Assert.Empty(await OwedAsync(tenant.WorkshopId));
    }

    /// <summary>
    /// A collection or a payment on a card the screening holds is refused and writes nothing; a correction posts no money,
    /// so it is not asked about at all.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACollectionOrPaymentOnAHeldCard_IsRefused_ButACorrectionIsNotAskedAbout()
    {
        var tenant = await SeedAsync();
        var screening = FakeScreening.Holding();

        async Task<Result<int>> PostAsync(CurrentAccountEntryType type, LedgerDirection? direction)
        {
            await using var db = fixture.CreateContext(Owner);
            return await new PostCurrentAccountEntryCommandHandler(
                db,
                Owner,
                new VaultPosting(db),
                new FixedTimeProvider(Morning),
                screening,
                new LiraValuation(new StubExchangeRateService(null)),
                IdentificationGates.For(db, new FixedTimeProvider(Morning))
            ).Handle(
                new PostCurrentAccountEntryCommand(
                    tenant.CounterpartyId,
                    SettlementUnit.TRY,
                    500m,
                    type,
                    direction,
                    OccurredAt: null,
                    VaultId: null,
                    Description: null
                ),
                CancellationToken.None
            );
        }

        foreach (var type in new[] { CurrentAccountEntryType.Collection, CurrentAccountEntryType.Payment })
            Assert.Equal(ComplianceErrors.ApprovalRequired.Code, (await PostAsync(type, null)).Error.Code);

        Assert.Equal(
            [
                (tenant.CounterpartyId, ScreeningTrigger.CurrentAccountEntry),
                (tenant.CounterpartyId, ScreeningTrigger.CurrentAccountEntry),
            ],
            screening.Calls
        );
        Assert.Empty(await OwedAsync(tenant.CounterpartyId));

        var corrected = await PostAsync(CurrentAccountEntryType.Adjustment, LedgerDirection.Debit);

        Assert.True(corrected.IsSuccess, corrected.IsFailure ? corrected.Error.Code : null);
        Assert.Equal(2, screening.Calls.Count);
    }

    /// <summary>
    /// Cancelling takes the goods back out of the drawer and the debt off the account, and leaves the
    /// document — a second cancel is a conflict, not a second set of reversals.
    /// </summary>
    [RequiresDockerFact]
    public async Task Cancelling_TakesTheGoodsAndTheDebtBackOut_Once()
    {
        var tenant = await SeedAsync();
        var id = (await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(1_200m, 3m, SettlementUnit.USD))).Value;

        var cancelled = await CancelAsync(id, Owner);

        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Code : null);
        Assert.Equal(0m, await InDrawerAsync(tenant.KasaId));
        Assert.Empty(await OwedAsync(tenant.WorkshopId));

        await using (var db = fixture.CreateContext())
            Assert.Equal(StockPurchaseStatus.Cancelled, (await db.StockPurchases.SingleAsync()).Status);

        var again = await CancelAsync(id, Owner);

        Assert.Equal(StockPurchaseErrors.AlreadyCancelled.Code, again.Error.Code);
        Assert.Equal(0m, await InDrawerAsync(tenant.KasaId));
    }

    /// <summary>
    /// The workshop is paid to the gram and its card deleted, which closes its account. Cancelling the
    /// old purchase afterwards would leave the debt on a card no screen opens, so it is refused whole:
    /// the goods stay in the drawer and the account stays at nothing.
    /// </summary>
    [RequiresDockerFact]
    public async Task APurchaseFromADeletedSupplier_CannotBeCancelled()
    {
        var tenant = await SeedAsync();
        var id = (
            await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(100m, 0.040m, SettlementUnit.PureGoldGram))
        ).Value;
        await PayAsync(tenant.WorkshopId, SettlementUnit.PureGoldGram, 62.50m);

        try
        {
            await using (var db = fixture.CreateContext(Owner))
            {
                var deleted = await new DeleteCounterpartyCommandHandler(db).Handle(
                    new DeleteCounterpartyCommand(tenant.WorkshopId),
                    CancellationToken.None
                );

                Assert.True(deleted.IsSuccess, deleted.IsFailure ? deleted.Error.Code : null);
            }

            await using (var db = fixture.CreateContext())
                Assert.False(
                    (await db.CurrentAccounts.SingleAsync(a => a.CounterpartyId == tenant.WorkshopId)).IsActive
                );

            var cancelled = await CancelAsync(id, Owner);

            Assert.Equal(CurrentAccountErrors.ReversalOntoClosedAccount.Code, cancelled.Error.Code);
            Assert.Equal(100.00m, await InDrawerAsync(tenant.KasaId));
            Assert.Empty(await OwedAsync(tenant.WorkshopId));

            await using var read = fixture.CreateContext();
            Assert.Equal(StockPurchaseStatus.Completed, (await read.StockPurchases.SingleAsync()).Status);
        }
        finally
        {
            // Put back, so the class's own clearing — which reads through the filter — still finds it.
            await using var db = fixture.CreateContext(Owner);
            await db
                .Counterparties.IgnoreQueryFilters()
                .Where(c => c.Id == tenant.WorkshopId)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.IsDeleted, false));
        }
    }

    /// <summary>
    /// An entry the ledger once stored as 0,00 — a remainder under half a kuruş, accepted before amounts
    /// were rounded on the way in — has nothing to undo. The purchase is cancelled around it rather than
    /// failing on a reversal of nothing.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnEntryStoredAsNothing_DoesNotStopTheCancellation()
    {
        var tenant = await SeedAsync();
        var id = (await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(1_200m, 3m, SettlementUnit.USD))).Value;

        // The dollar half as a legacy row holds it: an entry of nothing, and a balance it never moved.
        await using (var db = fixture.CreateContext())
        {
            await db
                .CurrentAccountEntries.Where(e =>
                    e.SourceKind == CurrentAccountSourceKind.StockPurchase
                    && e.SourceId == id
                    && e.Unit == SettlementUnit.USD
                )
                .ExecuteUpdateAsync(set => set.SetProperty(e => e.Amount, 0m));
            await db
                .CurrentAccountBalances.Where(b =>
                    b.Unit == SettlementUnit.USD
                    && db.CurrentAccounts.Any(a => a.Id == b.CurrentAccountId && a.CounterpartyId == tenant.WorkshopId)
                )
                .ExecuteUpdateAsync(set => set.SetProperty(b => b.Balance, 0m));
        }

        var cancelled = await CancelAsync(id, Owner);

        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Code : null);
        Assert.Equal(0m, await InDrawerAsync(tenant.KasaId));
        Assert.Empty(await OwedAsync(tenant.WorkshopId));
    }

    /// <summary>
    /// Once a piece has been labelled out of the delivery, the purchase cannot be taken back: the
    /// drawer would go below nothing. It is refused whole — neither the drawer nor the debt moves.
    /// </summary>
    [RequiresDockerFact]
    public async Task APurchase_CannotBeCancelled_OnceItsGoodsHaveLeftTheDrawer()
    {
        var tenant = await SeedAsync();
        var id = (
            await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(100m, 0.040m, SettlementUnit.PureGoldGram))
        ).Value;
        var productId = await SeedPieceAsync(tenant.StoreId, netWeight: 12.50m);

        var labelled = await LabelOutAsync(productId, tenant.KasaId);
        Assert.True(labelled.IsSuccess, labelled.IsFailure ? labelled.Error.Code : null);
        Assert.Equal(87.50m, await InDrawerAsync(tenant.KasaId));

        var cancelled = await CancelAsync(id, Owner);

        Assert.Equal(StockPurchaseErrors.GoodsNoLongerInDrawer.Code, cancelled.Error.Code);
        Assert.Equal(87.50m, await InDrawerAsync(tenant.KasaId));
        Assert.Equal(-62.50m, (await OwedAsync(tenant.WorkshopId))[SettlementUnit.PureGoldGram]);

        await using var db = fixture.CreateContext();
        Assert.Equal(StockPurchaseStatus.Completed, (await db.StockPurchases.SingleAsync()).Status);
    }

    /// <summary>
    /// A piece cannot be labelled out of goods the drawer does not hold: the label is refused, and the
    /// drawer is left exactly as it was.
    /// </summary>
    [RequiresDockerFact]
    public async Task APiece_CannotBeLabelledOut_OfMoreThanTheDrawerHolds()
    {
        var tenant = await SeedAsync();
        await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(10m, 0.040m, SettlementUnit.PureGoldGram));
        var productId = await SeedPieceAsync(tenant.StoreId, netWeight: 12.50m);

        var labelled = await LabelOutAsync(productId, tenant.KasaId);

        Assert.Equal(ProductErrors.NotEnoughUnbarcodedGoods.Code, labelled.Error.Code);
        Assert.Equal(10.00m, await InDrawerAsync(tenant.KasaId));
    }

    /// <summary>
    /// A label that is undone before the piece ever existed puts its weight back, as a reversal in the
    /// piece's own block of the drawer's history.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnUndoneLabel_PutsItsWeightBack()
    {
        var tenant = await SeedAsync();
        await RecordAsync(tenant, Owner, tenant.WorkshopId, Line(100m, 0.040m, SettlementUnit.PureGoldGram));
        var productId = await SeedPieceAsync(tenant.StoreId, netWeight: 12.50m);
        await LabelOutAsync(productId, tenant.KasaId);

        await using (var db = fixture.CreateContext(Owner))
        {
            await UnbarcodedGoods.PutBackAsync(
                db,
                new VaultPosting(db),
                Owner,
                productId,
                Morning.AddMinutes(5),
                CancellationToken.None
            );
        }

        Assert.Equal(100.00m, await InDrawerAsync(tenant.KasaId));

        await using var read = fixture.CreateContext();
        var block = await read
            .VaultTransactions.Include(t => t.Movements)
            .SingleAsync(t => t.SourceKind == VaultSourceKind.Product && t.SourceId == productId);

        Assert.Equal(
            [VaultMovementType.Labelled, VaultMovementType.Reversal],
            block.Movements.OrderBy(m => m.Id).Select(m => m.MovementType)
        );
    }

    /// <summary>
    /// Goods are bought from a wholesaler's or a workshop's card only. A customer's card is read at
    /// the counter, and a purchase posted there would print what the goods cost on a statement any
    /// seller can open.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACustomersCard_CannotBeBoughtFrom()
    {
        var tenant = await SeedAsync();

        var recorded = await RecordAsync(
            tenant,
            Owner,
            tenant.CounterpartyId,
            Line(100m, 0.040m, SettlementUnit.PureGoldGram)
        );

        Assert.Equal(StockPurchaseErrors.NotASupplier.Code, recorded.Error.Code);
        Assert.Equal(0m, await InDrawerAsync(tenant.KasaId));
        Assert.Empty(await OwedAsync(tenant.CounterpartyId));
    }

    /// <summary>
    /// The tenant filter does not narrow to a store: an officer of one branch records into their own
    /// kasa, and neither sees nor can cancel what another branch bought.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnOfficer_ReachesTheirOwnStoresPurchases_AndNoOtherStores()
    {
        var tenant = await SeedAsync();
        var here = new FakeCurrentUser
        {
            Role = AppRoles.StockOfficer,
            StoreId = tenant.StoreId,
            UserId = 7,
        };
        var elsewhere = new FakeCurrentUser
        {
            Role = AppRoles.StockOfficer,
            StoreId = tenant.OtherStoreId,
            UserId = 8,
        };

        var recorded = await RecordAsync(
            tenant,
            here,
            tenant.WorkshopId,
            Line(100m, 0.040m, SettlementUnit.PureGoldGram)
        );
        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        // The other branch's officer cannot fill this drawer either: it is not theirs to work.
        var intruded = await RecordAsync(tenant, elsewhere, tenant.WorkshopId, Line(5m, 0m, SettlementUnit.USD));
        Assert.Equal(VaultErrors.NotAssigned.Code, intruded.Error.Code);

        await using var db = fixture.CreateContext(elsewhere);

        var list = await new GetStockPurchasesQueryHandler(db, elsewhere).Handle(
            new GetStockPurchasesQuery(),
            CancellationToken.None
        );
        var card = await new GetStockPurchaseByIdQueryHandler(db, elsewhere).Handle(
            new GetStockPurchaseByIdQuery(recorded.Value),
            CancellationToken.None
        );

        Assert.Empty(list.Value.Items);
        Assert.Equal(StockPurchaseErrors.NotFound(recorded.Value).Code, card.Error.Code);
        Assert.Equal(
            StockPurchaseErrors.NotFound(recorded.Value).Code,
            (await CancelAsync(recorded.Value, elsewhere)).Error.Code
        );
        Assert.Equal(100.00m, await InDrawerAsync(tenant.KasaId));
    }

    /// <summary>
    /// An officer of Kuyumcukent is also given Avcılar's kasa. What they record into it is theirs to
    /// read and to cancel: reach follows the drawers they work as well as their own store, so a purchase
    /// they just recorded never answers "not found".
    /// </summary>
    [RequiresDockerFact]
    public async Task AnOfficer_AssignedAnotherStoresDrawer_ReadsAndCancelsWhatTheyRecordedThere()
    {
        var tenant = await SeedAsync();

        FakeCurrentUser officer;
        await using (var db = fixture.CreateContext())
        {
            // A real account: the assignment row carries a foreign key to the user.
            var account = await CounterSeller.EnsureAsync(db);
            officer = new FakeCurrentUser
            {
                Role = AppRoles.StockOfficer,
                StoreId = tenant.StoreId,
                UserId = account.UserId,
            };

            var avcilarKasa = await db.Vaults.SingleAsync(v => v.Id == tenant.OtherKasaId);
            avcilarKasa.AssignedUsers.Add(new VaultUser { UserId = officer.UserId!.Value });
            await db.SaveChangesAsync();
        }

        var recorded = await RecordIntoAsync(
            tenant.OtherKasaId,
            officer,
            tenant.WorkshopId,
            Line(1_200m, 0.040m, SettlementUnit.PureGoldGram)
        );
        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        await using (var db = fixture.CreateContext(officer))
        {
            var list = await new GetStockPurchasesQueryHandler(db, officer).Handle(
                new GetStockPurchasesQuery(),
                CancellationToken.None
            );
            var card = await new GetStockPurchaseByIdQueryHandler(db, officer).Handle(
                new GetStockPurchaseByIdQuery(recorded.Value),
                CancellationToken.None
            );

            Assert.Equal(recorded.Value, Assert.Single(list.Value.Items).Id);
            Assert.True(card.IsSuccess, card.IsFailure ? card.Error.Code : null);
            Assert.Equal("Avcılar Kasası", card.Value.VaultName);
        }

        var cancelled = await CancelAsync(recorded.Value, officer);

        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Code : null);
        Assert.Equal(0m, await InDrawerAsync(tenant.OtherKasaId));
        Assert.Empty(await OwedAsync(tenant.WorkshopId));
    }

    /// <summary>A gram-based 14 ayar ring in the store, not yet labelled out of anything.</summary>
    private async Task<int> SeedPieceAsync(int storeId, decimal netWeight)
    {
        await using var db = fixture.CreateContext();

        var category = await db.Categories.FirstOrDefaultAsync() ?? new Category { Code = "YZK", Name = "Yüzük" };
        if (category.Id == 0)
        {
            db.Categories.Add(category);
            await db.SaveChangesAsync();
        }

        var piece = new Product
        {
            TenantId = Tenant,
            StoreId = storeId,
            CategoryId = category.Id,
            Code = "YZK-00001",
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = 0.040m,
        };
        db.Products.Add(piece);
        await db.SaveChangesAsync();

        return piece.Id;
    }

    private async Task<Result> LabelOutAsync(int productId, int vaultId)
    {
        await using var db = fixture.CreateContext(Owner);
        var piece = await db.Products.SingleAsync(p => p.Id == productId);

        return await UnbarcodedGoods.LabelOutAsync(
            db,
            new VaultPosting(db),
            Owner,
            piece,
            vaultId,
            Morning.AddMinutes(1),
            CancellationToken.None
        );
    }
}
