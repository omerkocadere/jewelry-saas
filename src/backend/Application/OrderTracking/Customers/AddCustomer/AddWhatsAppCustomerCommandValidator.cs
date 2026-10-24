namespace KuyumSmart.Application.OrderTracking.Customers.AddCustomer;

public sealed class AddWhatsAppCustomerCommandValidator : AbstractValidator<AddWhatsAppCustomerCommand>
{
    public AddWhatsAppCustomerCommandValidator(ILocalizer localizer) =>
        WhatsAppCustomerFormRules.Apply(this, localizer);
}
