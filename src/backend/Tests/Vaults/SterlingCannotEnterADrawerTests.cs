using FluentValidation.TestHelper;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Sterling is refused where the counter chose it, not by the drawer at the end of a transaction.
/// </summary>
/// <remarks>
/// <para><c>SettlementUnit.GBP</c> has no <c>DisplayCurrency</c>, so nothing quotes a has rate for it
/// and a drawer holding it could never be totalled in has. The refusal belongs on the field the counter
/// chose the currency in, where the message can point at the box.</para>
///
/// <para>Three doors, one rule (<see cref="SettlementUnitExtensions.CanBeValuedInHas"/>): a hand-posted
/// movement, a cari collection, and a fiş tender. Departures are deliberately untouched — they can only
/// take out sterling an older row left behind.</para>
/// </remarks>
public class SterlingCannotEnterADrawerTests
{
    [Theory]
    [InlineData(SettlementUnit.TRY)]
    [InlineData(SettlementUnit.USD)]
    [InlineData(SettlementUnit.EUR)]
    public void ThePricingCurrencies_CanBeValued(SettlementUnit unit) => Assert.True(unit.CanBeValuedInHas());

    [Fact]
    public void Sterling_CannotBeValued() => Assert.False(SettlementUnit.GBP.CanBeValuedInHas());

    // ── A hand-posted drawer movement ────────────────────────────────────
    private static RecordVaultMovementCommand Movement(
        SettlementUnit currency,
        VaultMovementType type = VaultMovementType.Deposit
    ) =>
        new(
            VaultId: 1,
            MovementType: type,
            Lines: [new ValuableLineInput(ValuableKind.Cash, currency, Purity: null, GoldCoinId: null, Quantity: 500m)],
            OccurredAt: null,
            Description: null
        );

    [Fact]
    public async Task ASterlingDeposit_IsRefusedAtTheCurrencyField()
    {
        var result = await new RecordVaultMovementCommandValidator(new FakeLocalizer()).TestValidateAsync(
            Movement(SettlementUnit.GBP)
        );

        result
            .ShouldHaveValidationErrorFor("Lines[0].Currency")
            .WithErrorMessage(VaultErrors.CurrencyNotPriceable.Code);
    }

    [Fact]
    public async Task ALiraDeposit_Passes()
    {
        var result = await new RecordVaultMovementCommandValidator(new FakeLocalizer()).TestValidateAsync(
            Movement(SettlementUnit.TRY)
        );

        result.ShouldNotHaveValidationErrorFor("Lines[0].Currency");
    }

    /// <summary>
    /// Paying sterling <i>out</i> of a drawer still works: it can only take out sterling that is already
    /// there, and refusing it would strand whatever a tenant was holding before this rule.
    /// </summary>
    [Theory]
    [InlineData(VaultMovementType.Withdrawal)]
    [InlineData(VaultMovementType.Expense)]
    public async Task ASterlingDeparture_IsUntouched(VaultMovementType type)
    {
        var result = await new RecordVaultMovementCommandValidator(new FakeLocalizer()).TestValidateAsync(
            Movement(SettlementUnit.GBP, type)
        );

        result.ShouldNotHaveValidationErrorFor("Lines[0].Currency");
    }

    // ── A cari entry that names a drawer ─────────────────────────────────
    private static PostCurrentAccountEntryCommand Entry(
        SettlementUnit unit,
        CurrentAccountEntryType entryType = CurrentAccountEntryType.Collection,
        int? vaultId = 1
    ) =>
        new(
            CounterpartyId: 1,
            Unit: unit,
            Amount: 500m,
            EntryType: entryType,
            Direction: null,
            OccurredAt: null,
            VaultId: vaultId,
            Description: null
        );

    [Fact]
    public async Task ASterlingCollectionIntoADrawer_IsRefusedAtTheUnitField()
    {
        var result = await new PostCurrentAccountEntryCommandValidator(new FakeLocalizer()).TestValidateAsync(
            Entry(SettlementUnit.GBP)
        );

        result.ShouldHaveValidationErrorFor(x => x.Unit).WithErrorMessage(VaultErrors.CurrencyNotPriceable.Code);
    }

