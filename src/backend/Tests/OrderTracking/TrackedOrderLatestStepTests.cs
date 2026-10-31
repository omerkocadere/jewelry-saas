using System.Globalization;
using System.Text;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Son işlem": each order of the page names its latest step — the latest instant, and of two at one instant the one
/// saved last — and who took it, read for the page's orders one by one.
/// </summary>
/// <remarks>
/// The step was read by numbering the tenant's whole timeline and keeping each order's first, so a page of 25 orders
/// paid for every step the tenant ever took: on KuyumSmartTest 975 pages and about 47 ms, most of the list's time.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TrackedOrderLatestStepTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(int number) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddHours(-number),
                new OrderCustomer($"Müşteri {number}", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harfli Kolye", null, 1, 1000m, new LineAttributes("A"))],
                1,
                Now.AddHours(-number)
            )
            .Value;

    /// <summary>
    /// One step taken on order <paramref name="number"/> by <paramref name="by"/>, in a save of its own, so it is
    /// numbered after every step saved before it.
    /// </summary>
    private async Task StepAsync(FakeCurrentUser tenant, int number, int? by, Action<TrackedOrder> take)
    {
        await using var db = fixture.CreateContext(tenant);
        var order = await db.TrackedOrders.SingleAsync(o => o.Number == number);
        take(order);
        foreach (var added in db.ChangeTracker.Entries<TrackedOrderEvent>().Where(e => e.State == EntityState.Added))
            added.Entity.CreatedBy = by;
        await db.SaveChangesAsync();
    }

    private async Task<List<TrackedOrderListItemDto>> ListAsync(FakeCurrentUser tenant, StatementSpy? spy = null)
    {
        await using var read = spy is null ? fixture.CreateContext(tenant) : fixture.CreateContext(tenant, spy);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { PageSize = 25 },
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return [.. page.Value.Items];
    }

    /// <summary>
    /// Ayşe and Mehmet take steps on four orders. Order 1's last two share one instant: Mehmet's, saved after Ayşe's, is
    /// the latest. Order 2's later instant was saved first: Ayşe's step at it is the latest. Order 3 has only the step
    /// it was born with, and order 4 three steps a minute apart. Every order's latest step is the one its timeline, read
    /// newest first, puts on top.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheLatestStep_IsTheLatestInstant_AndOfTwoAtOne_TheOneSavedLast()
    {
        var tenantId = await TenantSeed.TenantAsync(fixture);
        var tenant = FakeCurrentUser.OnTenant(tenantId);
        var ayse = await TenantSeed.UserAsync(fixture, tenantId, AppRoles.TenantAdmin);
        var mehmet = await TenantSeed.UserAsync(fixture, tenantId, AppRoles.StoreStaff);
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.AddRange(Order(1), Order(2), Order(3), Order(4));
            await db.SaveChangesAsync();
        }

        var at = Now.AddMinutes(-30);
        await StepAsync(tenant, 1, ayse, o => o.DismissDuplicate(true, at));
        await StepAsync(tenant, 1, mehmet, o => o.DismissDuplicate(false, at));
        await StepAsync(tenant, 2, ayse, o => o.SetMarkedUpdated(true, at.AddMinutes(5)));
        await StepAsync(tenant, 2, mehmet, o => o.DismissDuplicate(true, at));
        await StepAsync(tenant, 4, mehmet, o => o.DismissDuplicate(true, at));
        await StepAsync(tenant, 4, ayse, o => o.SetMarkedUpdated(true, at.AddMinutes(1)));
        await StepAsync(tenant, 4, mehmet, o => o.DismissDuplicate(false, at.AddMinutes(2)));

        var rows = (await ListAsync(tenant)).ToDictionary(o => o.Number);

        await using var read = fixture.CreateContext(tenant);
        var names = await read
            .Users.Where(u => u.Id == ayse || u.Id == mehmet)
            .ToDictionaryAsync(u => u.Id, u => u.UserName);
        Assert.Equal((TrackedOrderEventKind.DuplicateRestored, names[mehmet]), Step(rows[1]));
        Assert.Equal((TrackedOrderEventKind.OrderMarkedUpdated, names[ayse]), Step(rows[2]));
        Assert.Equal((TrackedOrderEventKind.Created, null), Step(rows[3]));
        Assert.Equal((TrackedOrderEventKind.DuplicateRestored, names[mehmet]), Step(rows[4]));

        // Every order's timeline, newest first, read whole: its top step is the one the row names.
        var timelines = await read
            .TrackedOrders.Include(o => o.Events)
            .AsNoTracking()
            .ToDictionaryAsync(
                o => o.Number,
                o => o.Events.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).First()
            );
        Assert.Equal(4, timelines.Count);
        foreach (var (number, top) in timelines)
            Assert.Equal((top.Kind, top.CreatedBy is { } by ? names[by] : null), Step(rows[number]));
    }

    private static (TrackedOrderEventKind, string?) Step(TrackedOrderListItemDto row) =>
        (row.LastActivity.Kind, row.LastActivity.By?.DisplayName);

    /// <summary>
    /// The page's latest steps are read order by order — the newest step of each, on its own — and the rest of the
    /// tenant's timeline is not numbered to find them. The statement says the rule itself, the latest instant and then
    /// the step saved last: an index read backwards returns the higher id of a tie today, and a plan need not.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePagesLatestSteps_AreReadOrderByOrder()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.AddRange(Order(1), Order(2), Order(3));
            await db.SaveChangesAsync();
        }

        var spy = new StatementSpy();
        Assert.Equal(3, (await ListAsync(tenant, spy)).Count);

        var steps = Assert.Single(spy.Sent, s => s.Sql.Contains("[TrackedOrderEvents]", StringComparison.Ordinal));
        Assert.DoesNotContain("ROW_NUMBER", steps.Sql, StringComparison.Ordinal);
        Assert.Contains("APPLY", steps.Sql, StringComparison.Ordinal);
        Assert.Contains("TOP(1)", steps.Sql, StringComparison.Ordinal);
        Assert.Matches(@"ORDER BY \[t\d*\]\.\[At\] DESC, \[t\d*\]\.\[Id\] DESC", steps.Sql);
    }

    /// <summary>
    /// The sheet prints the day of an order's latest step, its own <see cref="TrackedOrder.LastActivityAt"/>, and
    /// neither what the step was nor who took it: no step is read for it, where it took one look-up per order for up
    /// to 20,000.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSheet_ReadsNoStep()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.AddRange(Order(1), Order(2));
            await db.SaveChangesAsync();
        }
        await StepAsync(tenant, 1, null, o => o.DismissDuplicate(true, Now.AddMinutes(-5)));

        var spy = new StatementSpy();
        await using var read = fixture.CreateContext(tenant, spy);
        var sheet = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            new CsvBuilder(),
            new CsvBuilder()
        ).Handle(new ExportTrackedOrdersQuery { Format = ExportFormat.Csv }, CancellationToken.None);

        Assert.True(sheet.IsSuccess);
        Assert.DoesNotContain(spy.Sent, s => s.Sql.Contains("[TrackedOrderEvents]", StringComparison.Ordinal));
        // The day is still the step's: order 1's dismissal, five minutes before now.
        var day = Now.AddMinutes(-5).AtTenant().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
        Assert.Contains(day, Encoding.UTF8.GetString(sheet.Value), StringComparison.Ordinal);
    }
}
