using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.Stores.CreateStore;
using KuyumSmart.Application.Stores.DeleteStore;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultOptions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Every store has a kasa its sellers work without being assigned to it, and money settling a debt
/// lands in it — or in a bank account named for a havale.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because every claim here is about SQL: the access rule is an
/// expression composed into each query, one-kasa-per-store is a filtered unique index, and the
/// deposit is a row the drawer's balance moves by.</para>
///
/// <para>Two stores, Avcılar and Kadıköy, each with its kasa; a TRY account at Garanti; one customer
/// with a current account. The seller belongs to Avcılar and is assigned to nothing.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class StoreKasaTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Morning = new(2026, 9, 22, 9, 0, 0, TimeSpan.Zero);

    private sealed record Seeded(
        int AvcilarId,
        int KadikoyId,
        int AvcilarKasaId,
        int KadikoyKasaId,
        int BankId,
        int CounterpartyId,
        FakeCurrentUser AvcilarSeller
    );

    /// <summary>What a translation file answers for the kasa's name; every other key echoes back.</summary>
    private sealed class KasaTemplate : ILocalizer
    {
        public string this[Error error] => error.DeveloperMessage;
        public string this[string key, string fallback] => this[key];
        public string this[string key] => key == StoreKasa.NameKey ? "{0} Kasası" : key;

        public string Format(string key, params ReadOnlySpan<object?> args) => key;
    }

    private async Task<Seeded> SeedAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.Counterparties.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Vaults.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.IgnoreQueryFilters().ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var seller = await CounterSeller.EnsureAsync(db);

        var avcilar = new Store { TenantId = Tenant, Name = "Avcılar" };
        var kadikoy = new Store { TenantId = Tenant, Name = "Kadıköy" };
        db.Stores.AddRange(avcilar, kadikoy);
        await db.SaveChangesAsync();

        var avcilarKasa = Vault.OpenStoreDefault(avcilar, "Avcılar Kasası");
        var kadikoyKasa = Vault.OpenStoreDefault(kadikoy, "Kadıköy Kasası");
        var bank = Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY);
        bank.TenantId = Tenant;
        db.Vaults.AddRange(avcilarKasa, kadikoyKasa, bank);

        var counterparty = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
        };
        db.Counterparties.Add(counterparty);
        await db.SaveChangesAsync();

        var account = CurrentAccount.Open(counterparty.Id);
        account.TenantId = Tenant;
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();

        return new Seeded(
            avcilar.Id,
            kadikoy.Id,
            avcilarKasa.Id,
            kadikoyKasa.Id,
            bank.Id,
            counterparty.Id,
            new FakeCurrentUser
            {
                Role = seller.Role,
                UserId = seller.UserId,
                StoreId = avcilar.Id,
            }
        );
    }

    /// <summary>
    /// Clears what this class writes that holds a customer or a drawer in place — before each test and
    /// after it, because the neighbours on this container delete both without clearing these first.
    /// </summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultTransferItems.ExecuteDeleteAsync();
        await db.VaultTransfers.ExecuteDeleteAsync();
        await db.CurrentAccountEntries.ExecuteDeleteAsync();
        await db.CurrentAccounts.ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
    }

    /// <summary>A context that soft-deletes, as production's does — the fixture's only stamps tenants.</summary>
    private ApplicationDbContext SoftDeletingContext(ICurrentUser user) =>
        new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(fixture.ConnectionString)
                .AddInterceptors(
                    new TenantEntityInterceptor(TestDataScope.Of(user)),
                    new SoftDeleteInterceptor(TimeProvider.System, user)
                )
                .Options,
            TestDataScope.Of(user)
        );

    private async Task<Result<int>> CollectAsync(ICurrentUser user, int counterpartyId, int vaultId, decimal amount)
    {
        await using var context = fixture.CreateContext(user);

        var handler = new PostCurrentAccountEntryCommandHandler(
            context,
            user,
            new VaultPosting(context),
            new FixedTimeProvider(Morning),
            FakeScreening.Passing(),
            new LiraValuation(new StubExchangeRateService(null)),
            IdentificationGates.For(context, new FixedTimeProvider(Morning))
        );

        return await handler.Handle(
            new PostCurrentAccountEntryCommand(
                counterpartyId,
                SettlementUnit.TRY,
                amount,
                CurrentAccountEntryType.Collection,
                Direction: null,
                OccurredAt: Morning,
                vaultId,
                Description: null
            ),
            CancellationToken.None
        );
    }

    private async Task<decimal> LiraInAsync(int vaultId)
    {
        await using var db = fixture.CreateContext();

        return await db
            .VaultBalances.Where(b =>
                b.VaultId == vaultId && b.Kind == ValuableKind.Cash && b.Currency == SettlementUnit.TRY
            )
            .Select(b => b.Quantity)
            .SingleOrDefaultAsync();
    }

    [RequiresDockerFact]
    public async Task ASeller_CollectsIntoTheirStoresKasa_WithoutBeingAssignedToIt()
    {
        var tenant = await SeedAsync();

        try
        {
            var result = await CollectAsync(
                tenant.AvcilarSeller,
                tenant.CounterpartyId,
                tenant.AvcilarKasaId,
                100_000m
            );

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            Assert.Equal(100_000m, await LiraInAsync(tenant.AvcilarKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ASeller_IsRefusedAnotherStoresKasa_AndNothingIsWritten()
    {
        var tenant = await SeedAsync();

        try
        {
            var result = await CollectAsync(
                tenant.AvcilarSeller,
                tenant.CounterpartyId,
                tenant.KadikoyKasaId,
                100_000m
            );

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.NotAssigned.Code, result.Error.Code);

            await using var db = fixture.CreateContext();
            Assert.False(await db.CurrentAccountEntries.AnyAsync());
            Assert.Equal(0m, await LiraInAsync(tenant.KadikoyKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ASeller_RecordsAHavaleInTheBankAccountItReached_WithoutBeingAssigned()
    {
        // The tenant's choice: a seller may name the account a havale landed in, the way a card tender
        // names one, and still never reads what is in it.
        var tenant = await SeedAsync();

        try
        {
            var result = await CollectAsync(tenant.AvcilarSeller, tenant.CounterpartyId, tenant.BankId, 40_000m);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            Assert.Equal(40_000m, await LiraInAsync(tenant.BankId));
            Assert.Equal(0m, await LiraInAsync(tenant.AvcilarKasaId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AClosedBankAccount_TakesNoHavale()
    {
        var tenant = await SeedAsync();

        try
        {
            await using (var db = fixture.CreateContext())
            {
                await db
                    .Vaults.Where(v => v.Id == tenant.BankId)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.IsActive, false));
            }

            var result = await CollectAsync(tenant.AvcilarSeller, tenant.CounterpartyId, tenant.BankId, 40_000m);

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.Inactive.Code, result.Error.Code);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheCounter_PostsNoCorrection_AndAManagerDoes()
    {
        // The endpoint admits the counter for money taken and paid; a balance moved with no money
        // changing hands stays supervised.
        var tenant = await SeedAsync();

        async Task<Result<int>> CorrectAsync(ICurrentUser user)
        {
            await using var context = fixture.CreateContext(user);

            return await new PostCurrentAccountEntryCommandHandler(
                context,
                user,
                new VaultPosting(context),
                new FixedTimeProvider(Morning),
                FakeScreening.Passing(),
                new LiraValuation(new StubExchangeRateService(null)),
                IdentificationGates.For(context, new FixedTimeProvider(Morning))
            ).Handle(
                new PostCurrentAccountEntryCommand(
                    tenant.CounterpartyId,
                    SettlementUnit.TRY,
                    250m,
                    CurrentAccountEntryType.Adjustment,
                    LedgerDirection.Credit,
                    OccurredAt: Morning,
                    VaultId: null,
                    Description: null
                ),
                CancellationToken.None
            );
        }

        try
        {
            var bySeller = await CorrectAsync(tenant.AvcilarSeller);

            Assert.True(bySeller.IsFailure);
            Assert.Equal(CurrentAccountErrors.CorrectionIsSupervised.Code, bySeller.Error.Code);

            var byManager = await CorrectAsync(new FakeCurrentUser());

            Assert.True(byManager.IsSuccess, byManager.IsFailure ? byManager.Error.Code : null);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheCounter_PostsNoHasGramEntry_AndAManagerDoes()
    {
        // A has gram collection names no drawer, so it settles a debt with nothing arriving anywhere a
        // count can find — a correction in all but name, and supervised like one.
        var tenant = await SeedAsync();

        async Task<Result<int>> CollectHasAsync(ICurrentUser user)
        {
            await using var context = fixture.CreateContext(user);

            return await new PostCurrentAccountEntryCommandHandler(
                context,
                user,
                new VaultPosting(context),
                new FixedTimeProvider(Morning),
                FakeScreening.Passing(),
                new LiraValuation(new StubExchangeRateService(7_000m)),
                IdentificationGates.For(context, new FixedTimeProvider(Morning))
            ).Handle(
                new PostCurrentAccountEntryCommand(
                    tenant.CounterpartyId,
                    SettlementUnit.PureGoldGram,
                    5m,
                    CurrentAccountEntryType.Collection,
                    Direction: null,
                    OccurredAt: Morning,
                    VaultId: null,
                    Description: null
                ),
                CancellationToken.None
            );
        }

        try
        {
            var bySeller = await CollectHasAsync(tenant.AvcilarSeller);

            Assert.True(bySeller.IsFailure);
            Assert.Equal(CurrentAccountErrors.MetalEntryIsSupervised.Code, bySeller.Error.Code);

            var byManager = await CollectHasAsync(new FakeCurrentUser());

            Assert.True(byManager.IsSuccess, byManager.IsFailure ? byManager.Error.Code : null);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ThePicker_OffersTheKasaAsTheirs_AndAnotherDrawerInTheStoreAsNot()
    {
        var tenant = await SeedAsync();

        await using (var db = fixture.CreateContext())
        {
            var vitrin = Vault.OpenDrawer("Vitrin", tenant.AvcilarId);
            vitrin.TenantId = Tenant;
            db.Vaults.Add(vitrin);
            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext(tenant.AvcilarSeller);
        var options = (
            await new GetVaultOptionsQueryHandler(context, tenant.AvcilarSeller).Handle(
                new GetVaultOptionsQuery(),
                CancellationToken.None
            )
        ).Value;

        var kasa = Assert.Single(options, o => o.Id == tenant.AvcilarKasaId);
        Assert.True(kasa.CanWork);
        Assert.True(kasa.IsStoreDefault);

        var other = Assert.Single(options, o => o.Name == "Vitrin");
        Assert.False(other.CanWork);
        Assert.False(other.IsStoreDefault);

        // Narrowed to the seller's own store: Kadıköy's kasa is not even named.
        Assert.DoesNotContain(options, o => o.Id == tenant.KadikoyKasaId);
    }

    [RequiresDockerFact]
    public async Task OpeningAStore_OpensItsKasa()
    {
        await SeedAsync();

        var admin = new FakeCurrentUser();
        await using var context = fixture.CreateContext(admin);

        var result = await new CreateStoreCommandHandler(context, admin, new KasaTemplate()).Handle(
            new CreateStoreCommand("Bakırköy", Description: null),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);

        await using var db = fixture.CreateContext();
        var kasa = await db.Vaults.SingleAsync(v => v.StoreId == result.Value);

        Assert.Equal("Bakırköy Kasası", kasa.Name);
        Assert.True(kasa.IsStoreDefault);
        Assert.True(kasa.IsActive);
        Assert.Equal(VaultKind.Drawer, kasa.Kind);
        Assert.Equal(Tenant, kasa.TenantId);
    }

    [RequiresDockerFact]
    public async Task AKasaNameADrawerAlreadyHas_IsNumbered()
    {
        // A tenant that hand-named a drawer after the branch before kasas existed: the store still opens,
        // and its kasa takes the next free name rather than failing on the unique name index.
        var tenant = await SeedAsync();

        await using (var db = fixture.CreateContext())
        {
            var named = Vault.OpenDrawer("Bakırköy Kasası", tenant.AvcilarId);
            named.TenantId = Tenant;
            db.Vaults.Add(named);
            await db.SaveChangesAsync();
        }

        var admin = new FakeCurrentUser();
        await using var context = fixture.CreateContext(admin);

        var result = await new CreateStoreCommandHandler(context, admin, new KasaTemplate()).Handle(
            new CreateStoreCommand("Bakırköy", Description: null),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);

        await using var read = fixture.CreateContext();
        Assert.Equal("Bakırköy Kasası (2)", (await read.Vaults.SingleAsync(v => v.StoreId == result.Value)).Name);
    }

    [RequiresDockerFact]
    public async Task AStoreHasOneKasa()
    {
        var tenant = await SeedAsync();

        await using var db = fixture.CreateContext();
        var avcilar = await db.Stores.SingleAsync(s => s.Id == tenant.AvcilarId);

        db.Vaults.Add(Vault.OpenStoreDefault(avcilar, "İkinci Kasa"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [RequiresDockerFact]
    public async Task AStoreWhoseKasaHoldsMoney_CannotBeDeleted()
    {
        var tenant = await SeedAsync();

        try
        {
            Assert.True(
                (
                    await CollectAsync(tenant.AvcilarSeller, tenant.CounterpartyId, tenant.AvcilarKasaId, 5_000m)
                ).IsSuccess
            );

            var admin = new FakeCurrentUser();
            await using var context = SoftDeletingContext(admin);

            var result = await new DeleteStoreCommandHandler(context, admin).Handle(
                new DeleteStoreCommand(tenant.AvcilarId),
                CancellationToken.None
            );

            Assert.True(result.IsFailure);
            Assert.Equal(StoreErrors.VaultsNotEmpty.Code, result.Error.Code);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AStoreWithATransferStillOnItsWay_CannotBeDeleted()
    {
        // ₺1.000 left Kadıköy's kasa for its vitrin and nobody has taken it yet. Both drawers read empty,
        // and deleting them would leave a transfer nobody can accept or send back.
        var tenant = await SeedAsync();

        try
        {
            await using (var db = fixture.CreateContext())
            {
                var vitrin = Vault.OpenDrawer("Vitrin", tenant.KadikoyId);
                vitrin.TenantId = Tenant;
                db.Vaults.Add(vitrin);
                await db.SaveChangesAsync();

                var transfer = VaultTransfer.Start(
                    tenant.KadikoyKasaId,
                    vitrin.Id,
                    Morning,
                    "Vitrine",
                    [VaultTransferItem.Create(ValuableRef.Cash(SettlementUnit.TRY), 1_000m)]
                );
                transfer.TenantId = Tenant;
                db.VaultTransfers.Add(transfer);
                await db.SaveChangesAsync();
            }

            var admin = new FakeCurrentUser();
            await using var context = SoftDeletingContext(admin);

            var result = await new DeleteStoreCommandHandler(context, admin).Handle(
                new DeleteStoreCommand(tenant.KadikoyId),
                CancellationToken.None
            );

            Assert.True(result.IsFailure);
            Assert.Equal(StoreErrors.TransferPending.Code, result.Error.Code);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task DeletingAnEmptyStore_TakesItsKasaWithIt()
    {
        var tenant = await SeedAsync();

        var admin = new FakeCurrentUser();
        await using (var context = SoftDeletingContext(admin))
        {
            var result = await new DeleteStoreCommandHandler(context, admin).Handle(
                new DeleteStoreCommand(tenant.KadikoyId),
                CancellationToken.None
            );

            Assert.True(result.IsSuccess);
        }

        // Soft-deleted, both: gone from every list, still there for the history that names them.
        await using var db = fixture.CreateContext();
        Assert.False(await db.Vaults.AnyAsync(v => v.Id == tenant.KadikoyKasaId));
        Assert.True(await db.Vaults.IgnoreQueryFilters().AnyAsync(v => v.Id == tenant.KadikoyKasaId && v.IsDeleted));
        Assert.True(await db.Vaults.AnyAsync(v => v.Id == tenant.AvcilarKasaId));
    }
}