    /// <summary>
    /// The money did not go through a till — a bank transfer against a debt — so no drawer movement is
    /// written and no vault holds it. The balance may still be carried in sterling.
    /// </summary>
    [Fact]
    public async Task ASterlingCollectionNamingNoDrawer_Passes()
    {
        var result = await new PostCurrentAccountEntryCommandValidator(new FakeLocalizer()).TestValidateAsync(
            Entry(SettlementUnit.GBP, vaultId: null)
        );

        result.ShouldNotHaveValidationErrorFor(x => x.Unit);
    }

    /// <summary>A payment out writes a withdrawal, which only takes out what is already there.</summary>
    [Fact]
    public async Task ASterlingPaymentOutOfADrawer_Passes()
    {
        var result = await new PostCurrentAccountEntryCommandValidator(new FakeLocalizer()).TestValidateAsync(
            Entry(SettlementUnit.GBP, CurrentAccountEntryType.Payment)
        );

        result.ShouldNotHaveValidationErrorFor(x => x.Unit);
    }

    // ── A fiş tender ─────────────────────────────────────────────────────
    private static CompleteSaleDocumentCommand Fis(TenderKind kind, SettlementUnit currency) =>
        new(
            VaultId: 1,
            CounterpartyId: null,
            Currency: DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: null,
            Notes: null,
            Items: [],
            Tenders:
            [
                new SaleTenderInput(
                    TenderKind: kind,
                    Currency: currency,
                    Purity: null,
                    GoldCoinId: null,
                    Quantity: 500m,
                    Basis: PriceBasis.PerUnit,
                    Price: 1m,
                    // The three travel together or not at all — a non-card has nowhere to put them.
                    Card: kind == TenderKind.CreditCard
                        ? new SaleTenderCardInput(Instalments: 1, CommissionRate: 0m, Bearer: CommissionBearer.Store)
                        : null,
                    SettlementVaultId: kind.SettlesAtABank() ? 1 : null,
                    Description: null
                ),
            ],
            RateLockId: Guid.NewGuid()
        );

    [Fact]
    public async Task ASterlingCashTender_IsRefusedOnItsOwnLine()
    {
        var result = await new CompleteSaleDocumentCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Fis(TenderKind.Cash, SettlementUnit.GBP));

        result
            .ShouldHaveValidationErrorFor("Tenders[0].Currency")
            .WithErrorMessage(VaultErrors.CurrencyNotPriceable.Code);
    }

    /// <summary>
    /// Sterling on a card is refused too, and this test replaced its own opposite.
    /// </summary>
    /// <remarks>
    /// <para>It used to pass, on the grounds that a card's money is at the bank rather than in the
    /// çekmece and so writes no drawer movement — true while an account was a name with no balance.
    /// An account is a vault now, and a card lands in it exactly as a banknote lands in the till: the
    /// account would hold a money nothing can value in has.</para>
    ///
    /// <para>There is no sterling account to settle into in any case — <c>Vault.OpenBankAccount</c>
    /// refuses the currency for the same reason this rule does.</para>
    /// </remarks>
    [Theory]
    [InlineData(TenderKind.CreditCard)]
    [InlineData(TenderKind.BankTransfer)]
    public async Task ASterlingTenderThatSettlesAtABank_IsRefusedJustTheSame(TenderKind kind)
    {
        var result = await new CompleteSaleDocumentCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Fis(kind, SettlementUnit.GBP));

        result
            .ShouldHaveValidationErrorFor("Tenders[0].Currency")
            .WithErrorMessage(VaultErrors.CurrencyNotPriceable.Code);
    }

    /// <summary>
    /// A card in a money the tenant can price is untouched — the rule is the currency, not the instrument.
    /// </summary>
    [Theory]
    [InlineData(TenderKind.CreditCard)]
    [InlineData(TenderKind.BankTransfer)]
    public async Task APriceableTenderThatSettlesAtABank_Passes(TenderKind kind)
    {
        var result = await new CompleteSaleDocumentCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Fis(kind, SettlementUnit.TRY));

        result.ShouldNotHaveValidationErrorFor("Tenders[0].Currency");
    }

    [Fact]
    public async Task ALiraCashTender_Passes()
    {
        var result = await new CompleteSaleDocumentCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Fis(TenderKind.Cash, SettlementUnit.TRY));

        result.ShouldNotHaveValidationErrorFor("Tenders[0].Currency");
    }
}
