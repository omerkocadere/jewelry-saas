using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class IdentityVerificationTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(30);

    private static readonly byte[] Photo = [0xFF, 0xD8, 0xFF, 0xE0];

    private static IdentityVerification Verification() =>
        IdentityVerification.Record(
            1,
            7,
            "{\"fullName\":\"x\"}",
            IdentificationMethod.HandwrittenForm,
            Photo,
            "image/jpeg",
            "2026-10-12",
            11,
            "Ayşe Satıcı",
            At
        );

    private static bool Usable(IdentityVerification verification, int card, TimeSpan after) =>
        IdentityVerification.UsableFor(card, At + after, ValidFor).Compile()(verification);

    [Fact]
    public void AFreshVerification_IsUsable_ForItsOwnCardOnly()
    {
        var verification = Verification();

        Assert.True(Usable(verification, 7, TimeSpan.FromMinutes(29)));
        Assert.False(Usable(verification, 8, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void AnOldVerification_IsNotUsable() => Assert.False(Usable(Verification(), 7, TimeSpan.FromMinutes(31)));

    [Fact]
    public void ANewVerification_IsNotYetSpent()
    {
        // "Spent" is the database's to say — a conditional UPDATE (IdentificationGate.SpendAsync, tested against a real server).
        Assert.False(Verification().IsUsed);
    }

    [Fact]
    public void TheEvidence_IsKeptWithItsType()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47];

        var verification = IdentityVerification.Record(
            1,
            7,
            "{}",
            IdentificationMethod.SignedOnScreen,
            png,
            "image/png",
            "2026-10-12",
            11,
            "Ayşe",
            At
        );

        Assert.Equal(png, verification.Evidence);
        Assert.Equal("image/png", verification.EvidenceContentType);
        Assert.Equal(IdentificationMethod.SignedOnScreen, verification.Method);
    }
}
