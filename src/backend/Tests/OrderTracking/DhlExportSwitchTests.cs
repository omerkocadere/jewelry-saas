using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Application.OrderTracking.Setup.SetDhlExport;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>The owner's switch for DHL's shipment export: off for every tenant until turned on, and the setup says which.</summary>
[Collection(SqlServerCollection.Name)]
public class DhlExportSwitchTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    private static readonly DhlExportOptions Cutoff = new() { LastRefusedShipDay = new DateOnly(2026, 10, 15) };

    private async Task<DhlExportSetupDto> SetupOfAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        var setup = await new GetOrderTrackingSetupQueryHandler(
            read,
            new FixedTimeProvider(Now),
            Options.Create(Cutoff)
        ).Handle(new GetOrderTrackingSetupQuery(), CancellationToken.None);
        return setup.Value.Dhl;
    }

    [RequiresDockerFact]
    public async Task TheSwitch_StartsOff()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            await OrderTrackingSettingsStore.GetOrCreateAsync(db, Now, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(tenant);
        var settings = await read.OrderTrackingSettings.AsNoTracking().SingleAsync();
        Assert.False(settings.DhlExportOn);

        // A tenant with no row yet reads off too.
        Assert.False((await SetupOfAsync(FakeCurrentUser.ATenant())).On);
    }

    [RequiresDockerFact]
    public async Task TheOwnerTurnsItOn_AndTheSetupSaysSo()
    {
        var tenant = FakeCurrentUser.ATenant();

        await using (var write = fixture.CreateContext(tenant))
        {
            var result = await new SetDhlExportCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetDhlExportCommand(true),
                CancellationToken.None
            );
            Assert.True(result.IsSuccess);
        }

        var dhl = await SetupOfAsync(tenant);
        Assert.True(dhl.On);
        Assert.Equal(new DateOnly(2026, 10, 15), dhl.LastRefusedShipDay);
        Assert.Equal(60, dhl.MatchWindowDays);

        await using (var write = fixture.CreateContext(tenant))
            await new SetDhlExportCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetDhlExportCommand(false),
                CancellationToken.None
            );
        Assert.False((await SetupOfAsync(tenant)).On);
    }

    [Fact]
    public void WithoutConfiguration_ProductionsCutoffIsTheDefault()
    {
        Assert.Equal(new DateOnly(2026, 11, 4), new DhlExportOptions().LastRefusedShipDay);
    }
}
