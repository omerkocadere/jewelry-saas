using FluentValidation.TestHelper;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// <b>An arrival nobody priced is a position nobody can cost</b>, so the drawer refuses to take one.
/// </summary>
/// <remarks>
/// <para>The command has carried <c>Amount</c> since it was written and the handler asks for
/// <c>MovementBasis.Market</c> — "today's rate, and what the drawer paid is what it cost". Its one
/// caller sent <c>null</c> from the first commit, so the contract was never met and nothing said so:
/// twenty grams of hurda typed in by hand left the 22 ayar position uncostable, and every later payout
/// of that valuable booked no profit at all.</para>
///
/// <para>The rule is here rather than in the domain because it is about what a <i>caller</i> must
/// supply. <c>VaultMovement.Create</c> still accepts an unpriced metal arrival — a reversal carries an
/// absent seal on purpose, and inventing a figure there would be worse than the gap.</para>
/// </remarks>
public class HandPostedArrivalTests
{
    private static RecordVaultMovementCommandValidator Validator() =>
        new(new FakeLocalizer(), new StubExchangeRateService(null));

    private static RecordVaultMovementCommand Command(
        ValuableKind kind,
        VaultMovementType movementType,
        decimal? amount = null,
        SettlementUnit? valuationCurrency = null
    ) =>
        new(
            VaultId: 7,
            Kind: kind,
            Currency: kind == ValuableKind.Cash ? SettlementUnit.TRY : null,
            Purity: kind == ValuableKind.ScrapGold ? Karat.Karat22 : null,
            GoldCoinId: null,
            Quantity: 20m,
            MovementType: movementType,
            Direction: null,
            UnitPrice: null,
            Amount: amount,
            ValuationCurrency: valuationCurrency,
            OccurredAt: null,
            Description: null
        );

    [Fact]
    public async Task ScrapArrivingWithNoValue_IsRefused()
    {
        var result = await Validator().TestValidateAsync(Command(ValuableKind.ScrapGold, VaultMovementType.Deposit));

        result.ShouldHaveValidationErrorFor(x => x.Amount);
    }

    /// <summary>
    /// The opening balance is the case that made this expensive: it is the first thing a shop enters,
    /// and it settles the cost of everything the drawer held before the system did.
    /// </summary>
    [Fact]
    public async Task AnOpeningBalanceWithNoValue_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(ValuableKind.ScrapGold, VaultMovementType.OpeningBalance));

        result.ShouldHaveValidationErrorFor(x => x.Amount);
    }

    [Fact]
    public async Task ACoinArrivingWithNoValue_IsRefused()
    {
        var result = await Validator().TestValidateAsync(Command(ValuableKind.GoldCoin, VaultMovementType.Deposit));

        result.ShouldHaveValidationErrorFor(x => x.Amount);
    }

    [Fact]
    public async Task ScrapArrivingWithItsValue_Passes()
    {
        var result = await Validator()
            .TestValidateAsync(
                Command(
                    ValuableKind.ScrapGold,
                    VaultMovementType.Deposit,
                    amount: 124_600m,
                    valuationCurrency: SettlementUnit.TRY
                )
            );

        result.ShouldNotHaveValidationErrorFor(x => x.Amount);
        result.ShouldNotHaveValidationErrorFor(x => x.ValuationCurrency);
    }

    /// <summary>
    /// Money prices itself: the quantity <i>is</i> the value, and <c>VaultMovement.Create</c> fills it
    /// in. A caller omitting it is withholding no judgement, so demanding one would be asking the
    /// counter to retype a figure it has already given.
    /// </summary>
    [Fact]
    public async Task CashNeedsNoValue_BecauseItsQuantityIsOne()
    {
        var result = await Validator().TestValidateAsync(Command(ValuableKind.Cash, VaultMovementType.Deposit));

        result.ShouldNotHaveValidationErrorFor(x => x.Amount);
    }

    /// <summary>
    /// Metal leaving is relieved at an average the drawer already holds, in has. It needs no figure —
    /// and asking for one would invite a seller to price metal the shop has already costed, which is
    /// the second answer this whole design exists to remove.
    /// </summary>
    [Theory]
    [InlineData(VaultMovementType.Withdrawal)]
    [InlineData(VaultMovementType.Expense)]
    public async Task MetalLeavingNeedsNoValue(VaultMovementType movementType)
    {
        var result = await Validator().TestValidateAsync(Command(ValuableKind.ScrapGold, movementType));

        result.ShouldNotHaveValidationErrorFor(x => x.Amount);
    }

    /// <summary>
    /// Free is a real answer — stock inherited, a piece settled at nothing — so zero is allowed where
    /// a negative is not: metal cannot have cost less than nothing, and the position would carry the
    /// difference as invented profit the moment it left.
    /// </summary>
    [Fact]
    public async Task AnArrivalDeclaredAtNothing_IsAllowed()
    {
        var result = await Validator()
            .TestValidateAsync(
                Command(
                    ValuableKind.ScrapGold,
                    VaultMovementType.Deposit,
                    amount: 0m,
                    valuationCurrency: SettlementUnit.TRY
                )
            );

        result.ShouldNotHaveValidationErrorFor(x => x.Amount);
    }

    [Fact]
    public async Task AnArrivalDeclaredAtLessThanNothing_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(
                Command(
                    ValuableKind.ScrapGold,
                    VaultMovementType.Deposit,
                    amount: -1m,
                    valuationCurrency: SettlementUnit.TRY
                )
            );

        result.ShouldHaveValidationErrorFor(x => x.Amount);
    }

    /// <summary>
    /// A value with no currency is "124.600 of what?". The existing pair rule covers it; this pins that
    /// the new rule cannot be satisfied by half of one.
    /// </summary>
    [Fact]
    public async Task AValueWithNoCurrency_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(ValuableKind.ScrapGold, VaultMovementType.Deposit, amount: 124_600m));

        result.ShouldHaveValidationErrorFor(x => x.ValuationCurrency);
    }
}
