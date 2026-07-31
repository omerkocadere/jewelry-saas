using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Tests.AiStudio;

public class CreativeDirectionTests
{
    [Fact]
    public void Create_LowercasesKey_AndTrimsContent()
    {
        var d = CreativeDirection.Create(" Dark-Luxury ", " Koyu Lüks ", " desc ", 20,
            " a dark, luxurious jewelry world ", " cheap plastic look ");

        Assert.Equal("dark-luxury", d.Key);
        Assert.Equal("Koyu Lüks", d.DisplayName);
        Assert.Equal("a dark, luxurious jewelry world", d.DirectionSentence);
        Assert.True(d.IsActive);
    }

    [Fact]
    public void Create_BlankDirectionSentence_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            CreativeDirection.Create("k", "n", "d", 10, "  ", "avoid"));
    }

    [Fact]
    public void SetThumbnail_BlankClearsToNull()
    {
        var d = CreativeDirection.Create("k", "n", "d", 10, "sentence", "avoid");
        d.SetThumbnail("scenes/k/x.webp");
        d.SetThumbnail("  ");
        Assert.Null(d.ThumbnailKey);
    }
}
