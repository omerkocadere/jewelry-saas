using FluentValidation.TestHelper;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A has gram rate typed on a fiş while the feed is silent, bounded before it values anything.
/// </summary>
/// <remarks>
/// <para>The figure values every money leg of the fiş — and so its profit — and converts a residual
/// into grams a customer owes, and nothing rewrites any of it afterwards. Every money field beside it
/// has been bounded by <c>ValidationLimits.MaxTypedAmount</c> all along.</para>
///
/// <para>The fiş is the only door: a hand-posted movement and a cari entry earn nothing and ask for no
/// rate. The band itself is <c>PureGoldRateBounds</c>, tested on its own.</para>
/// </remarks>
public class TypedRateIsBoundedTests
{
    private const decimal LastKnown = 7_000m;

    /// <summary>The feed silent, and a figure on record to measure a typed one against.</summary>
    private static StubExchangeRateService Rates() => new(null, LastKnown, DateTimeOffset.UnixEpoch);

    private static CompleteSaleDocumentCommandValidator Validator() => new(new FakeLocalizer(), Rates());

    private static CompleteSaleDocumentCommand Fis(params decimal[] rates) =>
        new(
            VaultId: 1,
            CounterpartyId: 4,
            Currency: DisplayCurrency.TRY,
            CurrentAccountUnit: SettlementUnit.PureGoldGram,
            OccurredAt: null,
            Notes: null,
            Items: [],
            Tenders: [],
            RateLockId: Guid.NewGuid(),
            AcceptLoss: false,
            EnteredPureGoldRates: [.. rates.Select(rate => new EnteredPureGoldRate(DisplayCurrency.TRY, rate))]
        );

    /// <summary>
    /// ⭐ The fiş, which is where the figure does the most damage: at a rate of 1 a ₺60.000 document
    /// settled in has leaves a sixty-thousand-gram debt on the customer's cari.
    /// </summary>
    [Fact]
    public async Task AFis_RefusesASlippedDigit()
    {
        var result = await Validator().TestValidateAsync(Fis(1m));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Rate.Implausible");

        // The list element's own path, so a document carrying two rates says which one is wrong.
        Assert.Contains(result.Errors, e => e.PropertyName == "EnteredPureGoldRates[0].Rate");
    }

    [Fact]
    public async Task AFis_RefusesAPastedFigure()
    {
        var result = await Validator().TestValidateAsync(Fis(99_999_999m));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Price.Max");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-7_000)]
    public async Task AFis_RefusesARateThatIsNoRate(decimal rate)
    {
        var result = await Validator().TestValidateAsync(Fis(rate));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Rate.Positive");
    }

    [Fact]
    public async Task AFis_TakesARealRate()
    {
        var result = await Validator().TestValidateAsync(Fis(7_200m));

        result.ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>Absence is the ordinary case: while the feed can speak the list is never sent.</summary>
    [Fact]
    public async Task AFis_NeedsNoRateAtAll()
    {
        var result = await Validator().TestValidateAsync(Fis());

        result.ShouldNotHaveAnyValidationErrors();
    }
}
