using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdatePayment;

public sealed class UpdateTrackedOrderPaymentCommandValidator : AbstractValidator<UpdateTrackedOrderPaymentCommand>
{
    public UpdateTrackedOrderPaymentCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.PaymentMethod).IsInEnum().WithName(localizer["PropertyName.PaymentMethod"]);
        RuleFor(x => x.PaymentStatus).IsInEnum().WithName(localizer["PropertyName.PaymentStatus"]);
        TrackedOrderFormRules.ApplyRemainingCollection(this, localizer, x => x.RemainingCollection, x => x.PaymentMethod);
    }
}
