using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Crm.GetUpcomingSpecialDates;

/// <summary>
/// Whose birthday or anniversary is coming up — the home-screen card a jeweler acts on.
/// </summary>
/// <param name="Days">How far ahead to look. A fortnight is enough notice to order something in.</param>
/// <remarks>
/// <para>In this trade the reminder is not a nicety: a birthday or an anniversary is the single
/// biggest reason someone walks in to buy gold, and a date that silently drops out of the list costs
/// a sale nobody ever knows was missed.</para>
///
/// <para>The window is a set of month/day pairs rather than a date range — see
/// <see cref="SpecialDateWindow"/> — which is both correct across New Year and a seek on the
/// persisted <c>(TenantId, Month, Day)</c> index rather than DATEPART per row.</para>
/// </remarks>
public sealed record GetUpcomingSpecialDatesQuery(int Days = 14, int Limit = 50)
    : IQuery<List<UpcomingSpecialDateDto>>,
        ITenantScoped;

internal sealed class GetUpcomingSpecialDatesQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetUpcomingSpecialDatesQuery, List<UpcomingSpecialDateDto>>
{
    private const int MaxLimit = 200;

    public async Task<Result<List<UpcomingSpecialDateDto>>> Handle(
        GetUpcomingSpecialDatesQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = timeProvider.GetUtcToday();
        var window = SpecialDateWindow.Occurrences(today, request.Days);

        if (window.Count == 0)
            return Result.Success(new List<UpcomingSpecialDateDto>());

        // Two flat arrays rather than the pairs themselves: EF has no way to translate a tuple IN
        // list, and a month-only filter over a fortnight is a couple of hundred rows at worst. The
        // exact pair match happens in memory, on that shortlist.
        var months = window.Select(d => d.Month).Distinct().ToList();
        var days = window.Select(d => d.Day).Distinct().ToList();

        // Rooted on the dates, so the card rule is asked of each date's card — see CounterpartyAccess.
        var visibleCards = context.Counterparties.VisibleTo(currentUser);

        var candidates = await context
            .CounterpartySpecialDates.AsNoTracking()
            .Where(d => months.Contains(d.Month) && days.Contains(d.Day))
            .Where(d => visibleCards.Any(c => c.Id == d.CounterpartyId))
            .Select(d => new
            {
                d.CounterpartyId,
                CounterpartyFullName = d.Counterparty!.FullName,
                d.Counterparty.PhoneNumber,
                d.Kind,
                d.Date,
                d.Label,
            })
            .ToListAsync(cancellationToken);

        var inWindow = window.ToHashSet();

        var upcoming = candidates
            .Where(d => inWindow.Contains(MonthDay.Of(d.Date)))
            .Select(d => new UpcomingSpecialDateDto(
                d.CounterpartyId,
                d.CounterpartyFullName,
                d.PhoneNumber,
                d.Kind,
                d.Date,
                d.Label,
                SpecialDateWindow.DaysUntil(today, MonthDay.Of(d.Date))
            ))
            .OrderBy(d => d.DaysUntil)
            .ThenBy(d => d.CounterpartyFullName)
            .Take(Math.Clamp(request.Limit, 1, MaxLimit))
            .ToList();

        return Result.Success(upcoming);
    }
}
