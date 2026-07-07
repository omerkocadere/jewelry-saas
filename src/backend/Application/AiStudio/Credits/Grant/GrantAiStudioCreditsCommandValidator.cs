namespace KuyumSmart.Application.AiStudio.Credits.Grant;

public sealed class GrantAiStudioCreditsCommandValidator : AbstractValidator<GrantAiStudioCreditsCommand>
{
    public GrantAiStudioCreditsCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        // Generous ceiling — a fat-fingered extra zero should bounce, a big campaign gift should not.
        RuleFor(x => x.Credits).InclusiveBetween(1, 10_000);
        RuleFor(x => x.ValidityDays).InclusiveBetween(1, 730);
        RuleFor(x => x.Note).MaximumLength(200);
    }
}
