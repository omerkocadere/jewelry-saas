using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;

/// <summary>
/// A page of the tenant's DHL parcels, the Kargolar page's list: by default those waiting for a person, newest ship day
/// first, each with the order that suits it best; <c>Waiting = false</c> reads the tied ones, each with its orders.
/// Narrowed by <see cref="IDhlParcelFilter"/>, as its Excel is.
/// </summary>
/// <remarks>
/// A tenant with the DHL switch off has no page (<see cref="OrderTrackingErrors.DhlOff"/>).
/// </remarks>
public sealed record GetDhlParcelsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<DhlParcelListItemDto>>,
        ITenantScoped,
        IDhlParcelFilter
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = DhlParcelFilter.Sorts;

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    /// <inheritdoc />
    public bool? Waiting { get; init; }

    /// <inheritdoc />
    public CarrierStep[]? Steps { get; init; }

    /// <inheritdoc />
    public DhlWaitReason[]? WaitReasons { get; init; }

    /// <inheritdoc />
    public DateOnly? From { get; init; }

    /// <inheritdoc />
    public DateOnly? To { get; init; }

    /// <inheritdoc />
    public string? City { get; init; }

    /// <inheritdoc />
    public bool? HasDoorAmount { get; init; }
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

        var filtered = await context.DhlParcels.AsNoTracking().FilterAsync(request, context, cancellationToken);
        var page = await filtered
            .OrderBy(request.OrderBy ?? DhlParcelFilter.DefaultOrder, GetDhlParcelsQuery.Sorts)
            .PageByAsync(request, cancellationToken);

        var ids = page.Items.Select(p => p.Id).ToList();
        var holders = await DhlParcelFilter.HoldersAsync(
            context.TrackedOrders.Where(o => o.DhlParcelId != null && ids.Contains(o.DhlParcelId.Value)),
            cancellationToken
        );
        var waitedOn = page.Items.Select(p => p.WaitOrderId).OfType<int>().Distinct().ToList();
        var numbers = await DhlParcelFilter.WaitOrderNumbersAsync(
            context.TrackedOrders.Where(o => waitedOn.Contains(o.Id)),
            cancellationToken
        );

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
            [.. holders[p.Id]],
            p.WaitReason,
            p.WaitOrderId is { } waitId && numbers.TryGetValue(waitId, out var number) ? number : null,
            best.TryGetValue(p.Id, out var offers) ? offers.FirstOrDefault() : null
        ));
    }
}
