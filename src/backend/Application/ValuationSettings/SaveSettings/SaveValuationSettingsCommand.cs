using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.SaveSettings;

/// <summary>
/// Sets the tenant's own board: what it buys, sells and counts gold, sarrafiye and silver bars at, what it
/// quotes has at, and what it says a gram of fine metal costs.
/// </summary>
/// <remarks>
/// <para><b>A row is all-or-nothing, and the screen sends the sheet whole.</b> These numbers are read
/// together: a tenant that lowered its buying milyem and raised its selling one in the same sitting must
/// not be able to land half of that, because the half that landed is a spread nobody chose. Every row
/// arrives complete for that reason. <b>Rows left out are left alone</b> rather than cleared — the
/// screen never omits one, and reading an omission as "delete this" would make a narrower caller wipe
/// the tenant's board.</para>
///
/// <para>Rows equal to the fallback are deleted rather than stored. A row saying "22K buys, sells and
/// counts at 916‰" — gold or bar — and no row at all price identically — see <see cref="ValuationRates"/> — so keeping
/// it would be a second way to say the same thing, and the two would drift the day the hallmark table
/// is corrected. A has fiyatı follows the same rule from the other direction: <c>null</c> means "follow
/// the feed", which is what no row means.</para>
///
/// <para><b>Sarrafiye is the exception: every coin row sent is stored</b>, even one that equals the
/// catalog figure. A hallmark is a physical constant, while a coin's catalog has is a market convention
/// the startup seeder exists to correct and push out to every database. A tenant that typed 1,605 has
/// said 1,605 — dropping the row because it matches today's convention would let the next correction
/// silently restate what the owner chose.</para>
///
/// <para><b>Gold and the silver bar are two tables saved by one routine.</b> The rows share
/// <see cref="IFinenessRate"/>, so "what happens when a tenant types the hallmark" has one answer.</para>
///
/// <para><b>The tenant's rows, through the tenant filter.</b> <see cref="TenantRateSheet"/> reads with no
/// tracking, so the sheet a command edits is loaded here off the context rather than through it. A request
/// with no tenant is refused before it gets here — the command is <see cref="ITenantScoped"/> and opens itself
/// to nobody else: there is no sheet to edit, and the TenantAdmin policy on the route is not where that
/// belongs.</para>
///
/// <para><b>The has line is one row, so "left out" is <c>null</c></b> — the same rule as a list left
/// empty: the screen saves one card at a time, and a save of the scrap card must not touch the has
/// line.</para>
/// </remarks>
/// <param name="PureGoldRate">The has line's two milyem, or <c>null</c> to leave them as they are.</param>
public sealed record SaveValuationSettingsCommand(
    IReadOnlyList<FinenessRateDto> GoldRates,
    IReadOnlyList<CoinRateInput> CoinRates,
    IReadOnlyList<FinenessRateDto> SilverBarRates,
    IReadOnlyList<FineRateInput> FineRates,
    IReadOnlyList<CurrencyRateDto> CurrencyRates,
    PureGoldRateDto? PureGoldRate = null
) : ICommand, ITenantScoped;

