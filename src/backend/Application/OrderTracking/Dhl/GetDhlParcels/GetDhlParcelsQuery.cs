using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;

/// <summary>
/// A page of the tenant's DHL parcels, the Kargolar page's list: by default those waiting for a person, newest ship day
/// first, each with the order that suits it best; <c>Waiting = false</c> reads the tied ones, each with its orders.
/// </summary>
/// <remarks>
/// A tenant with the DHL switch off has no page (<see cref="OrderTrackingErrors.DhlOff"/>).
/// </remarks>
public sealed record GetDhlParcelsQuery : QueryParamsBase, IQuery<PaginatedList<DhlParcelListItemDto>>, ITenantScoped
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of(("shippedOn", nameof(DhlParcel.ShippedOn)));

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    /// <summary>
    /// False: the parcels tied to their orders. True, or not given: those waiting for a person. The handler reads it as
    /// <c>Waiting ?? true</c>: binding leaves a parameter the client did not send null, whatever default the property carries.
    /// </summary>
    public bool? Waiting { get; init; }

    /// <summary>Only parcels at one of these steps of DHL's road.</summary>
    public CarrierStep[]? Steps { get; init; }

    /// <summary>Shipped on or after this day.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Shipped on or before this day.</summary>
    public DateOnly? To { get; init; }
}

internal sealed class GetDhlParcelsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetDhlParcelsQuery, PaginatedList<DhlParcelListItemDto>>
{
    public async Task<Result<PaginatedList<DhlParcelListItemDto>>> Handle(
        GetDhlParcelsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<PaginatedList<DhlParcelListItemDto>>(OrderTrackingErrors.DhlOff);

        var page = await context
            .DhlParcels.AsNoTracking()
            .WhereIf(request.Waiting ?? true, p => p.WaitReason != null)
            .WhereIf(request.Waiting is false, p => p.WaitReason == null)
            .WhereIf(request.Steps, p => request.Steps!.Contains(p.Step))
            .WhereIf(request.From, p => p.ShippedOn >= request.From!.Value)
            .WhereIf(request.To, p => p.ShippedOn <= request.To!.Value)
            .OrderBy(request.OrderBy ?? "shippedOn desc", GetDhlParcelsQuery.Sorts)
            .PageByAsync(request, cancellationToken);

        var ids = page.Items.Select(p => p.Id).ToList();
        var held = await context
            .TrackedOrders.AsNoTracking()
            .Where(o => o.DhlParcelId != null && ids.Contains(o.DhlParcelId.Value))
            .OrderBy(o => o.Number)
            .Select(o => new { o.Id, ParcelId = o.DhlParcelId!.Value })
            .ToListAsync(cancellationToken);
        var orderIds = held.ToLookup(o => o.ParcelId, o => o.Id);

        // WaitOrderId is a plain column with no key behind it: an order deleted since says nothing, and the note goes.
        var waitedOn = page.Items.Select(p => p.WaitOrderId).OfType<int>().Distinct().ToList();
        var numbers = await context
            .TrackedOrders.AsNoTracking()
            .Where(o => waitedOn.Contains(o.Id))
            .Select(o => new { o.Id, o.Number })
            .ToDictionaryAsync(o => o.Id, o => o.Number, cancellationToken);

        var waiting = page.Items.Where(p => p.WaitReason is not null).ToList();
        var best = await DhlSuggestions.ForAsync(context, waiting, take: 1, cancellationToken);

        return page.Map(p => new DhlParcelListItemDto(
            p.Id,
            p.TrackingNumber,
            p.ShippedOn,
            p.RecipientName,
            p.City,
            p.DoorAmount,
            p.Step,
            p.StatusText,
            [.. orderIds[p.Id]],
            p.WaitReason,
            p.WaitOrderId is { } waitId && numbers.TryGetValue(waitId, out var number) ? number : null,
            best.TryGetValue(p.Id, out var offers) ? offers.FirstOrDefault() : null
        ));
    }
}
