using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Background;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The tenant's invoicing settings. The rule that matters most: changing where invoices go switches the automatic run
/// off — or a move from the demo to live invoicing would invoice every order since the run was switched on, again.
/// </summary>
public class InvoicingSettingsTests
{
    [Fact]
    public void ANewTenant_InvoicesInTheDemo_AndCannotIssueUntilTheRuleAndSellerAreSet()
    {
        var settings = new InvoicingSettings();

        Assert.Equal(InvoicingMode.Simulation, settings.Mode);
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.ChannelOrder).Error);

        settings.UpdateRule(20m, TaxSchemes.DefaultOnlineItemName, Seller with { WebAddress = "" }, Carrier);
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.ChannelOrder).Error);

        settings.UpdateRule(20m, TaxSchemes.DefaultOnlineItemName, Seller, new ShippingCarrier());
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.ChannelOrder).Error);

        settings.UpdateRule(20m, TaxSchemes.DefaultOnlineItemName, Seller, Carrier);
        Assert.True(settings.CanIssue(InvoiceSourceKind.ChannelOrder).IsSuccess);
    }

    [Fact]
    public void ANewTenant_NamesItsOnlineOrdersAfterTheDefault_AndAnOrderCannotBeInvoicedWithoutAName()
    {
        var settings = Settings();
        Assert.Equal("Kişiselleştirilebilir takı", new InvoicingSettings().OnlineItemName);
        Assert.True(settings.CanIssue(InvoiceSourceKind.ChannelOrder).IsSuccess);

        settings.UpdateRule(20m, "  ", Seller, Carrier);

        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.ChannelOrder).Error);
        // A fiş names its own pieces: the order's word is none of its business.
        Assert.True(settings.CanIssue(InvoiceSourceKind.SaleDocument).IsSuccess);
    }

    [Fact]
    public void APayFlexMode_NeedsAnAccountForItsEnvironment()
    {
        var settings = Settings();

        Assert.Equal(InvoicingErrors.PayFlexAccountMissing, settings.ChangeMode(InvoicingMode.PayFlexTest).Error);

        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        Assert.True(settings.ChangeMode(InvoicingMode.PayFlexTest).IsSuccess);

        // A test account is not a live one.
        Assert.Equal(InvoicingErrors.PayFlexAccountMissing, settings.ChangeMode(InvoicingMode.PayFlexLive).Error);
        Assert.Equal(InvoicingMode.PayFlexTest, settings.Mode);
    }

    [Fact]
    public void WhetherAModeCouldBeChosen_IsAskedWithoutChoosingIt_AndIsTheChangesOwnAnswer()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.SetAutoIssue(true, Now);

        Assert.True(settings.CanChangeModeTo(InvoicingMode.Simulation).IsSuccess);
        Assert.True(settings.CanChangeModeTo(InvoicingMode.PayFlexTest).IsSuccess);
        Assert.Equal(InvoicingErrors.PayFlexAccountMissing, settings.CanChangeModeTo(InvoicingMode.PayFlexLive).Error);

        // Asking moved nothing — the run a real change would have switched off is still on.
        Assert.Equal(InvoicingMode.Simulation, settings.Mode);
        Assert.True(settings.AutoIssueEnabled);

        // And each answer is the one the change then gives.
        foreach (var mode in Enum.GetValues<InvoicingMode>())
        {
            var asked = settings.CanChangeModeTo(mode);
            Assert.Equal(asked.IsSuccess, settings.ChangeMode(mode).IsSuccess);
        }
    }

    [Fact]
    public void ChangingTheMode_SwitchesTheAutomaticRunOff()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.SetAutoIssue(true, Now);

        settings.ChangeMode(InvoicingMode.PayFlexTest);

        Assert.False(settings.AutoIssueEnabled);
        Assert.Null(settings.AutoIssueSince);
    }

    [Fact]
    public void KeepingTheMode_KeepsTheAutomaticRun()
    {
        var settings = Settings();
        settings.SetAutoIssue(true, Now);

        settings.ChangeMode(InvoicingMode.Simulation);

        Assert.True(settings.AutoIssueEnabled);
        Assert.Equal(Now, settings.AutoIssueSince);
    }

    [Fact]
    public void TheAutomaticRun_StartsFromTheMomentItIsSwitchedOn_AndOnlyThen()
    {
        var settings = Settings();

        settings.SetAutoIssue(true, Now);
        settings.SetAutoIssue(true, Now.AddHours(5));
        Assert.Equal(Now, settings.AutoIssueSince);

        settings.SetAutoIssue(false, Now.AddHours(6));
        Assert.Null(settings.AutoIssueSince);

        settings.SetAutoIssue(true, Now.AddDays(1));
        Assert.Equal(Now.AddDays(1), settings.AutoIssueSince);
    }

    /// <summary>
    /// Switched on from a day the owner chose: the orders placed since that day are the run's, and its first turn reads
    /// from there — an order placed then and paid since is found.
    /// </summary>
    [Fact]
    public void TheAutomaticRun_SwitchedOnFromAChosenDay_InvoicesAndReadsFromIt()
    {
        var settings = Settings();
        var chosen = Now.AddDays(-2);

        Assert.True(settings.SetAutoIssue(true, Now, chosen).IsSuccess);

        Assert.Equal(chosen, settings.AutoIssueSince);
        Assert.Equal(chosen, settings.AutoIssueCheckedUntil);
        Assert.Equal(Now, settings.AutoIssueSwitchedOnAt);
    }

    [Fact]
    public void AChosenMomentAfterNow_IsNow()
    {
        var settings = Settings();

        settings.SetAutoIssue(true, Now, Now.AddHours(1));

        Assert.Equal((Now, Now), (settings.AutoIssueSince, settings.AutoIssueCheckedUntil));
    }

    [Fact]
    public void TheAutomaticRun_CannotStartBeforeInvoicesCanBeIssued()
    {
        var settings = new InvoicingSettings();

        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.SetAutoIssue(true, Now).Error);
        Assert.False(settings.AutoIssueEnabled);
    }

    [Fact]
    public void AnAccountForAnotherEnvironment_SendsTheTenantBackToTheDemo()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.ChangeMode(InvoicingMode.PayFlexTest);
        settings.SetAutoIssue(true, Now);

        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Live), "protected", Now);

        Assert.Equal(InvoicingMode.Simulation, settings.Mode);
        Assert.False(settings.AutoIssueEnabled);
    }

    [Fact]
    public void ForgettingTheAccount_SendsTheTenantBackToTheDemo()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.ChangeMode(InvoicingMode.PayFlexTest);

        settings.ClearPayFlexAccount();

        Assert.Equal(InvoicingMode.Simulation, settings.Mode);
        Assert.Null(settings.PayFlexAccount);
        Assert.Null(settings.PayFlexProtectedPassword);
    }

    [Fact]
    public void SwitchingTheRunOn_StartsItsCheckpointThere_AndOffClearsIt()
    {
        var settings = Settings();

        settings.SetAutoIssue(true, Now);
        Assert.Equal(Now, settings.AutoIssueCheckedUntil);

        settings.SetAutoIssue(false, Now.AddHours(1));
        Assert.Null(settings.AutoIssueCheckedUntil);
    }

    [Fact]
    public void TheCheckpoint_OnlyMovesForward_AndOnlyWhileTheRunIsOn()
    {
        var settings = Settings();
        settings.AdvanceAutoIssue(Now);
        Assert.Null(settings.AutoIssueCheckedUntil);

        settings.SetAutoIssue(true, Now);
        settings.AdvanceAutoIssue(Now.AddHours(2));
        settings.AdvanceAutoIssue(Now.AddHours(1));

        Assert.Equal(Now.AddHours(2), settings.AutoIssueCheckedUntil);
    }

    [Fact]
    public void TheClosureWatermark_OnlyMovesForward_AndIsIndependentOfTheRun()
    {
        var settings = Settings();
        Assert.Null(settings.ClosuresCheckedUntil);

        settings.AdvanceClosureCheck(Now.AddHours(2));
        settings.AdvanceClosureCheck(Now.AddHours(1));
        Assert.Equal(Now.AddHours(2), settings.ClosuresCheckedUntil);

        // Switching automatic invoicing on and off does not touch it.
        settings.SetAutoIssue(true, Now);
        settings.SetAutoIssue(false, Now.AddHours(3));
        Assert.Equal(Now.AddHours(2), settings.ClosuresCheckedUntil);
    }

    [Fact]
    public void AHalt_IsNewsOnce_SoTheOwnerIsToldOnce()
    {
        var settings = Settings();
        settings.SetAutoIssue(true, Now);

        Assert.True(settings.HaltAutoIssue(AutoIssueHalt.PayFlexAccount, Now));
        Assert.False(settings.HaltAutoIssue(AutoIssueHalt.PayFlexAccount, Now.AddMinutes(5)));
        Assert.True(settings.HaltAutoIssue(AutoIssueHalt.IkasConnection, Now.AddMinutes(10)));
        Assert.Equal(Now.AddMinutes(10), settings.AutoIssueHaltedAt);
    }

    [Fact]
    public void WhateverTheOwnerSaves_LiftsAHalt()
    {
        var settings = Settings();
        settings.SetAutoIssue(true, Now);

        settings.HaltAutoIssue(AutoIssueHalt.Settings, Now);
        settings.UpdateRule(25m, TaxSchemes.DefaultOnlineItemName, Seller, Carrier);
        Assert.Null(settings.AutoIssueHalt);

        settings.HaltAutoIssue(AutoIssueHalt.PayFlexAccount, Now);
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        Assert.Null(settings.AutoIssueHalt);
        Assert.True(settings.AutoIssueEnabled);
    }

    [Fact]
    public void ChangingTheMode_ClearsTheCheckpointAndAnyHalt_WithTheRun()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.SetAutoIssue(true, Now);
        settings.HaltAutoIssue(AutoIssueHalt.IkasConnection, Now);

        settings.ChangeMode(InvoicingMode.PayFlexTest);

        Assert.False(settings.AutoIssueEnabled);
        Assert.Null(settings.AutoIssueCheckedUntil);
        Assert.Null(settings.AutoIssueHalt);
    }

    [Fact]
    public void ALiveTenant_CannotIssue_OnAServerThatDoesNotIssueLiveInvoices()
    {
        // The test database is restored from production: a tenant's live mode arrives with it, and the screen must not
        // offer what the server will refuse.
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Live), "protected", Now);
        Assert.True(settings.ChangeMode(InvoicingMode.PayFlexLive).IsSuccess);

        var locked = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: true, Now);
        Assert.False(locked.CanIssueOnline);
        Assert.False(locked.CanIssueCounter);

        var allowed = InvoicingSettingsDto.From(settings, liveAllowed: true, passwordOpens: true, Now);
        Assert.True(allowed.CanIssueOnline);
        Assert.True(allowed.CanIssueCounter);
    }

    [Fact]
    public void TheScreenIsTold_WhichSalesTheTenantCanInvoice()
    {
        // A counter-only tenant in the demo: its seller is all it has set, and all a fiş's invoice needs.
        var counterOnly = new InvoicingSettings();
        counterOnly.UpdateRule(
            null,
            TaxSchemes.DefaultOnlineItemName,
            Seller with
            {
                WebAddress = "",
            },
            new ShippingCarrier()
        );

        var told = InvoicingSettingsDto.From(counterOnly, liveAllowed: false, passwordOpens: true, Now);

        Assert.True(told.CanIssueCounter);
        Assert.False(told.CanIssueOnline);
    }

    [Theory]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, true, true)]
    public void ThroughPayFlex_ASaleIsInvoicedOnlyWhereTheAccountHasAPrefixForIt(
        bool online,
        bool counter,
        bool canCounter,
        bool canOnline
    )
    {
        var settings = Settings();
        var account = Account(PayFlexEnvironment.Test) with
        {
            OnlineEArchivePrefix = online ? "ARI" : null,
            CounterEArchivePrefix = counter ? "KGA" : null,
        };
        settings.SetPayFlexAccount(account, "protected", Now);
        Assert.True(settings.ChangeMode(InvoicingMode.PayFlexTest).IsSuccess);

        var told = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: true, Now);

        Assert.Equal((canCounter, canOnline), (told.CanIssueCounter, told.CanIssueOnline));
    }

    [Fact]
    public void APasswordThatWillNotOpen_InvoicesNothingThroughPayFlex()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.ChangeMode(InvoicingMode.PayFlexTest);

        var told = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: false, Now);

        Assert.False(told.CanIssueOnline);
        Assert.False(told.CanIssueCounter);
    }

    // ── "The automatic run is not running" ─────────────────────────────────────────────────────────────────────
    //
    // The owner's screen used to work this out itself, from its own copy of the schedule and the browser's clock.

    /// <summary>The run switched on at <see cref="Now"/>, its checkpoint there too.</summary>
    private static InvoicingSettings RunningSince()
    {
        var settings = Settings();
        Assert.True(settings.SetAutoIssue(true, Now).IsSuccess);
        return settings;
    }

    [Fact]
    public void ARunThatGotThroughATurnLately_IsRunning()
    {
        var settings = RunningSince();

        // Just switched on, a turn late, two turns late: nothing to tell the owner yet.
        Assert.False(settings.AutoIssueStalled(Now));
        Assert.False(settings.AutoIssueStalled(Now + InvoicingSettings.AutoIssueEvery));
        Assert.False(settings.AutoIssueStalled(Now + 3 * InvoicingSettings.AutoIssueEvery));
    }

    [Fact]
    public void ARunThatHasNotGotThroughATurnForThreeTurns_IsNotRunning()
    {
        var settings = RunningSince();
        var late = Now + 3 * InvoicingSettings.AutoIssueEvery + TimeSpan.FromSeconds(1);

        Assert.True(settings.AutoIssueStalled(late));

        // A turn that gets through moves the checkpoint, and the run is running again.
        settings.AdvanceAutoIssue(late);
        Assert.False(settings.AutoIssueStalled(late));
    }

    /// <summary>
    /// Started from a day before the switch, its checkpoint stands at that day until a turn gets through — and says
    /// nothing about whether the run is running: that is judged from the switch, and the screen prints the switch.
    /// </summary>
    [Fact]
    public void ARunStartedFromAChosenDay_IsJudgedFromTheSwitch()
    {
        var settings = Settings();
        settings.SetAutoIssue(true, Now, Now.AddDays(-2));
        var late = Now + 3 * InvoicingSettings.AutoIssueEvery + TimeSpan.FromSeconds(1);

        Assert.Equal(Now, settings.AutoIssueLookedAt);
        Assert.False(settings.AutoIssueStalled(Now + 3 * InvoicingSettings.AutoIssueEvery));
        Assert.True(settings.AutoIssueStalled(late));

        settings.AdvanceAutoIssue(Now.AddMinutes(1));
        Assert.Equal(Now.AddMinutes(1), settings.AutoIssueLookedAt);
    }

    [Fact]
    public void ARunThatIsOffOrHalted_IsNotStalled_HoweverLongAgoItLastRan()
    {
        var aDayOn = Now.AddDays(1);

        // Never switched on: there is no run to be stopped.
        Assert.False(Settings().AutoIssueStalled(aDayOn));

        // Halted: the owner was told why, and what to fix — that message is the one the screen shows.
        var halted = RunningSince();
        halted.HaltAutoIssue(AutoIssueHalt.IkasConnection, Now);
        Assert.False(halted.AutoIssueStalled(aDayOn));

        // The halt lifted and still nothing got through: now it is a stall.
        halted.LiftAutoIssueHalt();
        Assert.True(halted.AutoIssueStalled(aDayOn));

        // Switched off, the checkpoint goes with it.
        var off = RunningSince();
        off.SetAutoIssue(false, Now.AddHours(1));
        Assert.False(off.AutoIssueStalled(aDayOn));
    }

    [Fact]
    public void TheScreenIsTold_ByTheMomentTheSettingsAreReadAt()
    {
        var settings = RunningSince();

        var fresh = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: true, Now.AddMinutes(2));
        var late = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: true, Now.AddHours(1));

        Assert.False(fresh.AutoIssueStalled);
        Assert.True(late.AutoIssueStalled);
        // What the screen prints beside the verdict is still there, and the same in both.
        Assert.Equal((Now, Now), (fresh.AutoIssueCheckedUntil, late.AutoIssueCheckedUntil));
    }

    [Fact]
    public void TheJobIsScheduled_AtTheIntervalTheVerdictIsJudgedBy()
    {
        // One figure for both: the cron is written from it, so moving the schedule moves "not running" with it —
        // which a copy of the five minutes kept on a screen never did.
        Assert.Equal(TimeSpan.FromMinutes(5), InvoicingSettings.AutoIssueEvery);
        Assert.Equal("*/5 * * * *", InvoiceAutoIssueJob.Schedule);
    }

    [Fact]
    public void ATenantThatNeverSavedAnySettings_HasNoRunToBeStopped() =>
        Assert.False(
            InvoicingSettingsDto.From(null, liveAllowed: false, passwordOpens: true, Now.AddYears(1)).AutoIssueStalled
        );

    [Fact]
    public void ThePasswordsPurpose_NamesTheTenant() =>
        Assert.NotEqual(InvoicingSettings.SecretPurpose(1), InvoicingSettings.SecretPurpose(2));

    [Fact]
    public void ACounterInvoice_NeedsTheSeller_AndNeitherCarrierNorWebAddressNorShare()
    {
        var settings = new InvoicingSettings();
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.SaleDocument).Error);

        // A tenant that only sells over the counter ships nothing and has no site.
        settings.UpdateRule(
            null,
            TaxSchemes.DefaultOnlineItemName,
            Seller with
            {
                WebAddress = "",
            },
            new ShippingCarrier()
        );

        Assert.True(settings.CanIssue(InvoiceSourceKind.SaleDocument).IsSuccess);
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.ChannelOrder).Error);
    }

    [Fact]
    public void TheAutomaticRun_NeedsWhatAnOnlineInvoiceNeeds()
    {
        var settings = new InvoicingSettings();
        settings.UpdateRule(
            null,
            TaxSchemes.DefaultOnlineItemName,
            Seller with
            {
                WebAddress = "",
            },
            new ShippingCarrier()
        );

        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.SetAutoIssue(true, Now).Error);
        Assert.False(settings.AutoIssueEnabled);
    }

    [Fact]
    public void ThePrefix_IsTheOneForTheKindAndWhereItWasSold()
    {
        var account = Account();

        Assert.Equal("ARI", account.PrefixFor(InvoiceKind.EArchive, InvoiceSourceKind.ChannelOrder));
        Assert.Equal("KGA", account.PrefixFor(InvoiceKind.EArchive, InvoiceSourceKind.SaleDocument));
        Assert.Equal("KGF", account.PrefixFor(InvoiceKind.EInvoice, InvoiceSourceKind.ChannelOrder));
        Assert.Equal("KGF", account.PrefixFor(InvoiceKind.EInvoice, InvoiceSourceKind.SaleDocument));
    }

    [Fact]
    public void ATenantWithoutACounterPrefix_HasNoneToNumberACounterInvoiceFrom()
    {
        var account = Account() with { CounterEArchivePrefix = null };

        Assert.Null(account.PrefixFor(InvoiceKind.EArchive, InvoiceSourceKind.SaleDocument));
        Assert.Equal("ARI", account.PrefixFor(InvoiceKind.EArchive, InvoiceSourceKind.ChannelOrder));
    }
}
