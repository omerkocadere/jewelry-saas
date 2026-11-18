using System.Linq.Expressions;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>
/// "Yok say" and "Geri al" on many parcels at once: the parcels of one tab that a list's question — and, when a person picked
/// rows, those rows — select, changed together. One act, whole or not at all.
/// </summary>
/// <remarks>
/// <para>What a person confirmed is what happens: the screen sends the count it showed (<see cref="IDhlParcelSelection.ExpectedCount"/>),
/// and a different count now refuses the whole act. A parcel outside the tab the act belongs to is left alone, whatever
/// the ids say — a tied parcel is never set aside under its orders.</para>
/// <para>It writes parcels' waits, so it takes the tenant's one DHL write lock before it reads anything it decides on, as the
/// upload, the tie and the untie do.</para>
/// </remarks>
internal static class DhlParcelBulk
{
    /// <summary>The most parcels one request may name: a page of rows picked, never a list of the whole table.</summary>
    public const int MaxParcelIds = 500;

    /// <summary>
    /// <paramref name="change"/> applied to every parcel of <paramref name="tab"/> that <paramref name="selection"/> selects; the
    /// number changed.
    /// </summary>
    public static async Task<Result<int>> ChangeAsync(
        IApplicationDbContext context,
        IDhlWriteLock writeLock,
        Expression<Func<DhlParcel, bool>> tab,
        IDhlParcelSelection selection,
        Func<DhlParcel, Result> change,
        CancellationToken cancellationToken
    )
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.DhlOff);

        return await context.ExecuteInTransactionAsync(
            async ct =>
                await writeLock.TryTakeAsync(ct)
                    ? await ChangeInTransactionAsync(context, tab, selection, change, ct)
                    : Result.Failure<int>(OrderTrackingErrors.DhlBusy),
            cancellationToken
        );
    }

    private static async Task<Result<int>> ChangeInTransactionAsync(
        IApplicationDbContext context,
        Expression<Func<DhlParcel, bool>> tab,
        IDhlParcelSelection selection,
        Func<DhlParcel, Result> change,
        CancellationToken cancellationToken
    )
    {
        var selected = await context.DhlParcels.Where(tab).FilterAsync(selection, context, cancellationToken);
        // Not the collection overload of WhereIf: it reads an empty list as no filter, the very thing the ids must never be.
        if (selection.ParcelIds is { } ids)
            selected = selected.Where(p => ids.Contains(p.Id));

        var parcels = await selected.ToListAsync(cancellationToken);
        if (selection.ExpectedCount is { } expected && expected != parcels.Count)
            return Result.Failure<int>(OrderTrackingErrors.DhlSelectionChanged);

        foreach (var parcel in parcels)
        {
            // Each is of the tab the act belongs to, so none is refused.
            if (change(parcel) is { IsFailure: true } refused)
                return Result.Failure<int>(refused.Error);
        }

        await context.SaveChangesAsync(cancellationToken);
        return parcels.Count;
    }
}
