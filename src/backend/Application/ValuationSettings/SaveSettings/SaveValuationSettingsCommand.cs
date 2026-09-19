using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ValuationSettings.SaveSettings;

/// <summary>
/// Sets the shop's milyem on scrap — what it pays for a gram, what it charges for one, and what it
/// counts one as.
/// </summary>
/// <remarks>
/// <para><b>The whole sheet, not a patch.</b> The screen edits every row at once and these numbers
/// are read together: a shop that lowered its buying milyem and raised its selling one in the same
/// sitting must not be able to land half of that, because the half that landed is a spread nobody
/// chose.</para>
///
/// <para>Rows equal to the fallback are deleted rather than stored. A row saying "22K buys, sells and
/// counts at 916‰" and no row at all price identically — see <see cref="ValuationRates"/> — so keeping
/// it would be a second way to say the same thing, and the two would drift the day the hallmark table
/// is corrected.</para>
///
/// <para><b>This shop's rows, said out loud.</b> The global tenant filter reads
/// <c>CurrentTenantId == null || TenantId == CurrentTenantId</c>, so a request belonging to no shop is
/// a bypass that loads <i>every</i> shop's sheet — keyed by hallmark, a duplicate-key throw the moment
/// two shops have configured the same one. <see cref="TenantRateSheet"/> states the rule in full for
/// the read side and is the documented exception to "never hand-write <c>WHERE TenantId = X</c>"; it
/// reads with no tracking, so the sheet a command edits is loaded here with the same predicate rather
/// than through it. A request with no shop is refused outright: there is no sheet to edit, and the
/// TenantAdmin policy on the route is not where that belongs.</para>
/// </remarks>
public sealed record SaveValuationSettingsCommand(IReadOnlyList<ScrapRateDto> ScrapRates) : ICommand, ITenantScoped;

internal sealed class SaveValuationSettingsCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<SaveValuationSettingsCommand>
{
    public async Task<Result> Handle(SaveValuationSettingsCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.TenantId is not { } tenantId)
            return Result.Failure(TenantErrors.MissingContext);

        var existing = await context
            .TenantScrapRates.Where(rate => rate.TenantId == tenantId)
            .ToDictionaryAsync(r => r.Purity, cancellationToken);

        foreach (var dto in request.ScrapRates)
        {
            var hallmark = dto.Purity.GetFineness();
            var isDefault =
                dto.BuyFineness == hallmark && dto.SellFineness == hallmark && dto.PureFineness == hallmark;

            if (existing.TryGetValue(dto.Purity, out var row))
            {
                if (isDefault)
                {
                    context.TenantScrapRates.Remove(row);
                    continue;
                }

                row.BuyFineness = dto.BuyFineness;
                row.SellFineness = dto.SellFineness;
                row.PureFineness = dto.PureFineness;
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
                    PureFineness = dto.PureFineness,
                }
            );
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
