namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Update;

public sealed class UpdateAiStudioInspirationCommandValidator : AbstractValidator<UpdateAiStudioInspirationCommand>
{
    public UpdateAiStudioInspirationCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Note).MaximumLength(512);
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
    }
}
