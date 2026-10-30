using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Compliance;

[Collection(SqlServerCollection.Name)]
public class ComplianceNotifierTests(SqlServerFixture fixture)
{
    private sealed class RecordingBus : INotificationEventBus
    {
        public List<(int UserId, NotificationSseEvent Event)> Published { get; } = [];

        public ChannelReader<NotificationSseEvent> Subscribe(int userId) => throw new NotSupportedException();

        public void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader) =>
            throw new NotSupportedException();

        public void Publish(int userId, NotificationSseEvent evt) => Published.Add((userId, evt));
    }

    private static ComplianceNotifier Notifier(ApplicationDbContext db) =>
        new(db, new TenantOwnerNotifier(db, new RoleQueries(db), new RecordingBus()));

    private async Task<List<Notification>> RowsOfAsync(int userId)
    {
        await using var db = fixture.CreateContext();
        return await db
            .Notifications.IgnoreQueryFilters()
            .Where(n => n.RecipientUserId == userId)
            .OrderBy(n => n.Id)
            .ToListAsync();
    }

    [RequiresDockerFact]
    public async Task AReview_IsToldToTheShopsOwnersOnly()
    {
        var shopA = await ShopSeed.ShopAsync(fixture);
        var shopB = await ShopSeed.ShopAsync(fixture);
        var ownerA = await ShopSeed.UserAsync(fixture, shopA, Roles.TenantAdmin);
        var staffA = await ShopSeed.UserAsync(fixture, shopA, Roles.StoreStaff);
        var ownerB = await ShopSeed.UserAsync(fixture, shopB, Roles.TenantAdmin);

        await using (var db = fixture.CreateContext(DataScope.Shop(shopA)))
            await Notifier(db).ReviewRequestedAsync(5, CancellationToken.None);

        var told = Assert.Single(await RowsOfAsync(ownerA));
        Assert.Equal(NotificationType.ComplianceReviewRequested, told.Type);
        Assert.Equal(5, told.ReferenceId);
        Assert.Equal(shopA, told.TenantId);
        Assert.Empty(await RowsOfAsync(staffA));
        Assert.Empty(await RowsOfAsync(ownerB));
    }

    [RequiresDockerFact]
    public async Task AnUnavailableList_IsToldOnce_UntilTheOwnerReadsIt()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var owner = await ShopSeed.UserAsync(fixture, shop, Roles.TenantAdmin);

        async Task Tell()
        {
            await using var db = fixture.CreateContext(DataScope.Shop(shop));
            await Notifier(db).ListUnavailableAsync(null, CancellationToken.None);
        }

        await Tell();
        await Tell();
        Assert.Equal(shop, Assert.Single(await RowsOfAsync(owner)).TenantId);

        await using (var db = fixture.CreateContext())
            await db
                .Notifications.IgnoreQueryFilters()
                .Where(n => n.RecipientUserId == owner)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));

        await Tell();
        Assert.Equal(2, (await RowsOfAsync(owner)).Count);
    }
}
