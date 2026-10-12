using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class FreezeListMatchTests
{
    private static readonly DateTimeOffset Seen = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private static FreezeListEntry Entry() =>
        new()
        {
            SourceNumber = 41,
            Section = FreezeListSection.Domestic,
            FullName = "AHMET ÖRNEK",
            IdentityText = "12345678901",
        };

    private static FreezeListMatch AnOpenMatch() =>
        FreezeListMatch.Open(7, 3, Entry(), FreezeListMatchKind.Number, "entry-fp", "card-fp", Seen);

    [Fact]
    public void AnOpenedMatch_IsPending_Holds_AndCopiesTheEntryAsItRead()
    {
        var match = AnOpenMatch();

        Assert.Equal(FreezeListMatchStatus.Pending, match.Status);
        Assert.True(match.Holds);
        Assert.Equal(7, match.TenantId);
        Assert.Equal(3, match.CounterpartyId);
        Assert.Equal(41, match.EntrySourceNumber);
        Assert.Equal("AHMET ÖRNEK", match.EntryFullName);
        Assert.Equal("12345678901", match.EntryIdentityText);
        Assert.Equal(Seen, match.FirstSeenAt);
    }

    [Fact]
    public void AFalseMatch_StopsHolding_AndKeepsWhoSaidSoAndWhy()
    {
        var match = AnOpenMatch();
        var at = Seen.AddMinutes(5);

        var decided = match.Decide(FreezeListMatchDecision.FalsePositive, "  Doğum yılı farklı ", 11, "Ayşe Sahip", at);

        Assert.True(decided.IsSuccess);
        Assert.Equal(FreezeListMatchStatus.FalsePositive, match.Status);
        Assert.False(match.Holds);
        Assert.Equal("Doğum yılı farklı", match.DecisionReason);
        Assert.Equal(11, match.DecidedByUserId);
        Assert.Equal("Ayşe Sahip", match.DecidedByFullName);
        Assert.Equal(at, match.DecidedAt);
    }

    [Fact]
    public void AConfirmedMatch_KeepsHolding()
    {
        var match = AnOpenMatch();

        match.Decide(FreezeListMatchDecision.Confirmed, null, 11, "Ayşe Sahip", Seen);

        Assert.Equal(FreezeListMatchStatus.Confirmed, match.Status);
        Assert.True(match.Holds);
    }

    [Fact]
    public void ADecidedMatch_CannotBeDecidedAgain()
    {
        var match = AnOpenMatch();
        match.Decide(FreezeListMatchDecision.Confirmed, null, 11, "Ayşe Sahip", Seen);

        var again = match.Decide(FreezeListMatchDecision.FalsePositive, "vazgeçtim", 11, "Ayşe Sahip", Seen);

        Assert.True(again.IsFailure);
        Assert.Equal(ComplianceErrors.MatchAlreadyDecided, again.Error);
        Assert.Equal(FreezeListMatchStatus.Confirmed, match.Status);
    }

    [Fact]
    public void APendingReview_CanBeSuperseded_AndStopsHolding()
    {
        var match = AnOpenMatch();

        match.Supersede();

        Assert.Equal(FreezeListMatchStatus.Superseded, match.Status);
        Assert.False(match.Holds);
    }

    [Fact]
    public void ADecidedReview_IsNeverSuperseded()
    {
        var match = AnOpenMatch();
        match.Decide(FreezeListMatchDecision.Confirmed, null, 11, "Ayşe Sahip", Seen);

        match.Supersede();

        Assert.Equal(FreezeListMatchStatus.Confirmed, match.Status);
        Assert.True(match.Holds);
    }

    [Fact]
    public void ASupersededReview_CannotBeDecided_ButCanComeBack()
    {
        var match = AnOpenMatch();
        match.Supersede();

        var decided = match.Decide(FreezeListMatchDecision.FalsePositive, "x", 11, "Ayşe Sahip", Seen);
        match.Reopen();

        Assert.Equal(ComplianceErrors.MatchSuperseded, decided.Error);
        Assert.Equal(FreezeListMatchStatus.Pending, match.Status);
        Assert.True(match.Holds);
    }

    [Fact]
    public void AnEntry_HasDistinguishingInfo_WhenItCarriesANumberOrABirthDate()
    {
        Assert.True(new FreezeListEntry { FullName = "X Y", IdentityText = "pasaport A1" }.HasDistinguishingInfo);
        Assert.True(new FreezeListEntry { FullName = "X Y", BirthDate = "1957" }.HasDistinguishingInfo);
        Assert.False(
            new FreezeListEntry
            {
                FullName = "X Y",
                IdentityText = "  ",
                BirthDate = null,
            }.HasDistinguishingInfo
        );
    }
}
