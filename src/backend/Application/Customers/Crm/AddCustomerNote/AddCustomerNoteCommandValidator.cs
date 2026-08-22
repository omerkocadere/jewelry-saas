namespace KuyumSmart.Application.Customers.Crm.AddCustomerNote;

public class AddCustomerNoteCommandValidator : AbstractValidator<AddCustomerNoteCommand>
{
    public AddCustomerNoteCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CustomerId).GreaterThan(0).WithName(localizer["PropertyName.CustomerId"]);
        RuleFor(x => x.Kind).IsInEnum().WithName(localizer["PropertyName.Type"]);
        RuleFor(x => x.Body).NotEmpty().MaximumLength(2000).WithName(localizer["PropertyName.Note"]);
    }
}
