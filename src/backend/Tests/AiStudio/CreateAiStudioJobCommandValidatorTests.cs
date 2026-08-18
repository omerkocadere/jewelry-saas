using FluentValidation.TestHelper;
using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>What the validator still owns. The combination rules it used to carry — one source, one recipe —
/// are gone from here because they are gone from the type; <see cref="AiStudioJobRecipeTests"/> covers the
/// recipe's own well-formedness at the boundary where the flat wire fields become a choice.</summary>
public class CreateAiStudioJobCommandValidatorTests
{
    /// <param name="minVariations">The configured floor. Defaults to the production value so every test that
    /// does not care about the floor exercises the shipped rule.</param>
    private static CreateAiStudioJobCommandValidator Validator(int minVariations = 2) =>
        new(Options.Create(new AiStudioRenderOptions { MinVariationsPerJob = minVariations }));

    private static CreateAiStudioJobCommand UploadCommand(int variationCount = 4) =>
        new(
            Source: new AiStudioJobSource.Upload(new MemoryStream([1])),
            Recipe: new AiStudioJobRecipe.Scene("soft-studio"),
            VariationCount: variationCount,
            Channel: AiStudioChannel.Square
        );

    [Fact]
    public void Valid_UploadCommand_Passes()
    {
        var result = Validator().TestValidate(UploadCommand());
        result.ShouldNotHaveAnyValidationErrors();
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
