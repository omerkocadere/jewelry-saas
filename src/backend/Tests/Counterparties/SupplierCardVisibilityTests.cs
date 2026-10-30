using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Counterparties.CreateCounterparty;
using KuyumSmart.Application.Counterparties.GetCounterparties;
using KuyumSmart.Application.Counterparties.GetCounterpartyById;
using KuyumSmart.Application.Counterparties.SearchCounterparties;
using KuyumSmart.Application.Counterparties.UpdateCounterparty;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.CurrentAccounts.GetBalances;
using KuyumSmart.Application.CurrentAccounts.GetBalanceTotals;
using KuyumSmart.Application.CurrentAccounts.GetCreditStanding;
using KuyumSmart.Application.CurrentAccounts.GetEntries;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.StockPurchases.RecordStockPurchase;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// A supplier's card — and everything on its account — is read by the owner and the stock officer,
/// and is not there at all for a seller.
/// </summary>
/// <remarks>
/// <para><b>Why it is a boundary and not a preference.</b> The workshop's account is debited with the
/// has and the labour of every delivery. A seller who can read its balance and the drawer the goods
/// went into has the labour of the goods on the shelf — the figure withheld from the counter
/// everywhere else. So each test below asks an endpoint's handler as a seller and expects the answer
/// it would give for a card that does not exist.</para>
///
/// <para><b>Against a real server</b>: the rule is a predicate composed into each query, and "not
/// found" has to be what SQL returns, not what a mapper hides.</para>
///
/// <para>One store and its kasa. A workshop, Ahmet Atölye, owed 750 g of has for a delivery; a
/// customer, Mehmet Demir, who owes ₺5.000.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SupplierCardVisibilityTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Morning = new(2026, 10, 6, 9, 0, 0, TimeSpan.Zero);

    private static readonly FakeCurrentUser Owner = new();

    private sealed record Seeded(int StoreId, int KasaId, int WorkshopId, int CounterpartyId)
    {
        public FakeCurrentUser Seller { get; } =
            new()
            {
                Role = AppRoles.StoreStaff,
                StoreId = StoreId,
                UserId = 7,
            };

        public FakeCurrentUser Officer { get; } =
            new()
            {
                Role = AppRoles.StockOfficer,
                StoreId = StoreId,
                UserId = 8,
            };
    }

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
    }

    private async Task<Seeded> SeedAsync()
    {
        await using (var db = fixture.CreateContext())
        {
            await db.Invoices.IgnoreQueryFilters().Where(i => i.SaleDocumentId != null).ExecuteDeleteAsync();
            await db.SaleDocuments.ExecuteDeleteAsync();
            await db.Products.ExecuteDeleteAsync();
            await db.Counterparties.ExecuteDeleteAsync();
            await db.Vaults.IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Stores.IgnoreQueryFilters().ExecuteDeleteAsync();

            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }
        }

        Seeded tenant;

        await using (var db = fixture.CreateContext())
        {
            var store = new Store { TenantId = Tenant, Name = "Kuyumcukent" };
            db.Stores.Add(store);
            await db.SaveChangesAsync();

            var kasa = Vault.OpenStoreDefault(store, "Kuyumcukent Kasası");
            db.Vaults.Add(kasa);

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

            tenant = new Seeded(store.Id, kasa.Id, workshop.Id, counterparty.Id);
        }

        // The workshop's debt comes from a real delivery, so what a seller must not see is exactly
        // what a purchase writes: 1.200 g of 14 ayar at 40 milyem, 750 g of has owed.
        await using (var db = fixture.CreateContext(Owner))
        {
            var recorded = await new RecordStockPurchaseCommandHandler(
                db,
                Owner,
                new VaultPosting(db),
                new FixedTimeProvider(Morning),
                FakeScreening.Passing()
            ).Handle(
                new RecordStockPurchaseCommand(
                    tenant.WorkshopId,
                    tenant.KasaId,
                    [
                        new(
                            Karat.Karat14,
                            1_200m,
                            0.040m,
                            SettlementUnit.PureGoldGram,
                            PieceCount: null,
                            Description: null
                        ),
                    ],
                    OccurredAt: null,
                    Notes: null
                ),
                CancellationToken.None
            );

            Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);
        }

        // The customer owes ₺5.000 from before the books were kept here.
        await using (var db = fixture.CreateContext(Owner))
        {
            var posted = await PostEntryAsync(db, Owner, tenant.CounterpartyId, LedgerDirection.Debit);

            Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Code : null);
        }

        return tenant;
    }

    private static Task<Result<int>> PostEntryAsync(
        ApplicationDbContext db,
        FakeCurrentUser asUser,
        int cardId,
        LedgerDirection direction
    ) =>
        new PostCurrentAccountEntryCommandHandler(
            db,
            asUser,
            new VaultPosting(db),
            new FixedTimeProvider(Morning),
            FakeScreening.Passing(),
            new LiraValuation(new StubExchangeRateService(null)),
            IdentificationGates.For(db, new FixedTimeProvider(Morning))
        ).Handle(
            new PostCurrentAccountEntryCommand(
                cardId,
                SettlementUnit.TRY,
                5_000m,
                CurrentAccountEntryType.OpeningBalance,
                direction,
                OccurredAt: null,
                VaultId: null,
                Description: null
            ),
            CancellationToken.None
        );

    /// <summary>The list and the picker: a seller is shown the customer and never the workshop.</summary>
    [RequiresDockerFact]
    public async Task TheListAndThePicker_ShowASellerTheCustomersOnly()
    {
        var tenant = await SeedAsync();

        Assert.Equal(["Mehmet Demir"], await ListedAsync(tenant.Seller, role: null));
        Assert.Equal(["Ahmet Atölye", "Mehmet Demir"], await ListedAsync(Owner, role: null));
        Assert.Equal(["Ahmet Atölye", "Mehmet Demir"], await ListedAsync(tenant.Officer, role: null));
        Assert.Equal(["Ahmet Atölye"], await ListedAsync(Owner, CounterpartyRole.Workshop));

        // Asking for the workshops by name gets a seller nothing, not a refusal that confirms there are some.
        Assert.Empty(await ListedAsync(tenant.Seller, CounterpartyRole.Workshop));

        // The two lists the screens draw: the customers' holds no supplier, the suppliers' no customer.
        Assert.Equal(["Mehmet Demir"], await ListedAsync(Owner, CounterpartyRole.Customer));
        Assert.Equal(["Ahmet Atölye"], await ListedAsync(Owner, role: null, suppliersOnly: true));
        Assert.Equal(["Ahmet Atölye"], await ListedAsync(tenant.Officer, role: null, suppliersOnly: true));
        Assert.Empty(await ListedAsync(tenant.Seller, role: null, suppliersOnly: true));

        Assert.Equal(["Ahmet Atölye"], await FoundAsync(Owner, "Ahmet", suppliersOnly: true));
        Assert.Equal(["Ahmet Atölye"], await FoundAsync(Owner, "Ahmet", suppliersOnly: false));
        Assert.Empty(await FoundAsync(Owner, "Mehmet", suppliersOnly: true));
        Assert.Empty(await FoundAsync(tenant.Seller, "Ahmet", suppliersOnly: true));
        Assert.Empty(await FoundAsync(tenant.Seller, "Ahmet", suppliersOnly: false));
        Assert.Equal(["Mehmet Demir"], await FoundAsync(tenant.Seller, "Mehmet", suppliersOnly: false));
    }

    /// <summary>
    /// The card, its ledger, its statement and its standing: to a seller the workshop reads exactly as
    /// a card that does not exist does.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheWorkshopsCardAndAccount_ReadAsNotFound_ToASeller()
    {
        var tenant = await SeedAsync();
        var from = Morning.AddDays(-30);
        var to = Morning.AddDays(1);

        await using var asSeller = fixture.CreateContext(tenant.Seller);

        var card = await new GetCounterpartyByIdQueryHandler(
            asSeller,
            tenant.Seller,
            new FixedTimeProvider(Morning)
        ).Handle(new GetCounterpartyByIdQuery(tenant.WorkshopId), CancellationToken.None);
        var entries = await new GetCurrentAccountEntriesQueryHandler(
            asSeller,
            tenant.Seller,
            new SaleInvoiceBadges(asSeller, tenant.Seller)
        ).Handle(new GetCurrentAccountEntriesQuery { CounterpartyId = tenant.WorkshopId }, CancellationToken.None);
        var statement = await StatementLoader.LoadAsync(
            asSeller,
            tenant.Seller,
            tenant.WorkshopId,
            SettlementUnit.PureGoldGram,
            from,
            to,
            CancellationToken.None
        );
        var standing = await new GetCounterpartyCreditStandingQueryHandler(asSeller, tenant.Seller).Handle(
            new GetCounterpartyCreditStandingQuery { CounterpartyId = tenant.WorkshopId },
            CancellationToken.None
        );

        Assert.Equal(CounterpartyErrors.NotFound(tenant.WorkshopId).Code, card.Error.Code);
        Assert.Equal(CurrentAccountErrors.NotFound(tenant.WorkshopId).Code, entries.Error.Code);
        Assert.Equal(CounterpartyErrors.NotFound(tenant.WorkshopId).Code, statement.Error.Code);
        // No account is an answer the counter can use, and it is the one a hidden account gives too.
        Assert.Empty(standing.Value.Balances);

        // The same four as the owner: the card is there, and so is the 750 g.
        await using var asOwner = fixture.CreateContext(Owner);

        var ownersCard = await new GetCounterpartyByIdQueryHandler(
            asOwner,
            Owner,
            new FixedTimeProvider(Morning)
        ).Handle(new GetCounterpartyByIdQuery(tenant.WorkshopId), CancellationToken.None);
        var ownersStatement = await StatementLoader.LoadAsync(
            asOwner,
            Owner,
            tenant.WorkshopId,
            SettlementUnit.PureGoldGram,
            from,
            to,
            CancellationToken.None
        );

        Assert.Equal(CounterpartyRole.Workshop, ownersCard.Value.Role);
        Assert.Equal(-750.00m, ownersStatement.Value.Statement.ClosingBalance);

        // And the customer's own card is the seller's to read, as it always was.
        var counterpartiesCard = await new GetCounterpartyByIdQueryHandler(
            asSeller,
            tenant.Seller,
            new FixedTimeProvider(Morning)
        ).Handle(new GetCounterpartyByIdQuery(tenant.CounterpartyId), CancellationToken.None);

        Assert.Equal(CounterpartyRole.Customer, counterpartiesCard.Value.Role);
    }

    /// <summary>
    /// The balance list and its totals: a seller's list has no workshop on it, and its totals carry
    /// nothing the tenant owes one — under any filter.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheBalanceListAndItsTotals_LeaveTheWorkshopOut_ForASeller()
    {
        var tenant = await SeedAsync();

        Assert.Equal(["Mehmet Demir"], await BalanceRowsAsync(tenant.Seller, role: null));
        Assert.Empty(await BalanceRowsAsync(tenant.Seller, CounterpartyRole.Workshop));

        var sellers = await TotalsAsync(tenant.Seller, role: null);
        Assert.Equal(new CurrentAccountBalanceTotalDto(SettlementUnit.TRY, 5_000.00m, 0m), Assert.Single(sellers));

        // The owner's book: who to call and whom to pay, never netted, never across units.
        Assert.Equal(["Ahmet Atölye", "Mehmet Demir"], (await BalanceRowsAsync(Owner, role: null)).Order());

        Assert.Equal(
            [
                new CurrentAccountBalanceTotalDto(SettlementUnit.TRY, 5_000.00m, 0m),
                new CurrentAccountBalanceTotalDto(SettlementUnit.PureGoldGram, 0m, 750.00m),
            ],
            await TotalsAsync(Owner, role: null)
        );

        // "Atölyelere toplam borcum": the list narrowed to workshops, and the one line above it.
        Assert.Equal(["Ahmet Atölye"], await BalanceRowsAsync(Owner, CounterpartyRole.Workshop));
        Assert.Equal(
            new CurrentAccountBalanceTotalDto(SettlementUnit.PureGoldGram, 0m, 750.00m),
            Assert.Single(await TotalsAsync(Owner, CounterpartyRole.Workshop))
        );
    }

    /// <summary>
    /// A seller can neither post to the workshop's account nor file a card as a supplier's, and a card
    /// goods were bought from cannot be turned back into a customer's — which would publish its
    /// statement to the counter.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheRole_IsTheOwnersToSet_AndIsLockedOnceGoodsWereBought()
    {
        var tenant = await SeedAsync();

        await using (var asSeller = fixture.CreateContext(tenant.Seller))
        {
            // Money over the counter is the one thing a seller may post to an account, into the kasa
            // they work — so it is the posting that has to be refused by the card, not by their role.
            var posted = await new PostCurrentAccountEntryCommandHandler(
                asSeller,
                tenant.Seller,
                new VaultPosting(asSeller),
                new FixedTimeProvider(Morning),
                FakeScreening.Passing(),
                new LiraValuation(new StubExchangeRateService(null)),
                IdentificationGates.For(asSeller, new FixedTimeProvider(Morning))
            ).Handle(
                new PostCurrentAccountEntryCommand(
                    tenant.WorkshopId,
                    SettlementUnit.TRY,
                    100m,
                    CurrentAccountEntryType.Collection,
                    Direction: null,
                    OccurredAt: null,
                    VaultId: tenant.KasaId,
                    Description: null
                ),
                CancellationToken.None
            );
            Assert.Equal(CounterpartyErrors.NotFound(tenant.WorkshopId).Code, posted.Error.Code);

            var created = await new CreateCounterpartyCommandHandler(
                asSeller,
                tenant.Seller,
                new FixedTimeProvider(Morning),
                FakeScreening.Passing(),
                NullLogger<CreateCounterpartyCommandHandler>.Instance
            ).Handle(Card("Yeni Atölye", CounterpartyRole.Workshop), CancellationToken.None);
            Assert.Equal(CounterpartyErrors.RoleIsSupervised.Code, created.Error.Code);

            // A seller may still add the customer in front of them.
            var counterparty = await new CreateCounterpartyCommandHandler(
                asSeller,
                tenant.Seller,
                new FixedTimeProvider(Morning),
                FakeScreening.Passing(),
                NullLogger<CreateCounterpartyCommandHandler>.Instance
            ).Handle(Card("Ayşe Yılmaz", CounterpartyRole.Customer), CancellationToken.None);
            Assert.True(counterparty.IsSuccess, counterparty.IsFailure ? counterparty.Error.Code : null);

            var promoted = await new UpdateCounterpartyCommandHandler(
                asSeller,
                tenant.Seller,
                FakeScreening.Passing(),
                NullLogger<UpdateCounterpartyCommandHandler>.Instance
            ).Handle(Edit(tenant.CounterpartyId, "Mehmet Demir", CounterpartyRole.Wholesaler), CancellationToken.None);
            Assert.Equal(CounterpartyErrors.RoleIsSupervised.Code, promoted.Error.Code);

            // The workshop's card is not there for a seller to edit at all.
            var edited = await new UpdateCounterpartyCommandHandler(
                asSeller,
                tenant.Seller,
                FakeScreening.Passing(),
                NullLogger<UpdateCounterpartyCommandHandler>.Instance
            ).Handle(Edit(tenant.WorkshopId, "Ahmet Atölye", CounterpartyRole.Workshop), CancellationToken.None);
            Assert.Equal(CounterpartyErrors.NotFound(tenant.WorkshopId).Code, edited.Error.Code);
        }

        await using var asOwner = fixture.CreateContext(Owner);

        // Between the two supplier roles nothing is published.
        var relabelled = await new UpdateCounterpartyCommandHandler(
            asOwner,
            Owner,
            FakeScreening.Passing(),
            NullLogger<UpdateCounterpartyCommandHandler>.Instance
        ).Handle(Edit(tenant.WorkshopId, "Ahmet Atölye", CounterpartyRole.Wholesaler), CancellationToken.None);
        Assert.True(relabelled.IsSuccess, relabelled.IsFailure ? relabelled.Error.Code : null);

        var demoted = await new UpdateCounterpartyCommandHandler(
            asOwner,
            Owner,
            FakeScreening.Passing(),
            NullLogger<UpdateCounterpartyCommandHandler>.Instance
        ).Handle(Edit(tenant.WorkshopId, "Ahmet Atölye", CounterpartyRole.Customer), CancellationToken.None);
        Assert.Equal(CounterpartyErrors.RoleLockedByPurchases.Code, demoted.Error.Code);
    }

    private static CreateCounterpartyCommand Card(string name, CounterpartyRole role) =>
        new(name, CounterpartyType.Individual, role, null, null, null, null, null, null, null, null, false, null);

    private static UpdateCounterpartyCommand Edit(int id, string name, CounterpartyRole role) =>
        new(id, name, CounterpartyType.Individual, role, null, null, null, null, null, null, null, null, null);

    private async Task<List<string>> ListedAsync(
        FakeCurrentUser asUser,
        CounterpartyRole? role,
        bool suppliersOnly = false
    )
    {
        await using var db = fixture.CreateContext(asUser);

        var page = await new GetCounterpartiesQueryHandler(db, asUser).Handle(
            new GetCounterpartiesQuery
            {
                Role = role,
                SuppliersOnly = suppliersOnly,
                PageSize = 50,
            },
            CancellationToken.None
        );

        return [.. page.Value.Items.Select(c => c.FullName).Order()];
    }

    private async Task<List<string>> FoundAsync(FakeCurrentUser asUser, string term, bool suppliersOnly)
    {
        await using var db = fixture.CreateContext(asUser);

        var found = await new SearchCounterpartiesQueryHandler(db, asUser).Handle(
            new SearchCounterpartiesQuery(term, SuppliersOnly: suppliersOnly),
            CancellationToken.None
        );

        return [.. found.Value.Select(c => c.FullName)];
    }

    private async Task<List<string>> BalanceRowsAsync(FakeCurrentUser asUser, CounterpartyRole? role)
    {
        await using var db = fixture.CreateContext(asUser);

        var page = await new GetCurrentAccountBalancesQueryHandler(db, asUser, new FixedTimeProvider(Morning)).Handle(
            new GetCurrentAccountBalancesQuery { Role = role, PageSize = 50 },
            CancellationToken.None
        );

        return [.. page.Value.Items.Select(row => row.CounterpartyFullName)];
    }

    private async Task<IReadOnlyList<CurrentAccountBalanceTotalDto>> TotalsAsync(
        FakeCurrentUser asUser,
        CounterpartyRole? role
    )
    {
        await using var db = fixture.CreateContext(asUser);

        var totals = await new GetCurrentAccountBalanceTotalsQueryHandler(db, asUser).Handle(
            new GetCurrentAccountBalanceTotalsQuery { Role = role },
            CancellationToken.None
        );

        return totals.Value;
    }
}
