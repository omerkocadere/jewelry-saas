using FluentValidation;

namespace KuyumSmart.Application.AiStudio.Studio.Link;

public sealed class LinkAiStudioAssetToProductCommandValidator : AbstractValidator<LinkAiStudioAssetToProductCommand>
{
    public LinkAiStudioAssetToProductCommandValidator()
    {
        RuleFor(x => x.AssetId).GreaterThan(0);
        RuleFor(x => x.ProductId).GreaterThan(0);
    }
}
