using System.Text.Json;
using FluentValidation.TestHelper;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.OrderTracking.Setup.GetOrderTrackingSetup;
using KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The tenant's ready-made choices are kept as the owner typed them — only the blanks and the repeats go. The cancel
/// reasons and the payment notes are no lists here: an order holds them by id, so they are rows of their own, saved one at
/// a time (<c>CancelReasonTests</c>, <c>OrderNotesTests</c>).
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderTrackingSettingsTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static readonly SetOrderChoicesCommandValidator Validator = new(new FakeLocalizer());

    [Fact]
    public void Choices_AreTrimmed_WithoutBlanksOrRepeats_InTheirOrder()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        settings.SetChoices(
            ["  14K altın 0,10 mikron ", "", "Rodyum beyaz rodaj", "14K altın 0,10 mikron", "   "],
            [" Kargo öncesi görsel atılacak", "Kargo öncesi görsel atılacak ", "", "Hediye paketi"],
            OrderTrackingSettings.DefaultDuplicateWindowDays
        );

        Assert.Equal(["14K altın 0,10 mikron", "Rodyum beyaz rodaj"], settings.PlatingChoices);
        Assert.Equal(["Kargo öncesi görsel atılacak", "Hediye paketi"], settings.OrderNoteChoices);
    }

    [Fact]
    public void AChoice_IsCutToItsColumn()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        settings.SetChoices(
            [new string('a', OrderTrackingSettings.ChoiceMaxLength + 50)],
            [new string('b', OrderTrackingSettings.ChoiceMaxLength + 50)],
            OrderTrackingSettings.DefaultDuplicateWindowDays
        );

        Assert.Equal(OrderTrackingSettings.ChoiceMaxLength, Assert.Single(settings.PlatingChoices).Length);
        Assert.Equal(OrderTrackingSettings.ChoiceMaxLength, Assert.Single(settings.OrderNoteChoices).Length);
    }

    /// <summary>Each list holds a handful of short lines — and may be empty: nothing is picked from the platings or the order notes.</summary>
    [Fact]
    public void ThePlatingAndOrderNoteLists_AreHeldToTheirLimits_AndMayBeEmpty()
    {
        string[] tooMany = [.. Enumerable.Repeat("x", OrderTrackingSettings.ChoicesMax + 1)];
        string[] tooLong = [new string('a', OrderTrackingSettings.ChoiceMaxLength + 1)];

        Validator
            .TestValidate(new SetOrderChoicesCommand { PlatingChoices = tooMany })
            .ShouldHaveValidationErrorFor(x => x.PlatingChoices);
        Validator
            .TestValidate(new SetOrderChoicesCommand { OrderNoteChoices = tooMany })
            .ShouldHaveValidationErrorFor(x => x.OrderNoteChoices);
        Validator
            .TestValidate(new SetOrderChoicesCommand { PlatingChoices = tooLong })
            .ShouldHaveValidationErrorFor("PlatingChoices[0]");
        Validator
            .TestValidate(new SetOrderChoicesCommand { OrderNoteChoices = tooLong })
            .ShouldHaveValidationErrorFor("OrderNoteChoices[0]");
        Validator
            .TestValidate(new SetOrderChoicesCommand { PlatingChoices = [], OrderNoteChoices = [] })
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ANewTenant_StartsWithTheDefaultDuplicateWindow()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        Assert.Equal(10, OrderTrackingSettings.DefaultDuplicateWindowDays);
        Assert.Equal(OrderTrackingSettings.DefaultDuplicateWindowDays, settings.DuplicateWindowDays);
    }

    [Fact]
    public void TheDuplicateWindow_IsKeptAsTheOwnerSetIt()
    {
        var settings = OrderTrackingSettings.Start(DateTimeOffset.UnixEpoch);

        settings.SetChoices([], [], 21);

        Assert.Equal(21, settings.DuplicateWindowDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(61)]
    public void TheDuplicateWindow_IsBetween1And60(int days) =>
        Validator
            .TestValidate(new SetOrderChoicesCommand { DuplicateWindowDays = days })
            .ShouldHaveValidationErrorFor(x => x.DuplicateWindowDays);

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(60)]
    public void TheDuplicateWindow_AcceptsItsWholeRange(int days) =>
        Validator
            .TestValidate(new SetOrderChoicesCommand { DuplicateWindowDays = days })
            .ShouldNotHaveValidationErrorFor(x => x.DuplicateWindowDays);

    /// <summary>
    /// A body that leaves the window out — a screen built before the box — keeps the default rather than a 0 the
    /// validator would refuse: the serializer the API reads bodies with leaves the initializer standing.
    /// </summary>
    [Fact]
    public void ABodyWithoutTheWindow_BindsToTheDefault()
    {
        var services = new ServiceCollection();
        services.AddJsonDefaults();
        var wire = services
            .BuildServiceProvider()
            .GetRequiredService<IOptions<HttpJsonOptions>>()
            .Value.SerializerOptions;

        var command = JsonSerializer.Deserialize<SetOrderChoicesCommand>("""{"platingChoices":["Rodyum"]}""", wire);

        Assert.NotNull(command);
        Assert.Equal(["Rodyum"], command.PlatingChoices);
        Assert.Equal(10, command.DuplicateWindowDays);
    }

    /// <summary>A tenant that never opened the settings has no row: the setup reads the default, as a row would.</summary>
    [RequiresDockerFact]
    public async Task TheSetup_ReadsTheDefaultWindow_ForATenantWithNoRow()
    {
        var tenant = FakeCurrentUser.ATenant();

        await using var read = fixture.CreateContext(tenant);
        var setup = (
            await new GetOrderTrackingSetupQueryHandler(
                read,
                new FixedTimeProvider(Now),
                Options.Create(new DhlExportOptions())
            ).Handle(
                new GetOrderTrackingSetupQuery(),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal(OrderTrackingSettings.DefaultDuplicateWindowDays, setup.Choices.DuplicateWindowDays);
    }

    /// <summary>The window the owner chose is saved with the choices and read back by the setup.</summary>
    [RequiresDockerFact]
    public async Task TheDuplicateWindow_IsSaved_AndReadBackBySetup()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var write = fixture.CreateContext(tenant))
        {
            var saved = await new SetOrderChoicesCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new SetOrderChoicesCommand { PlatingChoices = ["Rodyum"], DuplicateWindowDays = 21 },
                CancellationToken.None
            );
            Assert.True(saved.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var setup = (
            await new GetOrderTrackingSetupQueryHandler(
                read,
                new FixedTimeProvider(Now),
                Options.Create(new DhlExportOptions())
            ).Handle(
                new GetOrderTrackingSetupQuery(),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal(21, setup.Choices.DuplicateWindowDays);
        Assert.Equal(["Rodyum"], setup.Choices.PlatingChoices);
    }
}
