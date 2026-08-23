using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.SaveSettings;

/// <summary>
/// Sets the shop's margin on metal — the milyem it buys and sells scrap at, and how far outside the
/// market quote it trades each coin.
/// </summary>
/// <remarks>
/// <para><b>The whole sheet, not a patch.</b> The screen edits every row at once and these numbers
/// are read together: a shop that lowered its buying milyem and raised its selling one in the same
/// sitting must not be able to land half of that, because the half that landed is a spread nobody
/// chose.</para>
///
/// <para>Rows equal to the fallback are deleted rather than stored. A row saying "22K buys at 916‰"
/// and no row at all price identically — see <see cref="ValuationRates"/> — so keeping it would be a
/// second way to say the same thing, and the two would drift the day the hallmark table is
/// corrected.</para>
/// </remarks>
public sealed record SaveValuationSettingsCommand(
    IReadOnlyList<ScrapRateDto> ScrapRates,
    IReadOnlyList<CoinMarginDto> CoinMargins
) : ICommand, ITenantScoped;

internal sealed class SaveValuationSettingsCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveValuationSettingsCommand>
{
    public async Task<Result> Handle(SaveValuationSettingsCommand request, CancellationToken cancellationToken)
    {
        var coinIds = await context.GoldCoins.AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken);

        var unknownCoin = request.CoinMargins.FirstOrDefault(m => !coinIds.Contains(m.GoldCoinId));
        if (unknownCoin is not null)
            return Result.Failure(ValuableErrors.CoinNotFound(unknownCoin.GoldCoinId));

        await SyncScrapRatesAsync(request.ScrapRates, cancellationToken);
        await SyncCoinMarginsAsync(request.CoinMargins, cancellationToken);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private async Task SyncScrapRatesAsync(IReadOnlyList<ScrapRateDto> incoming, CancellationToken cancellationToken)
    {
        var existing = await context.TenantScrapRates.ToDictionaryAsync(r => r.Purity, cancellationToken);

        foreach (var dto in incoming)
        {
            var hallmark = dto.Purity.GetFineness();
            var isDefault = dto.BuyFineness == hallmark && dto.SellFineness == hallmark;

            if (existing.TryGetValue(dto.Purity, out var row))
            {
                if (isDefault)
                {
                    context.TenantScrapRates.Remove(row);
                    continue;
                }

                row.BuyFineness = dto.BuyFineness;
                row.SellFineness = dto.SellFineness;
                continue;
            }

            if (isDefault)
                continue;

            context.TenantScrapRates.Add(
                new TenantScrapRate
                {
                    Purity = dto.Purity,
                    BuyFineness = dto.BuyFineness,
                    SellFineness = dto.SellFineness,
                }
            );
        }
    }

    /// <remarks>
    /// A zero-margin row is deleted rather than stored, the same rule the scrap rates follow: no row
    /// and a row of zeroes price identically, and two ways to say one thing drift apart eventually.
    /// <c>IsQuoted</c> is ignored on the way in — it is the server's answer about the catalog, not
    /// something a client gets to assert.
    /// </remarks>
    private async Task SyncCoinMarginsAsync(IReadOnlyList<CoinMarginDto> incoming, CancellationToken cancellationToken)
    {
        var existing = await context.TenantCoinMargins.ToDictionaryAsync(m => m.GoldCoinId, cancellationToken);

        foreach (var dto in incoming)
        {
            var isDefault = dto.BuyMarginPercent == 0m && dto.SellMarginPercent == 0m;

            if (existing.TryGetValue(dto.GoldCoinId, out var row))
            {
                if (isDefault)
                {
                    context.TenantCoinMargins.Remove(row);
                    continue;
                }

                row.BuyMarginPercent = dto.BuyMarginPercent;
                row.SellMarginPercent = dto.SellMarginPercent;
                continue;
            }

            if (isDefault)
                continue;

            context.TenantCoinMargins.Add(
                new TenantCoinMargin
                {
                    GoldCoinId = dto.GoldCoinId,
                    BuyMarginPercent = dto.BuyMarginPercent,
                    SellMarginPercent = dto.SellMarginPercent,
                }
            );
        }
    }
}
