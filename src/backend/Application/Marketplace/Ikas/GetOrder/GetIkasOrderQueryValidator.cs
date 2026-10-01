namespace KuyumSmart.Application.Marketplace.Ikas.GetOrder;

public sealed class GetIkasOrderQueryValidator : AbstractValidator<GetIkasOrderQuery>
{
    public GetIkasOrderQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.OrderId"]);
    }
}
