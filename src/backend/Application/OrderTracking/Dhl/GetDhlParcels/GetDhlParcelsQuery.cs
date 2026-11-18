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
    public bool? Dismissed { get; init; }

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

    /// <inheritdoc />
    public bool? HasDoorGap { get; init; }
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

        var filtered = await context
            .DhlParcels.AsNoTracking()
            .InTab(request)
            .FilterAsync(request, context, cancellationToken);
        // The page by its ids first, then its rows: the ids, the count and a search come from the tenant's range of the
        // tab's index, which carries what the search reads (IX_DhlParcels_TenantId_WaitReason_ShippedOn), and only the
        // page's rows are read from the table. Asked for whole rows at once, SQL Server scanned the whole table — every
        // tenant's parcels — even for a term that matched none: measured on 1,023 parcels, 67 pages that way; by id, 8–9
        // pages for the ids and the count, and 2 a row for the page's 25.
        var idPage = await PaginatedList<int>.CreateAsync(
            filtered
                .OrderBy(request.OrderBy ?? DhlParcelFilter.DefaultOrder, GetDhlParcelsQuery.Sorts)
                .Select(p => p.Id),
            request.PageNumberValue,
            request.PageSizeValue,
            cancellationToken
        );
        var ids = idPage.Items.ToList();
        var rows = await context
            .DhlParcels.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var page = new PaginatedList<DhlParcel>(
            [.. ids.Select(id => rows[id])],
            idPage.TotalCount,
            idPage.PageNumber,
            idPage.PageSize
        );

        var holders = await DhlParcelFilter.HoldersAsync(
            context.TrackedOrders.Where(o => o.DhlParcelId != null && ids.Contains(o.DhlParcelId.Value)),
            cancellationToken
        );
        var waitedOn = page.Items.Select(p => p.WaitOrderId).OfType<int>().Distinct().ToList();
        var numbers = await DhlParcelFilter.WaitOrderNumbersAsync(
            context.TrackedOrders.Where(o => waitedOn.Contains(o.Id)),
            cancellationToken
        );

        // Offers are for parcels a person is to decide: one set aside has been decided.
        var waiting = page.Items.Where(p => p.WaitReason is not null and not DhlWaitReason.Dismissed).ToList();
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
            best.TryGetValue(p.Id, out var offers) ? offers.FirstOrDefault() : null,
            DhlDoorGaps.Of(p.DoorAmount, holders[p.Id].Select(o => o.ExpectedDoorAmount))
        ));
    }
}
