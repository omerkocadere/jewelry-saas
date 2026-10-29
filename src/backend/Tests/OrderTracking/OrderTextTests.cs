using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>A chosen value has one spelling, however the web shop or the form spaced it.</summary>
public class OrderTextTests
{
    [Theory]
    [InlineData("BÜYÜK  KALP", "BÜYÜK KALP")]
    [InlineData("  60\tcm \n", "60 cm")]
    [InlineData("   ", null)]
    public void AChoice_IsOneSpellingOfItsWords(string typed, string? stored) =>
        Assert.Equal(stored, OrderText.Choice(typed, 200));
}
