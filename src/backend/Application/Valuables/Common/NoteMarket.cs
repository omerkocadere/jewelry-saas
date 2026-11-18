using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>A foreign note's market against lira — the one read the counter prices a note from.</summary>
/// <remarks>
/// The valuation settings page previews a tenant's spread on top of this same read, so the preview can
/// never show a kur the counter would not really trade at.
/// </remarks>
internal static class NoteMarket
{
    extension(IExchangeRateService exchangeRates)
    {
        /// <summary>
        /// The market's reading on <paramref name="note"/> against lira — its bid the counter buys under,
        /// its ask the counter sells over — or <c>null</c> when nothing quotes both sides right now.
        /// </summary>
        public async Task<ExchangeRate?> GetNoteMarketAsync(DisplayCurrency note, CancellationToken cancellationToken)
        {
            var pair = RatePairs.ForCross(note, DisplayCurrency.TRY).Code;
            var market = (await exchangeRates.GetPairSnapshotAsync(pair, cancellationToken)).ChosenRate;

            return market is { BuyingPrice: > 0m, SellingPrice: > 0m } ? market : null;
        }
    }
}
