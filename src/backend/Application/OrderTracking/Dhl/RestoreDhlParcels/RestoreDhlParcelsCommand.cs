using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.RestoreDhlParcels;

/// <summary>
/// "Geri al": a person takes set-aside parcels back — the rows picked, or everything the Yok sayılanlar list's question
/// matches. They wait for an order again, as a parcel seen for the first time does: the next upload tries the import's rules
/// on them. Answers how many were taken back.
/// </summary>
/// <remarks>
/// Only parcels that were set aside are taken back: a waiting or tied one is left as it is. Refused whole when
/// <see cref="ExpectedCount"/> is not what the question matches now (<see cref="OrderTrackingErrors.DhlSelectionChanged"/>).
/// </remarks>
public sealed record RestoreDhlParcelsCommand : ICommand<int>, ITenantScoped, IDhlParcelSelection
{
    /// <inheritdoc />
    public int[]? ParcelIds { get; init; }

    /// <inheritdoc />
    public int? ExpectedCount { get; init; }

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
}

internal sealed class RestoreDhlParcelsCommandHandler(IApplicationDbContext context, IDhlWriteLock writeLock)
    : ICommandHandler<RestoreDhlParcelsCommand, int>
{
    public Task<Result<int>> Handle(RestoreDhlParcelsCommand request, CancellationToken cancellationToken) =>
        DhlParcelBulk.ChangeAsync(
            context,
            writeLock,
            DhlParcelFilter.IsDismissed,
            request,
            parcel => parcel.Restore(),
            cancellationToken
        );
}
