namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatches;

public sealed class GetFreezeListMatchesQueryValidator : AbstractValidator<GetFreezeListMatchesQuery>
{
    public GetFreezeListMatchesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        RuleFor(x => x.Status!.Value)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .When(x => x.Status.HasValue)
            .WithName(localizer["PropertyName.Status"]);
    }
}
