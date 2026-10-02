using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The shop's invoicing settings. The rule that matters most: changing where invoices go switches the automatic run
/// off — or a move from the demo to live invoicing would invoice every order since the run was switched on, again.
/// </summary>
public class InvoicingSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly SellerIdentity CompleteSeller = new()
    {
        Title = "Altın Kuyumculuk",
        TaxNumber = "1234567890",
        TaxOffice = "Kadıköy",
        AddressLine = "Moda Cad. 1",
        District = "Kadıköy",
        City = "İstanbul",
        WebAddress = "https://altin.example",
    };

    private static readonly ShippingCarrier Carrier = new() { Title = "Yurtiçi Kargo Servisi A.Ş.", TaxNumber = "9860008925" };

    private static PayFlexAccount Account(PayFlexEnvironment environment) =>
        new(environment, 4242, "kuyumcu", "KGA", "KGF", "defaultgb");

    private static InvoicingSettings Ready()
    {
        var settings = new InvoicingSettings();
        settings.UpdateRule(20m, CompleteSeller, Carrier);
        return settings;
    }

    [Fact]
    public void ANewShop_InvoicesInTheDemo_AndCannotIssueUntilTheRuleAndSellerAreSet()
    {
        var settings = new InvoicingSettings();

        Assert.Equal(InvoicingMode.Simulation, settings.Mode);
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue().Error);

        settings.UpdateRule(20m, CompleteSeller with { WebAddress = "" }, Carrier);
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue().Error);

        settings.UpdateRule(20m, CompleteSeller, new ShippingCarrier());
        Assert.Equal(InvoicingErrors.SettingsIncomplete, settings.CanIssue().Error);

        settings.UpdateRule(20m, CompleteSeller, Carrier);
        Assert.True(settings.CanIssue().IsSuccess);
    }

    [Fact]
    public void APayFlexMode_NeedsAnAccountForItsEnvironment()
    {
        var settings = Ready();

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
        var settings = Ready();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.SetAutoIssue(true, Now);

        settings.ChangeMode(InvoicingMode.PayFlexTest);

        Assert.False(settings.AutoIssueEnabled);
        Assert.Null(settings.AutoIssueSince);
    }

    [Fact]
    public void KeepingTheMode_KeepsTheAutomaticRun()
    {
        var settings = Ready();
        settings.SetAutoIssue(true, Now);

        settings.ChangeMode(InvoicingMode.Simulation);

        Assert.True(settings.AutoIssueEnabled);
        Assert.Equal(Now, settings.AutoIssueSince);
    }

    [Fact]
    public void TheAutomaticRun_StartsFromTheMomentItIsSwitchedOn_AndOnlyThen()
    {
        var settings = Ready();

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
        var settings = Ready();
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
        var settings = Ready();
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
        var settings = Ready();

        settings.SetAutoIssue(true, Now);
        Assert.Equal(Now, settings.AutoIssueCheckedUntil);

        settings.SetAutoIssue(false, Now.AddHours(1));
        Assert.Null(settings.AutoIssueCheckedUntil);
    }

    [Fact]
    public void TheCheckpoint_OnlyMovesForward_AndOnlyWhileTheRunIsOn()
    {
        var settings = Ready();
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
        var settings = Ready();
        settings.SetAutoIssue(true, Now);

        Assert.True(settings.HaltAutoIssue(AutoIssueHalt.PayFlexAccount, Now));
        Assert.False(settings.HaltAutoIssue(AutoIssueHalt.PayFlexAccount, Now.AddMinutes(5)));
        Assert.True(settings.HaltAutoIssue(AutoIssueHalt.IkasConnection, Now.AddMinutes(10)));
        Assert.Equal(Now.AddMinutes(10), settings.AutoIssueHaltedAt);
    }

    [Fact]
    public void WhateverTheOwnerSaves_LiftsAHalt()
    {
        var settings = Ready();
        settings.SetAutoIssue(true, Now);

        settings.HaltAutoIssue(AutoIssueHalt.Settings, Now);
        settings.UpdateRule(25m, CompleteSeller, Carrier);
        Assert.Null(settings.AutoIssueHalt);

        settings.HaltAutoIssue(AutoIssueHalt.PayFlexAccount, Now);
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        Assert.Null(settings.AutoIssueHalt);
        Assert.True(settings.AutoIssueEnabled);
    }

    [Fact]
    public void ChangingTheMode_ClearsTheCheckpointAndAnyHalt_WithTheRun()
    {
        var settings = Ready();
        settings.SetPayFlexAccount(Account(PayFlexEnvironment.Test), "protected", Now);
        settings.SetAutoIssue(true, Now);
        settings.HaltAutoIssue(AutoIssueHalt.IkasConnection, Now);

        settings.ChangeMode(InvoicingMode.PayFlexTest);

        Assert.False(settings.AutoIssueEnabled);
        Assert.Null(settings.AutoIssueCheckedUntil);
        Assert.Null(settings.AutoIssueHalt);
    }

    [Fact]
    public void ThePasswordsPurpose_NamesTheShop() =>
        Assert.NotEqual(InvoicingSettings.SecretPurpose(1), InvoicingSettings.SecretPurpose(2));
}
