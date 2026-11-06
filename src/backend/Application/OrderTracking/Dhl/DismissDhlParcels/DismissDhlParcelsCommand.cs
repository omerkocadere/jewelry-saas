using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.DismissDhlParcels;

/// <summary>
/// "Yok say": a person sets waiting parcels aside — the rows picked, or everything the Bekleyen list's question matches.
/// They leave the waiting list and its count for a list of their own, no rule of an upload ties them again, and the
/// table keeps them, so the next upload does not bring them back as waiting. Taken back with
/// <see cref="RestoreDhlParcels.RestoreDhlParcelsCommand"/>. Answers how many were set aside.
/// </summary>
/// <remarks>
/// Only parcels that wait are set aside: a tied one is untied first, and one already set aside is left as it is. Refused
/// whole when <see cref="ExpectedCount"/> is not what the question matches now (<see cref="OrderTrackingErrors.DhlSelectionChanged"/>).
/// </remarks>
public sealed record DismissDhlParcelsCommand : ICommand<int>, ITenantScoped, IDhlParcelSelection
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

internal sealed class DismissDhlParcelsCommandHandler(IApplicationDbContext context, IDhlWriteLock writeLock)
    : ICommandHandler<DismissDhlParcelsCommand, int>
{
    public Task<Result<int>> Handle(DismissDhlParcelsCommand request, CancellationToken cancellationToken) =>
        DhlParcelBulk.ChangeAsync(
            context,
            writeLock,
            DhlParcelFilter.IsWaiting,
            request,
            parcel => parcel.Dismiss(),
            cancellationToken
        );
}
