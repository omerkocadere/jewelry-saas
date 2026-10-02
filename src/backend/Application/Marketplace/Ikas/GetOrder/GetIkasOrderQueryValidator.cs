using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrder;

public sealed class GetIkasOrderQueryValidator : AbstractValidator<GetIkasOrderQuery>
{
    public GetIkasOrderQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
