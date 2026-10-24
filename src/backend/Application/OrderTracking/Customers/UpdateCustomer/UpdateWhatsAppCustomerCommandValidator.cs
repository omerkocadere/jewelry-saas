namespace KuyumSmart.Application.OrderTracking.Customers.UpdateCustomer;

public sealed class UpdateWhatsAppCustomerCommandValidator : AbstractValidator<UpdateWhatsAppCustomerCommand>
{
    public UpdateWhatsAppCustomerCommandValidator(ILocalizer localizer) =>
        WhatsAppCustomerFormRules.Apply(this, localizer);
}
