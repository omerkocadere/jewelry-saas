using FluentValidation.TestHelper;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.CompletePairing;
using KuyumSmart.Application.PriceScreens.OpenPairing;
using KuyumSmart.Infrastructure.Services.PriceScreens;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>The TV's side of pairing: ask for a code, then ask whether a phone has claimed it.</summary>
public class PriceScreenPairingCommandsTests
{
    private static readonly PairedScreen Screen = new(TenantId: 7, StoreId: 3, ScreenId: 11);

    private readonly PriceScreenPairings _pairings = new(new ManualTimeProvider(new DateTimeOffset(2026, 9, 28, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public async Task Opening_HandsTheTvACodeAndItsSecret()
    {
        var result = await new OpenPriceScreenPairingCommandHandler(_pairings).Handle(new OpenPriceScreenPairingCommand(), default);

        Assert.True(_pairings.IsPending(result.Value.Code));
    }

    [Fact]
    public async Task Completing_BeforeAPhoneClaimsIt_SaysNotYet()
    {
        var ticket = _pairings.Open()!;

        var result = await Complete(ticket.Code, ticket.Secret);

        Assert.False(result.Value.Paired);
    }

    [Fact]
    public async Task Completing_OnceClaimed_NamesTheScreen()
    {
        var ticket = _pairings.Open()!;
        _pairings.Claim(ticket.Code, Screen);

        var result = await Complete(ticket.Code, ticket.Secret);

        Assert.True(result.Value.Paired);
        Assert.Equal(Screen, result.Value.Screen);
    }

    /// <summary>The TV reads "not found" as "show a fresh code" — expired, collected or never issued alike.</summary>
    [Fact]
    public async Task Completing_AnUnknownCode_IsNotFound()
    {
        var result = await Complete("123456", "whatever");

        Assert.Equal("PriceScreen.Pair.CodeNotFound", result.Error.Code);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public void ACodeThatIsNotSixDigits_IsRefusedBeforeItIsLookedUp(string code) =>
        new CompletePriceScreenPairingCommandValidator(new FakeLocalizer())
            .TestValidate(new CompletePriceScreenPairingCommand(code, "secret"))
            .ShouldHaveValidationErrorFor(x => x.Code);

    private Task<Domain.Common.Result<PriceScreenPairingOutcome>> Complete(string code, string secret) =>
        new CompletePriceScreenPairingCommandHandler(_pairings).Handle(new CompletePriceScreenPairingCommand(code, secret), default);
}
