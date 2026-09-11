using FluentValidation.TestHelper;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The three doors a has gram rate can be typed at, bounded by one rule.
/// </summary>
/// <remarks>
/// <para>Each of the three accepted anything above zero. The figure seals
/// <c>VaultMovement.CostBasisPureGold</c>, decides every profit column on the fiş, and converts a
/// residual into grams a customer owes — and nothing rewrites any of it afterwards. Every money field
/// beside it has been bounded by <c>ValidationLimits.MaxTypedAmount</c> all along.</para>
///
/// <para>Three doors rather than one because that is how the hole was shaped, and the rule is written
/// once — <c>TypedPureGoldRateRule</c> — so a fourth door inherits it. The band itself is
/// <c>PureGoldRateBounds</c>, tested on its own.</para>
/// </remarks>
public class TypedRateIsBoundedTests
{
    private const decimal LastKnown = 7_000m;

    /// <summary>The feed silent, and a figure on record to measure a typed one against.</summary>
    private static StubExchangeRateService Rates() => new(null, LastKnown, DateTimeOffset.UnixEpoch);

    private static RecordVaultMovementCommandValidator MovementValidator() => new(new FakeLocalizer(), Rates());

    private static RecordVaultMovementCommand Movement(decimal? rate) =>
        new(
            VaultId: 1,
            Kind: ValuableKind.Cash,
            Currency: SettlementUnit.TRY,
            Purity: null,
            GoldCoinId: null,
            Quantity: 5_000m,
            MovementType: VaultMovementType.Deposit,
            Direction: null,
            UnitPrice: null,
            Amount: null,
            ValuationCurrency: null,
            OccurredAt: null,
            Description: null,
            EnteredPureGoldRate: rate
        );

    [Fact]
    public async Task AHandPostedMovement_RefusesASlippedDigit()
    {
        var result = await MovementValidator().TestValidateAsync(Movement(1m));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Rate.Implausible");
    }

    [Fact]
    public async Task AHandPostedMovement_RefusesAPastedFigure()
    {
        var result = await MovementValidator().TestValidateAsync(Movement(99_999_999m));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Price.Max");
    }

    [Fact]
    public async Task AHandPostedMovement_TakesARealRate()
    {
        var result = await MovementValidator().TestValidateAsync(Movement(7_200m));

        result.ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>Absence is the ordinary case: while the feed can speak the field is never filled in.</summary>
    [Fact]
    public async Task AHandPostedMovement_NeedsNoRateAtAll()
    {
        var result = await MovementValidator().TestValidateAsync(Movement(null));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task ACariEntry_RefusesASlippedDigit()
    {
        var validator = new PostCurrentAccountEntryCommandValidator(new FakeLocalizer(), Rates());

        var result = await validator.TestValidateAsync(
            new PostCurrentAccountEntryCommand(
                CustomerId: 1,
                Unit: SettlementUnit.TRY,
                Amount: 5_000m,
                EntryType: CurrentAccountEntryType.Collection,
                Direction: null,
                OccurredAt: null,
                VaultId: 3,
                Description: null,
                EnteredPureGoldRate: 1m
            )
        );

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Rate.Implausible");

        // On the field the counter is looking at, not on the root: the message is only half of what a
        // screen needs to put a red ring round the right box.
        Assert.Contains(
            result.Errors,
            e => e.PropertyName == nameof(PostCurrentAccountEntryCommand.EnteredPureGoldRate)
        );
    }

    /// <summary>
    /// ⭐ The fiş, which is where the figure does the most damage: at a rate of 1 a ₺60.000 document
    /// settled in has leaves a sixty-thousand-gram debt on the customer's cari.
    /// </summary>
    [Fact]
    public async Task AFis_RefusesASlippedDigit()
    {
        var validator = new CompleteSaleDocumentCommandValidator(new FakeLocalizer(), Rates());

        var result = await validator.TestValidateAsync(
            new CompleteSaleDocumentCommand(
                VaultId: 1,
                CustomerId: 4,
                Currency: DisplayCurrency.TRY,
                CurrentAccountUnit: SettlementUnit.PureGoldGram,
                OccurredAt: null,
                Notes: null,
                Items: [],
                Tenders: [],
                AcceptLoss: false,
                EnteredPureGoldRates: [new EnteredPureGoldRate(DisplayCurrency.TRY, 1m)]
            )
        );

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Rate.Implausible");

        // The list element's own path, so a document carrying two rates says which one is wrong.
        Assert.Contains(result.Errors, e => e.PropertyName == "EnteredPureGoldRates[0].Rate");
    }
}
