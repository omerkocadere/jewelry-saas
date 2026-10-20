using KuyumSmart.Infrastructure.Services.Background;
using Microsoft.Extensions.Configuration;

namespace KuyumSmart.Tests.Infrastructure;

/// <summary>
/// A second process on the server's database turns background work off. A setting that exists but is empty — an empty
/// environment variable, an app setting left blank — once stopped the host at start with a FormatException.
/// </summary>
public class BackgroundWorkTests
{
    private static IConfiguration Config(string? value) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(
                value is null ? [] : new Dictionary<string, string?> { ["BackgroundWork:Enabled"] = value }
            )
            .Build();

    [Fact]
    public void NotSet_TakesBackgroundWork() => Assert.True(BackgroundWork.IsEnabled(Config(null)));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_IsNotSet_SoItTakesBackgroundWork(string blank) =>
        Assert.True(BackgroundWork.IsEnabled(Config(blank)));

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    [InlineData("False", false)]
    public void ASetBoolean_IsHonoured(string value, bool expected) =>
        Assert.Equal(expected, BackgroundWork.IsEnabled(Config(value)));

    [Fact]
    public void ASetValueThatIsNotABoolean_StillStopsTheStart() =>
        Assert.Throws<InvalidOperationException>(() => BackgroundWork.IsEnabled(Config("flase")));
}
