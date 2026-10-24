namespace KuyumSmart.Application.OrderTracking.Orders.UpdatePayment;

public sealed class UpdateTrackedOrderPaymentCommandValidator : AbstractValidator<UpdateTrackedOrderPaymentCommand>
{
    public UpdateTrackedOrderPaymentCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.PaymentMethod).IsInEnum().WithName(localizer["PropertyName.PaymentMethod"]);
        RuleFor(x => x.PaymentStatus).IsInEnum().WithName(localizer["PropertyName.PaymentStatus"]);
    }
}
