using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcelSuggestions;

/// <summary>
/// The ranked orders to offer for one parcel ("Başka sipariş"): the ten best, an order or the pair of one customer's whose
/// amounts add up to DHL's.
/// </summary>
public sealed record GetDhlParcelSuggestionsQuery(int ParcelId)
    : IQuery<IReadOnlyList<DhlSuggestionDto>>,
        ITenantScoped;

internal sealed class GetDhlParcelSuggestionsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetDhlParcelSuggestionsQuery, IReadOnlyList<DhlSuggestionDto>>
{
    /// <summary>The sheet's ranked list: the best few, not every order that shares a letter.</summary>
    private const int Take = 10;

    public async Task<Result<IReadOnlyList<DhlSuggestionDto>>> Handle(
        GetDhlParcelSuggestionsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<IReadOnlyList<DhlSuggestionDto>>(OrderTrackingErrors.DhlOff);

        var parcel = await context
            .DhlParcels.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.ParcelId, cancellationToken);
        if (parcel is null)
            return Result.Failure<IReadOnlyList<DhlSuggestionDto>>(OrderTrackingErrors.DhlParcelNotFound);

        var offers = await DhlSuggestions.ForAsync(context, [parcel], Take, cancellationToken);
        return Result.Success(offers[parcel.Id]);
    }
}
