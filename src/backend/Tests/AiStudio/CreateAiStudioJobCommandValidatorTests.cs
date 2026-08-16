using FluentValidation.TestHelper;
using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

public class CreateAiStudioJobCommandValidatorTests
{
    private static CreateAiStudioJobCommand UploadCommand(
        int? sourceRecipeAssetId = null,
        int? sourceInspirationId = null
    ) =>
        new(
            Source: new MemoryStream([1]),
            VariationCount: 4,
            Channel: AiStudioChannel.Square,
            SourceRecipeAssetId: sourceRecipeAssetId,
            SourceInspirationId: sourceInspirationId
        );

    [Fact]
    public void Valid_UploadCommand_WithoutJewelryType_Passes()
    {
        var result = new CreateAiStudioJobCommandValidator().TestValidate(UploadCommand());
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ReproducingFromAnInspirationAlone_Passes()
    {
        var result = new CreateAiStudioJobCommandValidator().TestValidate(UploadCommand(sourceInspirationId: 7));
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
        var result = new CreateAiStudioJobCommandValidator().TestValidate(
            UploadCommand(sourceRecipeAssetId: 3, sourceInspirationId: 7)
        );
        result.ShouldHaveValidationErrorFor(x => x.SourceRecipeAssetId);
    }

    [Fact]
    public void NonPositiveInspirationId_Fails()
    {
        var result = new CreateAiStudioJobCommandValidator().TestValidate(UploadCommand(sourceInspirationId: 0));
        result.ShouldHaveValidationErrorFor(x => x.SourceInspirationId);
    }
}
