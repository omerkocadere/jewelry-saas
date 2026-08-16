namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Delete;

public sealed class DeleteAiStudioInspirationCommandValidator : AbstractValidator<DeleteAiStudioInspirationCommand>
{
    public DeleteAiStudioInspirationCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
