using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// The identification gate against a real server: the threshold, the verification that satisfies it, and the
/// linked-transaction question that earlier transactions of the same customer raise.
/// </summary>
/// <remarks>
/// Every test has a tenant of its own, and removes what it seeded: the neighbours on this container delete cards,
/// drawers and stores, and none of them can go while an identification or a fiş still points at it.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class IdentificationGateTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly List<int> _tenants = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext();
        foreach (var tenant in _tenants)
        {
            await db.CurrentAccountEntries.IgnoreQueryFilters().Where(e => e.TenantId == tenant).ExecuteDeleteAsync();
            await db.SaleDocuments.IgnoreQueryFilters().Where(d => d.TenantId == tenant).ExecuteDeleteAsync();
            await db.IdentityVerifications.IgnoreQueryFilters().Where(v => v.TenantId == tenant).ExecuteDeleteAsync();
            await db.CurrentAccounts.IgnoreQueryFilters().Where(a => a.TenantId == tenant).ExecuteDeleteAsync();
            await db.Counterparties.IgnoreQueryFilters().Where(c => c.TenantId == tenant).ExecuteDeleteAsync();
            await db.Vaults.IgnoreQueryFilters().Where(v => v.TenantId == tenant).ExecuteDeleteAsync();
            await db.Stores.IgnoreQueryFilters().Where(s => s.TenantId == tenant).ExecuteDeleteAsync();
        }
    }

    private async Task<(int Tenant, int Card)> TenantWithACardAsync(CounterpartyRole role = CounterpartyRole.Customer)
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        _tenants.Add(tenant);

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        var card = new Counterparty
        {
            TenantId = tenant,
            FullName = "Ahmet Örnek",
            Type = CounterpartyType.Individual,
            Role = role,
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();

        var account = CurrentAccount.Open(card.Id);
        account.TenantId = tenant;
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();
        return (tenant, card.Id);
    }

    private static IdentificationGate Gate(ApplicationDbContext db) =>
        new(db, new FixedTimeProvider(Now), Options.Create(new IdentificationOptions()));

    private ApplicationDbContext Db(int tenant) => fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));

    private static IdentificationRequest Fis(
        int? card,
        decimal amount,
        TransactionSide side = TransactionSide.Gave,
        int? verificationId = null,
        LinkedAnswer? answer = null
    ) => new(card, IdentifiedSource.Fis, side, amount, Now, verificationId, answer);

    private async Task<int> VerificationAsync(int tenant, int card, TimeSpan age)
    {
        await using var db = Db(tenant);
        var verification = IdentityVerification.Record(
            tenant,
            card,
            "{}",
            IdentificationMethod.HandwrittenForm,
            [0xFF, 0xD8, 0xFF],
            "image/jpeg",
            PrivacyVersion,
            1,
            "Ayşe",
            Now - age
        );
        db.IdentityVerifications.Add(verification);
        await db.SaveChangesAsync();
        return verification.Id;
    }

    private const string PrivacyVersion = "2026-10-12";

    /// <summary>An earlier fiş of the card: its value in lira, its side, how long ago, and whether it was identified.</summary>
    private async Task SeedFisAsync(
        int tenant,
        int card,
        decimal amount,
        TransactionSide side,
        TimeSpan ago,
        int? verificationId = null,
        bool cancelled = false
    )
    {
        await using var db = Db(tenant);
        var vault = await db.Vaults.FirstOrDefaultAsync();
        if (vault is null)
        {
            var store = new Store { TenantId = tenant, Name = "Şube" };
            db.Stores.Add(store);
            await db.SaveChangesAsync();
            vault = Vault.OpenDrawer("Kasa", store.Id);
            vault.TenantId = tenant;
            db.Vaults.Add(vault);
            await db.SaveChangesAsync();
        }

        var fis = SaleDocument.Complete(
            $"G{Guid.NewGuid():N}"[..14],
            vault.StoreId!.Value,
            vault.Id,
            card,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            items: [],
            tenders: [],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(Now - ago, null, "Ayşe"),
            new IdentificationStamp(amount, side, 370_000m, null, verificationId)
        );
        fis.TenantId = tenant;
        if (cancelled)
            fis.Cancel(Now, null, "Ayşe");
        db.SaleDocuments.Add(fis);
        await db.SaveChangesAsync();
    }

    private async Task SeedEntryAsync(
        int tenant,
        int card,
        CurrentAccountEntryType type,
        decimal amountTry,
        TimeSpan ago
    )
    {
        await using var db = Db(tenant);
        var account = await db.CurrentAccounts.SingleAsync(a => a.CounterpartyId == card);
        var entry = CurrentAccountEntry.Create(
            account.Id,
            SettlementUnit.TRY,
            amountTry,
            type,
            new CurrentAccountEntryContext(Now - ago, null, "Ayşe", CurrentAccountSourceKind.Manual, null, null, null),
            null
        );
        entry.TenantId = tenant;
        entry.StampIdentification(new IdentificationStamp(amountTry, TransactionSide.Received, 370_000m, null, null));
        db.CurrentAccountEntries.Add(entry);
        await db.SaveChangesAsync();
    }

    private static IdentificationDemand DemandOf(Error error) =>
        Assert.IsType<IdentificationDemand>(error.Extensions!["identification"]);

    [RequiresDockerFact]
    public async Task UnderTheThreshold_WithNoHistory_Passes()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await using var db = Db(tenant);

        var passed = await Gate(db).CheckAsync(Fis(card, 100_000m), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Equal(new IdentificationStamp(100_000m, TransactionSide.Gave, 370_000m, null, null), passed.Value.Stamp);
    }

    [RequiresDockerFact]
    public async Task AtTheThreshold_WithoutAVerification_DemandsOne()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await using var db = Db(tenant);

        var refused = await Gate(db).CheckAsync(Fis(card, 370_000m), CancellationToken.None);

        Assert.Equal("Identification.Required", refused.Error.Code);
        var demand = DemandOf(refused.Error);
        Assert.Equal(
            (370_000m, 370_000m, IdentificationReason.Amount),
            (demand.ThresholdTry, demand.AmountTry, demand.Reason)
        );
        Assert.Empty(demand.Linked);
    }

    [RequiresDockerFact]
    public async Task AtTheThreshold_WithoutACustomer_IsRefused()
    {
        var (tenant, _) = await TenantWithACardAsync();
        await using var db = Db(tenant);

        var refused = await Gate(db).CheckAsync(Fis(null, 400_000m), CancellationToken.None);

        Assert.Equal("Identification.CustomerRequired", refused.Error.Code);
    }

    private async Task SwitchMasakOffAsync(int tenant)
    {
        await using var db = Db(tenant);
        db.TenantSettings.Add(new TenantSettings { TenantId = tenant, ComplianceEnabled = false });
        await db.SaveChangesAsync();
    }

    [RequiresDockerFact]
    public async Task MasakOff_AtTheThreshold_WithoutACustomer_Passes()
    {
        var (tenant, _) = await TenantWithACardAsync();
        await SwitchMasakOffAsync(tenant);
        await using var db = Db(tenant);

        var passed = await Gate(db).CheckAsync(Fis(null, 400_000m), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Null(passed.Value.Stamp.VerificationId);
    }

    [RequiresDockerFact]
    public async Task MasakOff_AtTheThreshold_WithACustomer_AsksForNothing()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await SwitchMasakOffAsync(tenant);
        await using var db = Db(tenant);

        Assert.False(await Gate(db).AppliesToAsync(card, CancellationToken.None));
        var passed = await Gate(db).CheckAsync(Fis(card, 400_000m), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsMasakOff_LeavesThisTenantAsked()
    {
        var (tenant, _) = await TenantWithACardAsync();
        var (other, _) = await TenantWithACardAsync();
        await SwitchMasakOffAsync(other);
        await using var db = Db(tenant);

        var refused = await Gate(db).CheckAsync(Fis(null, 400_000m), CancellationToken.None);

        Assert.Equal("Identification.CustomerRequired", refused.Error.Code);
    }

    [RequiresDockerFact]
    public async Task AtTheThreshold_WithAFreshVerification_PassesAndHandsItBack()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(5));
        await using var db = Db(tenant);

        var passed = await Gate(db)
            .CheckAsync(Fis(card, 400_000m, verificationId: verificationId), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Equal(verificationId, passed.Value.Stamp.VerificationId);
        Assert.Equal(400_000m, passed.Value.Stamp.AmountTry);
    }

    [RequiresDockerFact]
    public async Task AnOldVerification_IsUnusable()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(31));
        await using var db = Db(tenant);

        var refused = await Gate(db)
            .CheckAsync(Fis(card, 400_000m, verificationId: verificationId), CancellationToken.None);

        Assert.Equal("Identification.VerificationUnusable", refused.Error.Code);
        Assert.Equal(400_000m, DemandOf(refused.Error).AmountTry);
    }

    [RequiresDockerFact]
    public async Task AVerificationForAnotherCard_IsUnusable()
    {
        var (tenant, card) = await TenantWithACardAsync();
        int otherCard;
        await using (var seed = Db(tenant))
        {
            var other = new Counterparty
            {
                TenantId = tenant,
                FullName = "Başka Müşteri",
                Type = CounterpartyType.Individual,
            };
            seed.Counterparties.Add(other);
            await seed.SaveChangesAsync();
            otherCard = other.Id;
        }

        var verificationId = await VerificationAsync(tenant, otherCard, TimeSpan.FromMinutes(1));
        await using var db = Db(tenant);

        var refused = await Gate(db)
            .CheckAsync(Fis(card, 400_000m, verificationId: verificationId), CancellationToken.None);

        Assert.Equal("Identification.VerificationUnusable", refused.Error.Code);
    }

    [RequiresDockerFact]
    public async Task AUsedVerification_IsUnusable()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(1));
        await using (var use = Db(tenant))
        {
            var first = await Gate(use)
                .CheckAsync(Fis(card, 400_000m, verificationId: verificationId), CancellationToken.None);
            var spent = await Gate(use).SpendAsync(first.Value, card, IdentifiedSource.Fis, 42, CancellationToken.None);
            Assert.True(spent.IsSuccess);
        }

        await using var db = Db(tenant);

        var refused = await Gate(db)
            .CheckAsync(Fis(card, 400_000m, verificationId: verificationId), CancellationToken.None);

        Assert.Equal("Identification.VerificationUnusable", refused.Error.Code);
        await using var read = Db(tenant);
        Assert.Equal(42, (await read.IdentityVerifications.SingleAsync(v => v.Id == verificationId)).SaleDocumentId);
    }

    [RequiresDockerFact]
    public async Task TwoTransactionsThatBothPassedTheGate_SpendTheVerificationOnce()
    {
        // The race: both read the verification as usable before either spent it. Which of them gets it is the database's
        // to say — the second UPDATE waits for the first one's row lock, then finds the row spent.
        var (tenant, card) = await TenantWithACardAsync();
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(1));
        await using var a = Db(tenant);
        await using var b = Db(tenant);
        await using var transactionA = await a.Database.BeginTransactionAsync();
        await using var transactionB = await b.Database.BeginTransactionAsync();
        var request = Fis(card, 400_000m, verificationId: verificationId);
        var passA = await Gate(a).CheckAsync(request, CancellationToken.None);
        var passB = await Gate(b).CheckAsync(request, CancellationToken.None);
        Assert.True(passA.IsSuccess && passB.IsSuccess);

        var spentByA = await Gate(a).SpendAsync(passA.Value, card, IdentifiedSource.Fis, 1, CancellationToken.None);
        var spendingB = Gate(b)
            .SpendAsync(passB.Value, card, IdentifiedSource.CurrentAccountEntry, 2, CancellationToken.None);
        await Task.Delay(300);
        Assert.False(spendingB.IsCompleted, "the second spend must wait for the first one's lock");

        await transactionA.CommitAsync();
        var spentByB = await spendingB.WaitAsync(TimeSpan.FromSeconds(20));
        await transactionB.CommitAsync();

        Assert.True(spentByA.IsSuccess);
        Assert.Equal("Identification.VerificationUnusable", spentByB.Error.Code);
        Assert.Equal(400_000m, DemandOf(spentByB.Error).AmountTry);
        await using var read = Db(tenant);
        var row = await read.IdentityVerifications.SingleAsync(v => v.Id == verificationId);
        Assert.Equal((1, (int?)null), (row.SaleDocumentId, row.CurrentAccountEntryId));
    }

    [RequiresDockerFact]
    public async Task ASpend_ByAnotherCard_OrAfterTheWindow_IsRefused()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(29));
        await using var db = Db(tenant);
        var pass = await Gate(db)
            .CheckAsync(Fis(card, 400_000m, verificationId: verificationId), CancellationToken.None);
        Assert.True(pass.IsSuccess);

        var elsewhere = await Gate(db)
            .SpendAsync(pass.Value, card + 1, IdentifiedSource.Fis, 1, CancellationToken.None);
        Assert.Equal("Identification.VerificationUnusable", elsewhere.Error.Code);

        // Past its thirty minutes by the time it is spent: the window is judged at spending too.
        var late = new IdentificationGate(
            db,
            new FixedTimeProvider(Now.AddMinutes(5)),
            Options.Create(new IdentificationOptions())
        );
        var tooLate = await late.SpendAsync(pass.Value, card, IdentifiedSource.Fis, 1, CancellationToken.None);
        Assert.Equal("Identification.VerificationUnusable", tooLate.Error.Code);
    }

    [RequiresDockerFact]
    public async Task ALinkedIdentification_CoversTheTransactionsItNamed_SoTheNextOneIsNotAskedAgain()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await SeedFisAsync(tenant, card, 150_000m, TransactionSide.Gave, TimeSpan.FromDays(10));
        await SeedFisAsync(tenant, card, 120_000m, TransactionSide.Gave, TimeSpan.FromDays(9));
        await SeedFisAsync(tenant, card, 110_000m, TransactionSide.Gave, TimeSpan.FromHours(1));
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(2));
        await using var db = Db(tenant);
        var ids = await db.SaleDocuments.OrderBy(d => d.OccurredAt).Select(d => d.Id).ToListAsync();

        // The seller says the first two are linked to this one; the third row stands for this transaction, written.
        var pass = await Gate(db)
            .CheckAsync(
                Fis(card, 40_000m, verificationId: verificationId, answer: LinkedAnswer.Linked) with
                {
                    OccurredAt = Now.AddMinutes(-30),
                },
                CancellationToken.None
            );
        Assert.True(pass.IsSuccess, pass.IsFailure ? pass.Error.Code : null);
        Assert.Equal(ids, pass.Value.Covers.Select(c => c.Id));

        var spent = await Gate(db).SpendAsync(pass.Value, card, IdentifiedSource.Fis, ids[2], CancellationToken.None);
        Assert.True(spent.IsSuccess);

        await using var next = Db(tenant);
        Assert.Equal(
            [verificationId, verificationId, verificationId],
            await next
                .SaleDocuments.Where(d => ids.Contains(d.Id))
                .Select(d => d.IdentityVerificationId!.Value)
                .ToListAsync()
        );

        // Another 40.000 the same day: the three are covered, so nothing is added up and nobody is asked.
        var later = await Gate(next).CheckAsync(Fis(card, 40_000m), CancellationToken.None);
        Assert.True(later.IsSuccess, later.IsFailure ? later.Error.Code : null);
        Assert.Null(later.Value.Stamp.LinkedAnswer);
    }

    [RequiresDockerFact]
    public async Task NotLinked_IsRecordedOnlyWhenTheQuestionArose()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await using var db = Db(tenant);

        // Nothing earlier: no question could have been asked, so there is no answer to write down.
        var passed = await Gate(db)
            .CheckAsync(Fis(card, 100_000m, answer: LinkedAnswer.NotLinked), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Null(passed.Value.Stamp.LinkedAnswer);
    }

    [RequiresDockerFact]
    public async Task AnAnswer_SentWithNoCard_IsNotRecorded()
    {
        var (tenant, _) = await TenantWithACardAsync();
        await using var db = Db(tenant);

        // No card, no earlier transactions: nothing was asked, so the fiş must not say the seller answered.
        var passed = await Gate(db)
            .CheckAsync(Fis(null, 100_000m, answer: LinkedAnswer.NotLinked), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Null(passed.Value.Stamp.LinkedAnswer);
    }

    [RequiresDockerFact]
    public async Task AnAnswer_SentWithAThresholdAmount_IsNotRecorded()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(1));
        await using var db = Db(tenant);

        var passed = await Gate(db)
            .CheckAsync(
                Fis(card, 400_000m, verificationId: verificationId, answer: LinkedAnswer.NotLinked),
                CancellationToken.None
            );

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Null(passed.Value.Stamp.LinkedAnswer);
    }

    [RequiresDockerFact]
    public async Task EarlierSameSideTransactions_ReachingTheThreshold_AskTheLinkedQuestion()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await SeedFisAsync(tenant, card, 150_000m, TransactionSide.Gave, TimeSpan.FromDays(10));
        await SeedFisAsync(tenant, card, 120_000m, TransactionSide.Gave, TimeSpan.FromDays(9));
        await using var db = Db(tenant);

        var asked = await Gate(db).CheckAsync(Fis(card, 110_000m), CancellationToken.None);

        Assert.Equal("Identification.LinkedQuestion", asked.Error.Code);
        var demand = DemandOf(asked.Error);
        Assert.Equal(
            (IdentificationReason.Linked, 110_000m, 370_000m),
            (demand.Reason, demand.AmountTry, demand.ThresholdTry)
        );
        Assert.Equal([150_000m, 120_000m], demand.Linked.Select(l => l.AmountTry));
        Assert.True(demand.Linked[0].OccurredAt < demand.Linked[1].OccurredAt);
    }

    [RequiresDockerFact]
    public async Task NotLinked_Passes_AndIsRecorded()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await SeedFisAsync(tenant, card, 150_000m, TransactionSide.Gave, TimeSpan.FromDays(10));
        await SeedFisAsync(tenant, card, 120_000m, TransactionSide.Gave, TimeSpan.FromDays(9));
        await using var db = Db(tenant);

        var passed = await Gate(db)
            .CheckAsync(Fis(card, 110_000m, answer: LinkedAnswer.NotLinked), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Equal(LinkedAnswer.NotLinked, passed.Value.Stamp.LinkedAnswer);
        Assert.Null(passed.Value.Stamp.VerificationId);
    }

    [RequiresDockerFact]
    public async Task Linked_DemandsAVerification_ThenPassesWithIt()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await SeedFisAsync(tenant, card, 150_000m, TransactionSide.Gave, TimeSpan.FromDays(10));
        await SeedFisAsync(tenant, card, 120_000m, TransactionSide.Gave, TimeSpan.FromDays(9));
        await using var db = Db(tenant);

        var demanded = await Gate(db)
            .CheckAsync(Fis(card, 110_000m, answer: LinkedAnswer.Linked), CancellationToken.None);
        Assert.Equal("Identification.Required", demanded.Error.Code);
        Assert.Equal(IdentificationReason.Linked, DemandOf(demanded.Error).Reason);

        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromMinutes(2));
        var passed = await Gate(db)
            .CheckAsync(
                Fis(card, 110_000m, verificationId: verificationId, answer: LinkedAnswer.Linked),
                CancellationToken.None
            );

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Equal(
            (LinkedAnswer.Linked, verificationId),
            (passed.Value.Stamp.LinkedAnswer, passed.Value.Stamp.VerificationId)
        );
    }

    [RequiresDockerFact]
    public async Task TheOtherSide_AndOldOnes_AndIdentifiedOnes_DoNotCount()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var verificationId = await VerificationAsync(tenant, card, TimeSpan.FromHours(3));
        await SeedFisAsync(tenant, card, 300_000m, TransactionSide.Received, TimeSpan.FromDays(2));
        await SeedFisAsync(tenant, card, 300_000m, TransactionSide.Gave, TimeSpan.FromDays(40));
        await SeedFisAsync(
            tenant,
            card,
            300_000m,
            TransactionSide.Gave,
            TimeSpan.FromDays(2),
            verificationId: verificationId
        );
        await SeedFisAsync(tenant, card, 300_000m, TransactionSide.Gave, TimeSpan.FromDays(2), cancelled: true);
        await using var db = Db(tenant);

        var passed = await Gate(db).CheckAsync(Fis(card, 100_000m), CancellationToken.None);

        Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
        Assert.Null(passed.Value.Stamp.LinkedAnswer);
    }

    [RequiresDockerFact]
    public async Task AnAccountEntry_LooksAtEarlierEntriesOfItsOwnType()
    {
        var (tenant, card) = await TenantWithACardAsync();
        await SeedEntryAsync(tenant, card, CurrentAccountEntryType.Collection, 300_000m, TimeSpan.FromDays(3));
        await SeedEntryAsync(tenant, card, CurrentAccountEntryType.Payment, 300_000m, TimeSpan.FromDays(3));
        await using var db = Db(tenant);

        var collection = new IdentificationRequest(
            card,
            IdentifiedSource.CurrentAccountEntry,
            TransactionSide.Received,
            100_000m,
            Now,
            null,
            null
        );
        var payment = collection with { Side = TransactionSide.Gave };

        var asked = await Gate(db).CheckAsync(collection, CancellationToken.None);
        Assert.Equal("Identification.LinkedQuestion", asked.Error.Code);
        Assert.Equal([300_000m], DemandOf(asked.Error).Linked.Select(l => l.AmountTry));
        Assert.All(DemandOf(asked.Error).Linked, l => Assert.Equal(IdentifiedSource.CurrentAccountEntry, l.Source));

        // The earlier payment is 300.000 too, so a payment of 100.000 reaches the threshold only with the payment, not the collection.
        var paymentAsked = await Gate(db).CheckAsync(payment, CancellationToken.None);
        Assert.Equal("Identification.LinkedQuestion", paymentAsked.Error.Code);
        Assert.Equal([300_000m], DemandOf(paymentAsked.Error).Linked.Select(l => l.AmountTry));
    }

    [RequiresDockerFact]
    public async Task IdentificationApplies_ToACustomerAndToNoCard_ButNotToASupplier()
    {
        var (tenant, customer) = await TenantWithACardAsync();
        var (supplierTenant, supplier) = await TenantWithACardAsync(CounterpartyRole.Workshop);

        await using var db = Db(tenant);
        Assert.True(await Gate(db).AppliesToAsync(customer, CancellationToken.None));
        Assert.True(await Gate(db).AppliesToAsync(null, CancellationToken.None));

        await using var supplierDb = Db(supplierTenant);
        Assert.False(await Gate(supplierDb).AppliesToAsync(supplier, CancellationToken.None));
    }

    [RequiresDockerFact]
    public async Task ASupplierCard_IsNeverAsked()
    {
        foreach (var role in new[] { CounterpartyRole.Wholesaler, CounterpartyRole.Workshop })
        {
            var (tenant, card) = await TenantWithACardAsync(role);
            await using var db = Db(tenant);

            var passed = await Gate(db).CheckAsync(Fis(card, 900_000m), CancellationToken.None);

            Assert.True(passed.IsSuccess, passed.IsFailure ? passed.Error.Code : null);
            Assert.Null(passed.Value.Stamp.VerificationId);
        }
    }
}
