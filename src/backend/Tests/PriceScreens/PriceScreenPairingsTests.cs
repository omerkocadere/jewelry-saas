using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Infrastructure.Services.PriceScreens;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>The six-digit codes a TV shows until a phone claims it.</summary>
public class PriceScreenPairingsTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly PairedScreen Screen = new(TenantId: 7, StoreId: 3, ScreenId: 11);

    private readonly ManualTimeProvider _clock = new(Start);
    private readonly PriceScreenPairings _pairings;

    public PriceScreenPairingsTests() => _pairings = new PriceScreenPairings(_clock);

    [Fact]
    public void Open_GivesASixDigitCode_ASecret_AndTenMinutes()
    {
        var ticket = _pairings.Open()!;

        Assert.Matches(@"^\d{6}$", ticket.Code);
        Assert.True(ticket.Secret.Length >= 43, "32 random bytes, base64url");
        Assert.Equal(Start.AddMinutes(10), ticket.ExpiresAt);
    }

    [Fact]
    public void TwoTvs_NeverShowTheSameCode()
    {
        var codes = Enumerable.Range(0, 500).Select(_ => _pairings.Open()!.Code).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void Poll_BeforeAPhoneClaimsIt_IsPending()
    {
        var ticket = _pairings.Open()!;

        Assert.Equal(new PairingPoll(Screen: null), _pairings.Poll(ticket.Code, ticket.Secret));
    }

    /// <summary>Reading the digits off the TV is not enough to walk away with its cookie.</summary>
    [Fact]
    public void Poll_WithTheWrongSecret_IsUnknown_EvenOnceClaimed()
    {
        var ticket = _pairings.Open()!;
        _pairings.Claim(ticket.Code, Screen);

        Assert.Null(_pairings.Poll(ticket.Code, "not-the-secret"));
        Assert.True(_pairings.Poll(ticket.Code, ticket.Secret)?.Paired);
    }

    /// <summary>
    /// The TV's "paired" answer can be lost on the way. Asked again with its secret within a minute, the
    /// code answers again — then it is gone.
    /// </summary>
    [Fact]
    public void Poll_AfterAClaim_TellsTheTvAgainForAMinute_ThenForgetsTheCode()
    {
        var ticket = _pairings.Open()!;
        Assert.True(_pairings.Claim(ticket.Code, Screen));

        Assert.True(_pairings.Poll(ticket.Code, ticket.Secret)?.Paired);
        _clock.Advance(TimeSpan.FromSeconds(50));
        Assert.True(_pairings.Poll(ticket.Code, ticket.Secret)?.Paired);

        _clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Null(_pairings.Poll(ticket.Code, ticket.Secret));
    }

    /// <summary>A collected code lingers for a minute; it stays unclaimable even 30 seconds after collection.</summary>
    [Fact]
    public void ACollectedCode_StaysUnclaimable_WhileItLingers()
    {
        var ticket = _pairings.Open()!;
        Assert.True(_pairings.Claim(ticket.Code, Screen));
        _pairings.Poll(ticket.Code, ticket.Secret);

        _clock.Advance(TimeSpan.FromSeconds(30));
        Assert.False(_pairings.Claim(ticket.Code, Screen));
        Assert.False(_pairings.IsPending(ticket.Code));
    }

    [Fact]
    public void ACode_ExpiresAfterTenMinutes()
    {
        var ticket = _pairings.Open()!;

        _clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));

        Assert.False(_pairings.IsPending(ticket.Code));
        Assert.False(_pairings.Claim(ticket.Code, Screen));
        Assert.Null(_pairings.Poll(ticket.Code, ticket.Secret));
    }

    [Fact]
    public void AClaimedCode_CannotBeClaimedAgain()
    {
        var ticket = _pairings.Open()!;

        Assert.True(_pairings.Claim(ticket.Code, Screen));
        Assert.False(_pairings.IsPending(ticket.Code));
        Assert.False(_pairings.Claim(ticket.Code, Screen with { ScreenId = 12 }));
        Assert.Equal(Screen, _pairings.Poll(ticket.Code, ticket.Secret)?.Screen);
    }

    [Fact]
    public void AnUnknownCode_IsNeitherPendingNorClaimable()
    {
        Assert.False(_pairings.IsPending("123456"));
        Assert.False(_pairings.Claim("123456", Screen));
    }

    /// <summary>
    /// A code only a phone still remembers — the TV switched off, reloaded, or moved on to a new one —
    /// would create a screen no TV ever collects. The TV asks every four seconds; ten seconds of
    /// silence means nobody is showing the code any more.
    /// </summary>
    [Fact]
    public void ACodeNoTvIsAskingAbout_CannotBeClaimed()
    {
        var ticket = _pairings.Open()!;

        _clock.Advance(TimeSpan.FromSeconds(11));

        Assert.False(_pairings.IsPending(ticket.Code));
        Assert.False(_pairings.Claim(ticket.Code, Screen));
    }

    [Fact]
    public void ACodeTheTvKeepsAskingAbout_StaysClaimable()
    {
        var ticket = AskedUntil(TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(58));

        Assert.True(_pairings.IsPending(ticket.Code));
        Assert.True(_pairings.Claim(ticket.Code, Screen));
    }

    /// <summary>Claimed a second before it expired, the code still reaches the TV's next question.</summary>
    [Fact]
    public void ACodeClaimedAtTheLastMoment_IsStillCollected()
    {
        var ticket = AskedUntil(TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(59));
        Assert.True(_pairings.Claim(ticket.Code, Screen));

        _clock.Advance(TimeSpan.FromSeconds(4));

        Assert.Equal(new PairingPoll(Screen), _pairings.Poll(ticket.Code, ticket.Secret));
    }

    /// <summary>
    /// Opening a code is anonymous and budgeted per /64, so a flood from a /56 can fill any cap. A full
    /// table must not lock every real TV out: the code nobody has asked about for longest makes way, and a
    /// TV that keeps asking keeps its code.
    /// </summary>
    [Fact]
    public void AFullTable_MakesWayForANewCode_WithTheOneAskedAboutLeastRecently()
    {
        var watched = _pairings.Open()!;
        var flood = Enumerable.Range(1, PriceScreenPairings.MaxWaiting - 1).Select(_ => _pairings.Open()!.Code).ToList();

        _clock.Advance(TimeSpan.FromSeconds(1));
        _pairings.Poll(watched.Code, watched.Secret);

        var fresh = _pairings.Open();

        Assert.NotNull(fresh);
        Assert.True(_pairings.IsPending(fresh.Code));
        Assert.True(_pairings.IsPending(watched.Code));
        Assert.Single(flood, code => !_pairings.IsPending(code));
    }

    /// <summary>A claimed code is a screen waiting for its TV: never the one that makes way.</summary>
    [Fact]
    public void AFullTableOfClaimedCodes_RefusesANewOne()
    {
        for (var i = 0; i < PriceScreenPairings.MaxWaiting; i++)
            Assert.True(_pairings.Claim(_pairings.Open()!.Code, Screen));

        Assert.Null(_pairings.Open());
    }

    /// <summary>
    /// A code no TV asks about can never be claimed again, so a minute of silence frees it — while a TV whose
    /// network drops for half a minute still comes back to the code it shows.
    /// </summary>
    [Fact]
    public void ACodeNoTvAsksAboutForAMinute_IsForgotten()
    {
        var abandoned = _pairings.Open()!;
        var dropped = _pairings.Open()!;

        _clock.Advance(TimeSpan.FromSeconds(30));
        _pairings.Poll(dropped.Code, dropped.Secret);

        _clock.Advance(TimeSpan.FromSeconds(31));
        _pairings.Open();

        Assert.Null(_pairings.Poll(abandoned.Code, abandoned.Secret));
        Assert.Equal(new PairingPoll(Screen: null), _pairings.Poll(dropped.Code, dropped.Secret));
    }

    /// <summary>Opens a code and has the TV ask about it every four seconds until <paramref name="elapsed"/>.</summary>
    private PairingTicket AskedUntil(TimeSpan elapsed)
    {
        var ticket = _pairings.Open()!;
        var end = Start + elapsed;

        while (_clock.GetUtcNow() + TimeSpan.FromSeconds(4) <= end)
        {
            _clock.Advance(TimeSpan.FromSeconds(4));
            _pairings.Poll(ticket.Code, ticket.Secret);
        }

        _clock.Advance(end - _clock.GetUtcNow());
        return ticket;
    }
}
