using FluentValidation.TestHelper;
using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

public class CreateAiStudioJobCommandValidatorTests
{
    [Fact]
    public void Valid_UploadCommand_WithoutJewelryType_Passes()
    {
        var cmd = new CreateAiStudioJobCommand(Source: new MemoryStream([1]), VariationCount: 4, Channel: AiStudioChannel.Square);
        var result = new CreateAiStudioJobCommandValidator().TestValidate(cmd);
        result.ShouldNotHaveAnyValidationErrors();
    }
}