internal sealed class SaveValuationSettingsCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    TenantRatesVersion versions
) : ICommandHandler<SaveValuationSettingsCommand>
{
    public async Task<Result> Handle(SaveValuationSettingsCommand request, CancellationToken cancellationToken)
    {
        await ApplyFinenessRatesAsync(context.TenantGoldRates, request.GoldRates, cancellationToken);
        await ApplyCoinsAsync(request.CoinRates, cancellationToken);
        await ApplyFinenessRatesAsync(context.TenantSilverBarRates, request.SilverBarRates, cancellationToken);
        await ApplyFineRatesAsync(request.FineRates, cancellationToken);
        await ApplyCurrenciesAsync(request.CurrencyRates, cancellationToken);
        await ApplyPureGoldAsync(request.PureGoldRate, cancellationToken);

        await context.SaveChangesAsync(cancellationToken);

        // After the write, never before: a read racing the save lands on the old key and stays there. The key is
        // the data scope's tenant, as TenantRateSheet's is; ITenantScoped guarantees there is one.
        versions.Advance(context.DataScope.TenantId!.Value);

        return Result.Success();
    }

    /// <summary>Saves one hallmark sheet — gold or the silver bar — row by row.</summary>
    /// <remarks>
    /// A row at the hallmark on all three figures is the fallback itself, so it is removed rather than
    /// stored (see the class remarks); anything else is written over the tenant's row or added as one.
    /// </remarks>
    private static async Task ApplyFinenessRatesAsync<TRow>(
        DbSet<TRow> rows,
        IReadOnlyList<FinenessRateDto> rates,
        CancellationToken cancellationToken
    )
        where TRow : class, ITenantEntity, IFinenessRate, new()
    {
        var existing = await rows.ToDictionaryAsync(r => r.Purity, cancellationToken);

        foreach (var dto in rates)
        {
            var hallmark = dto.Purity.GetFineness();
            var isDefault = dto.BuyFineness == hallmark && dto.SellFineness == hallmark && dto.PureFineness == hallmark;

            if (existing.TryGetValue(dto.Purity, out var row))
            {
                if (isDefault)
                {
                    rows.Remove(row);
                    continue;
                }
            }
            else
            {
                if (isDefault)
                    continue;

                row = new TRow { Purity = dto.Purity };
                rows.Add(row);
            }

            row.BuyFineness = dto.BuyFineness;
            row.SellFineness = dto.SellFineness;
            row.PureFineness = dto.PureFineness;
        }
    }

    /// <summary>
    /// A spread of zero on both sides is removed, not stored: it prices exactly like no row, and a row
    /// that means nothing is a second way to say it.
    /// </summary>
    private async Task ApplyCurrenciesAsync(IReadOnlyList<CurrencyRateDto> rates, CancellationToken cancellationToken)
    {
        var existing = await context.TenantCurrencyRates.ToDictionaryAsync(r => r.Currency, cancellationToken);

        foreach (var dto in rates)
        {
            var none = dto.BuyMargin == 0m && dto.SellMargin == 0m;

            if (existing.TryGetValue(dto.Currency, out var row))
            {
                if (none)
                {
                    context.TenantCurrencyRates.Remove(row);
                    continue;
                }

                row.BuyMargin = dto.BuyMargin;
                row.SellMargin = dto.SellMargin;
                continue;
            }

            if (!none)
                context.TenantCurrencyRates.Add(
                    new TenantCurrencyRate
                    {
                        Currency = dto.Currency,
                        BuyMargin = dto.BuyMargin,
                        SellMargin = dto.SellMargin,
                    }
                );
        }
    }

    /// <summary>
    /// The has line: written over the tenant's row, added as one, or — at 1 and 1, which is the has itself and
    /// what no row already means — removed.
    /// </summary>
    private async Task ApplyPureGoldAsync(PureGoldRateDto? rate, CancellationToken cancellationToken)
    {
        if (rate is null)
            return;

        var row = await context.TenantPureGoldRates.SingleOrDefaultAsync(cancellationToken);
        var isDefault =
            rate.BuyFineness == ValuationRates.PureFineness && rate.SellFineness == ValuationRates.PureFineness;

        if (isDefault)
        {
            if (row is not null)
                context.TenantPureGoldRates.Remove(row);
            return;
        }

        if (row is null)
        {
            row = new TenantPureGoldRate();
            context.TenantPureGoldRates.Add(row);
        }

        row.BuyFineness = rate.BuyFineness;
        row.SellFineness = rate.SellFineness;
    }

    private async Task ApplyCoinsAsync(IReadOnlyList<CoinRateInput> rates, CancellationToken cancellationToken)
    {
        var existing = await context.TenantCoinRates.ToDictionaryAsync(r => r.GoldCoinId, cancellationToken);

        foreach (var dto in rates)
        {
            if (existing.TryGetValue(dto.GoldCoinId, out var row))
            {
                row.PureGoldGrams = dto.PureGoldGrams;
                row.BuyPureGoldGrams = dto.BuyPureGoldGrams;
                row.SellPureGoldGrams = dto.SellPureGoldGrams;
                continue;
            }

            context.TenantCoinRates.Add(
                new TenantCoinRate
                {
                    GoldCoinId = dto.GoldCoinId,
                    PureGoldGrams = dto.PureGoldGrams,
                    BuyPureGoldGrams = dto.BuyPureGoldGrams,
                    SellPureGoldGrams = dto.SellPureGoldGrams,
                }
            );
        }
    }

    /// <summary>
    /// Sets or clears the tenant's own has fiyatı per pair.
    /// </summary>
    /// <remarks>
    /// <b>No fallback to compare against, so the empty case is <c>null</c> rather than a figure.</b> A
    /// milyem has a hallmark to mean "the tenant set nothing"; a price has nothing of the kind — the market
    /// moves, and any stored figure would be the tenant claiming it. So a cleared pair is an absent row,
    /// and an absent row reads the feed.
    /// </remarks>
    private async Task ApplyFineRatesAsync(IReadOnlyList<FineRateInput> rates, CancellationToken cancellationToken)
    {
        var today = timeProvider.GetTenantToday();

        var existing = await context.TenantFineRates.ToDictionaryAsync(r => (r.Metal, r.Currency), cancellationToken);

        foreach (var dto in rates)
        {
            var cleared = dto.GramPrice is not > 0m;

            if (existing.TryGetValue((dto.Metal, dto.Currency), out var row))
            {
                if (cleared)
                {
                    context.TenantFineRates.Remove(row);
                    continue;
                }

                row.GramPrice = dto.GramPrice!.Value;
                // Always stamped, value changed or not: re-entering yesterday's number this morning is
                // still today's figure, and without this it would stay yesterday's and count for nothing.
                row.Day = today;
                continue;
            }

            if (cleared)
                continue;

            context.TenantFineRates.Add(
                new TenantFineRate
                {
                    Metal = dto.Metal,
                    Currency = dto.Currency,
                    GramPrice = dto.GramPrice!.Value,
                    Day = today,
                }
            );
        }
    }
}
