using System.Globalization;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Domain.OrderTracking;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.OrderTracking.Dhl.ExportDhlParcels;

/// <summary>
/// The parcels the Kargolar list shows — its tab and filter — as a spreadsheet, a row a parcel in the list's own order:
/// DHL's figures, why a waiting one waits, and a tied one's orders.
/// </summary>
/// <remarks>A tenant with the DHL switch off has no page, nor its Excel (<see cref="OrderTrackingErrors.DhlOff"/>).</remarks>
public sealed record ExportDhlParcelsQuery : IQuery<byte[]>, ITenantScoped, IDhlParcelFilter
{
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

    /// <inheritdoc />
    public string? SearchTerm { get; init; }

    public ExportFormat? Format { get; init; }
}

internal sealed class ExportDhlParcelsQueryHandler(
    IApplicationDbContext context,
    ILocalizer localizer,
    [FromKeyedServices(ExportFormat.Excel)] IExportBuilder excelBuilder,
    [FromKeyedServices(ExportFormat.Csv)] IExportBuilder csvBuilder
) : IQueryHandler<ExportDhlParcelsQuery, byte[]>
{
    /// <summary>A year of the busiest tenant's parcels, and more: a sheet past this is not one anyone reads.</summary>
    private const int ExportLimit = 20_000;

    public async Task<Result<byte[]>> Handle(ExportDhlParcelsQuery request, CancellationToken cancellationToken)
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<byte[]>(OrderTrackingErrors.DhlOff);

        var filtered = await context
            .DhlParcels.AsNoTracking()
            .InTab(request)
            .FilterAsync(request, context, cancellationToken);
        var parcels = await filtered
            .OrderBy(DhlParcelFilter.DefaultOrder, DhlParcelFilter.Sorts)
            .Take(ExportLimit)
            .ToListAsync(cancellationToken);

        // The orders are read by the filter itself, not by the parcels' ids: a sheet holds thousands of them.
        var ids = filtered.Select(p => p.Id);
        var holders = await DhlParcelFilter.HoldersAsync(
            context.TrackedOrders.Where(o => o.DhlParcelId != null && ids.Contains(o.DhlParcelId.Value)),
            cancellationToken
        );
        var waitedOn = filtered.Where(p => p.WaitOrderId != null).Select(p => p.WaitOrderId!.Value);
        var numbers = await DhlParcelFilter.WaitOrderNumbersAsync(
            context.TrackedOrders.Where(o => waitedOn.Contains(o.Id)),
            cancellationToken
        );

        string Label(string key) => localizer[$"Export.Dhl.{key}"];
        static string Day(DateOnly day) => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        static string Numbered(IEnumerable<int> numbers) => string.Join(", ", numbers.Select(n => $"#{n}"));

        (string, Func<DhlParcel, object?>)[] columns =
        [
            (Label("ShippedOn"), p => Day(p.ShippedOn)),
            (Label("TrackingNumber"), p => p.TrackingNumber),
            (Label("Recipient"), p => p.RecipientName),
            (Label("City"), p => p.City),
            (Label("DoorAmount"), p => p.DoorAmount),
            (Label("DhlStatus"), p => p.StatusText),
            (Label("WaitReason"), p => p.WaitReason is { } why ? localizer[$"Export.Dhl.WaitReason.{why}"] : null),
            (
                Label("WaitOrder"),
                p => p.WaitOrderId is { } id && numbers.TryGetValue(id, out var number) ? $"#{number}" : null
            ),
            (Label("Orders"), p => holders[p.Id].Any() ? Numbered(holders[p.Id].Select(o => o.Number)) : null),
        ];

        var builder = request.Format == ExportFormat.Csv ? csvBuilder : excelBuilder;
        return builder.Build(parcels, columns);
    }
}
