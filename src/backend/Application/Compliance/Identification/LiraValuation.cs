using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Compliance.Identification;

/// <summary>A transaction's value in lira, for the identification threshold — the law's figure is in TL.</summary>
/// <remarks>
/// <para><b>At the transaction's own rates.</b> A fiş is rate-locked (RateLockBehaviour pins this scope's rate service),
/// so its factor is the rate it was priced at. An account entry is not locked and reads the current rate.</para>
/// <para><b>No rate, no guess.</b> A dollar fiş whose dollar rate is missing has no lira value; the caller refuses
/// rather than treating dollars as lira.</para>
/// </remarks>
public sealed class LiraValuation(IExchangeRateService exchangeRates)
{
    public async Task<decimal?> FactorAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        if (currency == DisplayCurrency.TRY)
            return 1m;

        var factors = await exchangeRates.GetConversionRatesAsync(DisplayCurrency.TRY, cancellationToken);
        return factors.GetValueOrDefault(currency);
    }

    /// <summary>The larger of what the shop gave (every item line) and took (every tender, at what it was charged),
    /// in lira. A residual left on the account is on the larger side already: it is what the smaller side lacks.</summary>
    /// <remarks>
    /// <para><b>The side is where the goods went, not where the money was larger.</b> A scrap purchase paid in cash has
    /// the cash as an item line and the scrap as a tender, and the two are worth the same: by money it ties and reads as
    /// a sale. By the fine gold it is what it is — gold came in, so the shop bought. Only when no gold moved either way
    /// (a currency exchange, silver) does the larger money side decide, a tie going to <c>Gave</c>.</para>
    /// <para>"The same kind" is what the linked-transaction question adds up: a settled scrap purchase must meet other
    /// purchases, not sales.</para>
    /// </remarks>
    /// <param name="fineGoldOut">Fine gold, in grams, on the shop's item lines — what left it.</param>
    /// <param name="fineGoldIn">Fine gold, in grams, on its tenders — what came in.</param>
    public static (decimal AmountTry, TransactionSide Side) OfFis(
        decimal itemsTotal,
        IEnumerable<(decimal Line, decimal Charged)> tenders,
        decimal fineGoldOut,
        decimal fineGoldIn,
        decimal factor
    )
    {
        var received = tenders.Sum(t => Math.Max(t.Line, t.Charged));
        var goodsDecide = fineGoldIn != fineGoldOut;
        var gaveMore = goodsDecide ? fineGoldOut > fineGoldIn : itemsTotal >= received;
        var side = gaveMore ? TransactionSide.Gave : TransactionSide.Received;
        return (Math.Round(Math.Max(itemsTotal, received) * factor, 2, MidpointRounding.AwayFromZero), side);
    }

    public async Task<decimal?> OfEntryAsync(SettlementUnit unit, decimal amount, CancellationToken cancellationToken)
    {
        if (unit.IsMetal())
        {
            var gram = await exchangeRates.GetMetalGramRateAsync(unit, DisplayCurrency.TRY, cancellationToken);
            return gram is null ? null : Math.Round(amount * gram.Price, 2, MidpointRounding.AwayFromZero);
        }

        if (unit.ToDisplayCurrency() is not { } currency)
            return null;

        var factor = await FactorAsync(currency, cancellationToken);
        return factor is null ? null : Math.Round(amount * factor.Value, 2, MidpointRounding.AwayFromZero);
    }
}
