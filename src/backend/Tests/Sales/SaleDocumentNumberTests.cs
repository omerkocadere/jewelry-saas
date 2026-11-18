using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the fiş number the customer is handed.
/// </summary>
/// <remarks>
/// It is a receipt number: it goes on paper, gets read aloud on the phone, and is searched for a year
/// later. So it carries the year and resets with it — <c>2026-00001</c> is findable in a way a single
/// ever-growing counter is not.
/// </remarks>
public class SaleDocumentNumberTests
{
    [Fact]
    public void ANumber_CarriesTheYearAndAPaddedSequence()
    {
        Assert.Equal("2026-00001", SaleDocumentNumber.For(2026, 1));
        Assert.Equal("2026-00042", SaleDocumentNumber.For(2026, 42));
    }

    [Fact]
    public void TheSequenceResetsWithTheYear()
    {
        // Same sequence, different year, different number. This is why the counter is keyed by year:
        // a tenant's "fiş 1" is a thing they say every January.
        Assert.NotEqual(SaleDocumentNumber.For(2026, 1), SaleDocumentNumber.For(2027, 1));
    }

    [Fact]
    public void ASequencePastThePadding_StillProducesADistinctNumber()
    {
        // 100.000 documents in one year is a big tenant, not an impossible one. The padding widens
        // rather than wrapping — a truncated number would collide with one already handed out.
        Assert.Equal("2026-100000", SaleDocumentNumber.For(2026, 100_000));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ASequenceThatIsNotAPosition_IsRefused(int sequence)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SaleDocumentNumber.For(2026, sequence));
    }
}
