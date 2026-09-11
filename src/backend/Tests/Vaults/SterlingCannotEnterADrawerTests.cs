using FluentValidation.TestHelper;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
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
/// <para><c>SettlementUnit.GBP</c> has no <c>DisplayCurrency</c>, so nothing can put a has gram rate
/// against it and <c>VaultPosting.SealAsync</c> produces no seal at all. Before this the movement went
/// all the way to the drawer and came back as <c>ArrivalNotCosted</c> — a 409 raised over a currency
/// still visible in a field, with the rate box hidden because there is no rate to type, so the screen
/// showed nothing to fix. Longer before that it went in <i>unstamped and succeeded</i>, which is worse
/// still: one uncosted arrival makes <c>CarryingUnitCost</c> refuse for that valuable for good.</para>
///
/// <para>Three doors, one rule (<see cref="SettlementUnitExtensions.CanBeSealedInHas"/>): a hand-posted
/// movement, a cari collection, and a fiş tender. Departures are deliberately untouched — they relieve
/// at an average the drawer already holds, in has, and ask no rate.</para>
/// </remarks>
public class SterlingCannotEnterADrawerTests
{
    [Theory]
    [InlineData(SettlementUnit.TRY)]
    [InlineData(SettlementUnit.USD)]
    [InlineData(SettlementUnit.EUR)]
    public void ThePricingCurrencies_CanBeSealed(SettlementUnit unit) => Assert.True(unit.CanBeSealedInHas());

    [Fact]
    public void Sterling_CannotBeSealed() => Assert.False(SettlementUnit.GBP.CanBeSealedInHas());

    // ── A hand-posted drawer movement ────────────────────────────────────
    private static RecordVaultMovementCommand Movement(
        SettlementUnit currency,
        VaultMovementType type = VaultMovementType.Deposit
    ) =>
        new(
            VaultId: 1,
            Kind: ValuableKind.Cash,
            Currency: currency,
            Purity: null,
            GoldCoinId: null,
            Quantity: 500m,
            MovementType: type,
            Direction: null,
            UnitPrice: null,
            Amount: null,
            ValuationCurrency: null,
            OccurredAt: null,
            Description: null
        );

    [Fact]
    public async Task ASterlingDeposit_IsRefusedAtTheCurrencyField()
    {
        var result = await new RecordVaultMovementCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Movement(SettlementUnit.GBP));

        result.ShouldHaveValidationErrorFor(x => x.Currency).WithErrorMessage(VaultErrors.CurrencyNotPriceable.Code);
    }

    [Fact]
    public async Task ALiraDeposit_Passes()
    {
        var result = await new RecordVaultMovementCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Movement(SettlementUnit.TRY));

        result.ShouldNotHaveValidationErrorFor(x => x.Currency);
    }

    /// <summary>
    /// Paying sterling <i>out</i> of a drawer still works: what leaves is relieved at the average the
    /// position already holds, in has, so it needs no rate and refusing it would strand whatever
    /// sterling a shop was holding before this rule.
    /// </summary>
    [Theory]
    [InlineData(VaultMovementType.Withdrawal)]
    [InlineData(VaultMovementType.Expense)]
    public async Task ASterlingDeparture_IsUntouched(VaultMovementType type)
    {
        var result = await new RecordVaultMovementCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Movement(SettlementUnit.GBP, type));

        result.ShouldNotHaveValidationErrorFor(x => x.Currency);
    }

    /// <summary>A non-cash arrival is valued in a currency of its own, and the same rule reaches it.</summary>
    [Fact]
    public async Task AScrapArrival_ValuedInSterling_IsRefused()
    {
        var command = new RecordVaultMovementCommand(
            VaultId: 1,
            Kind: ValuableKind.ScrapGold,
            Currency: null,
            Purity: Karat.Karat22,
            GoldCoinId: null,
            Quantity: 20m,
            MovementType: VaultMovementType.Deposit,
            Direction: null,
            UnitPrice: 3_990m,
            Amount: 79_800m,
            ValuationCurrency: SettlementUnit.GBP,
            OccurredAt: null,
            Description: null
        );

        var result = await new RecordVaultMovementCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(command);

        result
            .ShouldHaveValidationErrorFor(x => x.ValuationCurrency)
            .WithErrorMessage(VaultErrors.CurrencyNotPriceable.Code);
    }

    // ── A cari entry that names a drawer ─────────────────────────────────
    private static PostCurrentAccountEntryCommand Entry(
        SettlementUnit unit,
        CurrentAccountEntryType entryType = CurrentAccountEntryType.Collection,
        int? vaultId = 1
    ) =>
        new(
            CustomerId: 1,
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
        var result = await new PostCurrentAccountEntryCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Entry(SettlementUnit.GBP));

        result.ShouldHaveValidationErrorFor(x => x.Unit).WithErrorMessage(VaultErrors.CurrencyNotPriceable.Code);
    }

    /// <summary>
    /// The money did not go through a till — a bank transfer against a debt — so no drawer movement is
    /// written and there is nothing to seal. The balance may still be carried in sterling.
    /// </summary>
    [Fact]
    public async Task ASterlingCollectionNamingNoDrawer_Passes()
    {
        var result = await new PostCurrentAccountEntryCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Entry(SettlementUnit.GBP, vaultId: null));

        result.ShouldNotHaveValidationErrorFor(x => x.Unit);
    }

    /// <summary>A payment out writes a withdrawal, which is a departure and asks no rate.</summary>
    [Fact]
    public async Task ASterlingPaymentOutOfADrawer_Passes()
    {
        var result = await new PostCurrentAccountEntryCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(Entry(SettlementUnit.GBP, CurrentAccountEntryType.Payment));

        result.ShouldNotHaveValidationErrorFor(x => x.Unit);
    }

    // ── A fiş tender ─────────────────────────────────────────────────────
    private static CompleteSaleDocumentCommand Fis(TenderKind kind, SettlementUnit currency) =>
        new(
            VaultId: 1,
            CustomerId: null,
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
            ]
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
    /// An account is a vault now, and a card lands in it: the tender reaches <c>VaultPosting</c> as an
    /// arrival exactly as a banknote does, fails to seal for want of a has rate, and brings the fiş
    /// down with <c>ArrivalNotCosted</c>. The exemption would have moved the 409 rather than avoided
    /// it.</para>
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

    /// <summary>A card in a money the shop can price is untouched — the rule is the currency, not the instrument.</summary>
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
