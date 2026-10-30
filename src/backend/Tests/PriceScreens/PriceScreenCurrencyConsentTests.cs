using FluentValidation.TestHelper;
using KuyumSmart.Application.Tenants.UpdatePriceScreenCurrencies;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>
/// Foreign notes reach a price screen only over an admin's accepted legal notice — a screen quoting
/// FX counts as evidence of unlicensed currency trade (issue #242).
/// </summary>
[Collection(SqlServerCollection.Name)]
public class PriceScreenCurrencyConsentTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 9, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly UpdatePriceScreenCurrenciesCommandValidator _validator = new(new FakeLocalizer());

    [Fact]
    public void TurningCurrenciesOn_WithoutAcceptingTheNotice_IsRefused() =>
        _validator
            .TestValidate(new UpdatePriceScreenCurrenciesCommand(Show: true, AcceptLegalNotice: false))
            .ShouldHaveValidationErrorFor(x => x.AcceptLegalNotice);

    [Fact]
    public void TurningThemOn_OverTheNotice_IsAccepted() =>
        _validator
            .TestValidate(new UpdatePriceScreenCurrenciesCommand(Show: true, AcceptLegalNotice: true))
            .ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void TurningThemOff_NeedsNoNotice() =>
        _validator
            .TestValidate(new UpdatePriceScreenCurrenciesCommand(Show: false, AcceptLegalNotice: false))
            .ShouldNotHaveAnyValidationErrors();

    /// <summary>Who accepted, and when, is the record the tenant keeps; switching off does not erase it.</summary>
    [RequiresDockerFact]
    public async Task AcceptingTheNotice_RecordsWhoAndWhen_AndSwitchingOffKeepsTheRecord()
    {
        var us = await EnsureSettingsAsync();
        var admin = new FakeCurrentUser { TenantId = us, UserId = 42 };

        await using (var db = fixture.CreateContext(admin))
            Assert.True(
                (
                    await new UpdatePriceScreenCurrenciesCommandHandler(db, admin, new FixedTimeProvider(Now)).Handle(
                        new UpdatePriceScreenCurrenciesCommand(Show: true, AcceptLegalNotice: true),
                        CancellationToken.None
                    )
                ).IsSuccess
            );

        await using (var db = fixture.CreateContext(admin))
            await new UpdatePriceScreenCurrenciesCommandHandler(
                db,
                admin,
                new FixedTimeProvider(Now.AddDays(1))
            ).Handle(
                new UpdatePriceScreenCurrenciesCommand(Show: false, AcceptLegalNotice: false),
                CancellationToken.None
            );

        await using var read = fixture.CreateContext();
        var settings = await read.TenantSettings.IgnoreQueryFilters().SingleAsync(s => s.TenantId == us);

        Assert.False(settings.ShowCurrenciesOnPriceScreens);
        Assert.Equal(Now, settings.PriceScreenCurrencyConsentAt);
        Assert.Equal(42, settings.PriceScreenCurrencyConsentBy);
    }

    /// <summary>
    /// The record is the tenant's liability, so it must be the tenant's own admin who accepts it — a
    /// SuperAdmin impersonating that admin would otherwise sign in the owner's name.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnImpersonatingSuperAdmin_CannotAcceptTheNotice_ButCanTurnCurrenciesOff()
    {
        var us = await EnsureSettingsAsync();
        var support = new FakeCurrentUser
        {
            TenantId = us,
            UserId = 42,
            ImpersonatorId = 1,
        };

        await using (var db = fixture.CreateContext())
            await db
                .TenantSettings.IgnoreQueryFilters()
                .Where(s => s.TenantId == us)
                .ExecuteUpdateAsync(s =>
                    s.SetProperty(x => x.ShowCurrenciesOnPriceScreens, false)
                        .SetProperty(x => x.PriceScreenCurrencyConsentBy, (int?)null)
                );

        Result on;
        await using (var db = fixture.CreateContext(support))
            on = await new UpdatePriceScreenCurrenciesCommandHandler(db, support, new FixedTimeProvider(Now)).Handle(
                new UpdatePriceScreenCurrenciesCommand(Show: true, AcceptLegalNotice: true),
                CancellationToken.None
            );

        Result off;
        await using (var db = fixture.CreateContext(support))
            off = await new UpdatePriceScreenCurrenciesCommandHandler(db, support, new FixedTimeProvider(Now)).Handle(
                new UpdatePriceScreenCurrenciesCommand(Show: false, AcceptLegalNotice: false),
                CancellationToken.None
            );

        await using var read = fixture.CreateContext();
        var settings = await read.TenantSettings.IgnoreQueryFilters().SingleAsync(s => s.TenantId == us);

        Assert.Equal("PriceScreen.Currencies.ImpersonatedConsent", on.Error.Code);
        Assert.True(off.IsSuccess);
        Assert.False(settings.ShowCurrenciesOnPriceScreens);
        Assert.Null(settings.PriceScreenCurrencyConsentBy);
    }

    /// <summary>A tenant with a settings row; its id.</summary>
    private async Task<int> EnsureSettingsAsync()
    {
        await using var db = fixture.CreateContext();

        if (!await db.Tenants.IgnoreQueryFilters().AnyAsync())
        {
            db.Tenants.Add(new Domain.Tenants.Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var tenantId = await db.Tenants.IgnoreQueryFilters().OrderBy(t => t.Id).Select(t => t.Id).FirstAsync();

        if (!await db.TenantSettings.IgnoreQueryFilters().AnyAsync(s => s.TenantId == tenantId))
        {
            db.TenantSettings.Add(new Domain.Tenants.TenantSettings { TenantId = tenantId });
            await db.SaveChangesAsync();
        }

        return tenantId;
    }
}
