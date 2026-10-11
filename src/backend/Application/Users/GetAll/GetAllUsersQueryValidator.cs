namespace KuyumSmart.Application.Users.GetAll;

public sealed class GetAllUsersQueryValidator : AbstractValidator<GetAllUsersQuery>
{
    public GetAllUsersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        RuleFor(x => x.Role)
            .Must(role => Roles.AllRoles.Contains(role))
            .WithMessage(localizer.Format("Validation.User.Role.Invalid", string.Join(", ", Roles.AllRoles)))
            .When(x => x.Role is not null);
    }
}
