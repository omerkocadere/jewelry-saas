using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.CoinRates;

/// <summary>
/// Sets the shop's sarrafiye sheet — the has a piece counts for, and the has it is bought and sold at.
/// </summary>
/// <remarks>
/// <para><b>The whole sheet, not a patch.</b> The screen edits every coin at once and the three figures
/// on a row are read together: a shop that raised its has çarpanı and its satış çarpanı in one sitting
/// must not be able to land half of that, because the half that landed is a spread nobody chose.</para>
///
/// <para><b>Every row sent is stored, even one that equals the catalog figure.</b> The opposite of the
/// scrap sheet, and deliberately: a hallmark is a physical constant, while a coin's catalog has is a
/// market convention the startup seeder exists to correct and push out to every database. A shop that
/// typed 1,605 has said 1,605 — dropping the row because it matches today's convention would let the
/// next correction silently restate what the owner chose.</para>
/// </remarks>
public sealed record SaveCoinRatesCommand(IReadOnlyList<CoinRateDto> Rates) : ICommand, ITenantScoped;

internal sealed class SaveCoinRatesCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveCoinRatesCommand>
{
    public async Task<Result> Handle(SaveCoinRatesCommand request, CancellationToken cancellationToken)
    {
        var existing = await context.TenantCoinRates.ToDictionaryAsync(r => r.GoldCoinId, cancellationToken);

        foreach (var dto in request.Rates)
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

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
