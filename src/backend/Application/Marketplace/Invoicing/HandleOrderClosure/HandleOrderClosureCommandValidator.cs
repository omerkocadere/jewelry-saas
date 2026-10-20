using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.HandleOrderClosure;

public sealed class HandleOrderClosureCommandValidator : AbstractValidator<HandleOrderClosureCommand>
{
    public HandleOrderClosureCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.OrderId).IkasOrderId(localizer);
    }
}
