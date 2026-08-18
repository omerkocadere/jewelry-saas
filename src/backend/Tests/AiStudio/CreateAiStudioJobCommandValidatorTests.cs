using FluentValidation.TestHelper;
using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.AiStudio;

public class CreateAiStudioJobCommandValidatorTests
{
    /// <param name="minVariations">The configured floor. Defaults to the production value so every test that
    /// does not care about the floor exercises the shipped rule.</param>
    private static CreateAiStudioJobCommandValidator Validator(int minVariations = 2) =>
        new(Options.Create(new AiStudioRenderOptions { MinVariationsPerJob = minVariations }));

    /// <param name="creativeDirectionKey">Defaults to a real scene key, so every test that is not about the
    /// scene rule exercises a command the flow would actually send. Pass null to drop the choice.</param>
    private static CreateAiStudioJobCommand UploadCommand(
        int? sourceRecipeAssetId = null,
        int? sourceInspirationId = null,
        int variationCount = 4,
        string? creativeDirectionKey = "soft-studio"
    ) =>
        new(
            Source: new MemoryStream([1]),
            VariationCount: variationCount,
            Channel: AiStudioChannel.Square,
            CreativeDirectionKey: creativeDirectionKey,
            SourceRecipeAssetId: sourceRecipeAssetId,
            SourceInspirationId: sourceInspirationId
        );

    [Fact]
    public void Valid_UploadCommand_WithoutJewelryType_Passes()
    {
        var result = Validator().TestValidate(UploadCommand());
        result.ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>The scene is a required choice on the plain path. An unpicked tile used to fall through to the
    /// hidden "auto" row — the weakest sentence in the catalog — so choosing nothing bought the dullest render
    /// the system makes, silently. This is the rule that closes that door.</summary>
    [Fact]
    public void NoScene_OnThePlainPath_Fails()
    {
        var result = Validator().TestValidate(UploadCommand(creativeDirectionKey: null));
        result.ShouldHaveValidationErrorFor(x => x.CreativeDirectionKey);
    }

    /// <summary>Blank is still blank: a whitespace key must not slip past NotEmpty and reach the handler's
    /// catalog lookup, where it would degrade to the same "auto" fallback the rule above exists to prevent.</summary>
    [Fact]
    public void WhitespaceScene_OnThePlainPath_Fails()
    {
        var result = Validator().TestValidate(UploadCommand(creativeDirectionKey: "   "));
        result.ShouldHaveValidationErrorFor(x => x.CreativeDirectionKey);
    }

    /// <summary>Reproducing a library asset's recipe derives the scene from that asset, so requiring a tile here
    /// would block a flow that never shows one. The exemption is the rule's other half, not an oversight.</summary>
    [Fact]
    public void NoScene_WhenReproducingARecipe_Passes()
    {
        var result = Validator().TestValidate(UploadCommand(sourceRecipeAssetId: 3, creativeDirectionKey: null));
        result.ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>Same exemption via the curated gallery — "alone" meaning no scene tile alongside it.</summary>
    [Fact]
    public void ReproducingFromAnInspirationAlone_Passes()
    {
        var result = Validator().TestValidate(UploadCommand(sourceInspirationId: 7, creativeDirectionKey: null));
        result.ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>
    /// Two recipe sources is a contradiction: the handler's direction resolution checks the inspiration first, so
    /// the asset recipe would be silently dropped. The frontend models these as a union and cannot send both —
    /// which is exactly why the wire needs its own guard.
    /// </summary>
    [Fact]
    public void BothRecipeSourcesTogether_Fails()
    {
        var result = Validator().TestValidate(UploadCommand(sourceRecipeAssetId: 3, sourceInspirationId: 7));
        result.ShouldHaveValidationErrorFor(x => x.SourceRecipeAssetId);
    }

    [Fact]
    public void NonPositiveInspirationId_Fails()
    {
        var result = Validator().TestValidate(UploadCommand(sourceInspirationId: 0));
        result.ShouldHaveValidationErrorFor(x => x.SourceInspirationId);
    }

    /// <summary>Production floor: one frame is a coin flip, so a new render must ask for at least two.</summary>
    [Fact]
    public void SingleVariation_UnderTheProductionFloor_Fails()
    {
        var result = Validator(minVariations: 2).TestValidate(UploadCommand(variationCount: 1));
        result.ShouldHaveValidationErrorFor(x => x.VariationCount);
    }

    /// <summary>The floor is configuration, not a constant — development lowers it to render one frame cheaply.
    /// This is the test that would fail if the knob were ever hardcoded back into the validator.</summary>
    [Fact]
    public void SingleVariation_WithTheFloorLoweredToOne_Passes()
    {
        var result = Validator(minVariations: 1).TestValidate(UploadCommand(variationCount: 1));
        result.ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>The ceiling is a technical limit (the planner composes at most this many distinct scenes), so
    /// lowering the floor must never relax it.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AboveTheCeiling_FailsAtEveryFloor(int minVariations)
    {
        var tooMany = AiStudioChannels.MaxVariationsPerJob + 1;

        var result = Validator(minVariations).TestValidate(UploadCommand(variationCount: tooMany));

        result.ShouldHaveValidationErrorFor(x => x.VariationCount);
    }

    /// <summary>A channel outside the enum must be rejected here, not by the runner: Definition throws on one,
    /// and the runner reaches it after credits are charged — so this is the difference between a 400 and a
    /// failed-and-refunded job.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(999)]
    public void ChannelOutsideTheEnum_Fails(int channel)
    {
        var command = UploadCommand() with { Channel = (AiStudioChannel)channel };

        var result = Validator().TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Channel);
    }
}
