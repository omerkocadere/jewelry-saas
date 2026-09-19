using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.SaveCoinRates;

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
///
/// <para><b>This shop's rows, said out loud.</b> The global tenant filter reads
/// <c>CurrentTenantId == null || TenantId == CurrentTenantId</c>, so a request belonging to no shop is
/// a bypass that loads <i>every</i> shop's sheet — keyed by coin, a duplicate-key throw the moment two
/// shops have configured the same one. <see cref="TenantRateSheet"/> states the rule in full for the
/// read side and is the documented exception to "never hand-write <c>WHERE TenantId = X</c>"; it reads
/// with no tracking, so the sheet a command edits is loaded here with the same predicate rather than
/// through it. A request with no shop is refused outright: there is no sheet to edit, and the
/// TenantAdmin policy on the route is not where that belongs.</para>
/// </remarks>
public sealed record SaveCoinRatesCommand(IReadOnlyList<CoinRateDto> Rates) : ICommand, ITenantScoped;

internal sealed class SaveCoinRatesCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<SaveCoinRatesCommand>
{
    public async Task<Result> Handle(SaveCoinRatesCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.TenantId is not { } tenantId)
            return Result.Failure(TenantErrors.MissingContext);

        var existing = await context
            .TenantCoinRates.Where(rate => rate.TenantId == tenantId)
            .ToDictionaryAsync(r => r.GoldCoinId, cancellationToken);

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
