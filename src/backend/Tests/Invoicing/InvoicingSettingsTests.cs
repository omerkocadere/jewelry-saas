using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The shop's invoicing settings. The rule that matters most: changing where invoices go switches the automatic run
/// off — or a move from the demo to live invoicing would invoice every order since the run was switched on, again.
/// </summary>
public class InvoicingSettingsTests
{
    [Fact]
    public void ANewShop_InvoicesInTheDemo_AndCannotIssueUntilTheRuleAndSellerAreSet()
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
    public void ANewShop_NamesItsOnlineOrdersAfterTheDefault_AndAnOrderCannotBeInvoicedWithoutAName()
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

    [Fact]
    public void TheAutomaticRun_CannotStartBeforeInvoicesCanBeIssued()
    {
        var settings = new InvoicingSettings();

        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.SetAutoIssue(true, Now).Error);
        Assert.False(settings.AutoIssueEnabled);
    }

    [Fact]
    public void AnAccountForAnotherEnvironment_SendsTheShopBackToTheDemo()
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
    public void ForgettingTheAccount_SendsTheShopBackToTheDemo()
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
    public void ALiveShop_CannotIssue_OnAServerThatDoesNotIssueLiveInvoices()
    {
        // The test database is restored from production: a shop's live mode arrives with it, and the screen must not
        // offer what the server will refuse.
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Live), "protected", Now);
        Assert.True(settings.ChangeMode(InvoicingMode.PayFlexLive).IsSuccess);

        var locked = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: true);
        Assert.False(locked.CanIssueOnline);
        Assert.False(locked.CanIssueCounter);

        var allowed = InvoicingSettingsDto.From(settings, liveAllowed: true, passwordOpens: true);
        Assert.True(allowed.CanIssueOnline);
        Assert.True(allowed.CanIssueCounter);
    }

    [Fact]
    public void TheScreenIsTold_WhichSalesTheShopCanInvoice()
    {
        // A counter-only shop in the demo: its seller is all it has set, and all a fiş's invoice needs.
        var counterOnly = new InvoicingSettings();
        counterOnly.UpdateRule(null, TaxSchemes.DefaultOnlineItemName, Seller with { WebAddress = "" }, new ShippingCarrier());

        var told = InvoicingSettingsDto.From(counterOnly, liveAllowed: false, passwordOpens: true);

        Assert.True(told.CanIssueCounter);
        Assert.False(told.CanIssueOnline);
    }

    [Theory]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, true, true)]
    public void ThroughPayFlex_ASaleIsInvoicedOnlyWhereTheAccountHasAPrefixForIt(bool online, bool counter, bool canCounter, bool canOnline)
    {
        var settings = Settings();
        var account = Account(PayFlexEnvironment.Test) with
        {
            OnlineEArchivePrefix = online ? "ARI" : null,
            CounterEArchivePrefix = counter ? "KGA" : null,
        };
        settings.SetPayFlexAccount(account, "protected", Now);
        Assert.True(settings.ChangeMode(InvoicingMode.PayFlexTest).IsSuccess);

        var told = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: true);

        Assert.Equal((canCounter, canOnline), (told.CanIssueCounter, told.CanIssueOnline));
        Assert.Equal((online ? "ARI" : null, counter ? "KGA" : null), (told.PayFlexAccount!.OnlineEArchivePrefix, told.PayFlexAccount.CounterEArchivePrefix));
    }

    [Fact]
    public void APasswordThatWillNotOpen_InvoicesNothingThroughPayFlex()
    {
        var settings = Settings();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.ChangeMode(InvoicingMode.PayFlexTest);

        var told = InvoicingSettingsDto.From(settings, liveAllowed: false, passwordOpens: false);

        Assert.False(told.CanIssueOnline);
        Assert.False(told.CanIssueCounter);
    }

    [Fact]
    public void ThePasswordsPurpose_NamesTheShop() =>
        Assert.NotEqual(InvoicingSettings.SecretPurpose(1), InvoicingSettings.SecretPurpose(2));

    [Fact]
    public void ACounterInvoice_NeedsTheSeller_AndNeitherCarrierNorWebAddressNorShare()
    {
        var settings = new InvoicingSettings();
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.SaleDocument).Error);

        // A shop that only sells over the counter ships nothing and has no site.
        settings.UpdateRule(null, TaxSchemes.DefaultOnlineItemName, Seller with { WebAddress = "" }, new ShippingCarrier());

        Assert.True(settings.CanIssue(InvoiceSourceKind.SaleDocument).IsSuccess);
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue(InvoiceSourceKind.ChannelOrder).Error);
    }

    [Fact]
    public void TheAutomaticRun_NeedsWhatAnOnlineInvoiceNeeds()
    {
        var settings = new InvoicingSettings();
        settings.UpdateRule(null, TaxSchemes.DefaultOnlineItemName, Seller with { WebAddress = "" }, new ShippingCarrier());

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
    public void AShopWithoutACounterPrefix_HasNoneToNumberACounterInvoiceFrom()
    {
        var account = Account() with { CounterEArchivePrefix = null };

        Assert.Null(account.PrefixFor(InvoiceKind.EArchive, InvoiceSourceKind.SaleDocument));
        Assert.Equal("ARI", account.PrefixFor(InvoiceKind.EArchive, InvoiceSourceKind.ChannelOrder));
    }
}
