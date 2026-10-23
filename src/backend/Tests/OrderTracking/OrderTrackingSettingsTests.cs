using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>The shop's ready-made choices are kept as the owner typed them — only the blanks and the repeats go.</summary>
public class OrderTrackingSettingsTests
{
    [Fact]
    public void Choices_AreTrimmed_WithoutBlanksOrRepeats_InTheirOrder()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        settings.SetChoices(
            ["  14K altın 0,10 mikron ", "", "Rodyum beyaz rodaj", "14K altın 0,10 mikron", "   "],
            ["Görselden sonra havale bekleniyor"],
            []
        );

        Assert.Equal(["14K altın 0,10 mikron", "Rodyum beyaz rodaj"], settings.PlatingChoices);
        Assert.Equal(["Görselden sonra havale bekleniyor"], settings.PaymentNoteChoices);
        Assert.Empty(settings.OrderNoteChoices);
    }

    [Fact]
    public void AChoice_IsCutToItsColumn()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        settings.SetChoices([new string('a', OrderTrackingSettings.ChoiceMaxLength + 50)], [], []);

        Assert.Equal(OrderTrackingSettings.ChoiceMaxLength, Assert.Single(settings.PlatingChoices).Length);
    }
}
