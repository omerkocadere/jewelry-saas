using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.GetInvoices;

public sealed class GetInvoicesQueryValidator : AbstractValidator<GetInvoicesQuery>
{
    public GetInvoicesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);

        // A status, a source or a kind the enum does not hold matches nothing, and an empty list would read as "none"
        // rather than "asked wrongly".
        RuleFor(x => x.Status)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            // Issued already reads the sent ones: one way to ask, not two that mean almost the same.
            .Must(status => status != InvoiceStatus.Sent)
            .WithMessage(localizer["Validation.Invoicing.Status.UseIssued"])
            .WithName(localizer["PropertyName.Status"]);

        RuleFor(x => x.Source)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.Source"]);

        RuleFor(x => x.Kind)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.InvoiceKind"]);

        // A term longer than the number it is matched against matches nothing.
        RuleFor(x => x.SearchTerm)
            .MaximumLength(Invoice.InvoiceNumberMaxLength)
            .WithMessage(localizer.Format("Validation.SearchTerm.MaxLength", Invoice.InvoiceNumberMaxLength))
            .WithName(localizer["PropertyName.SearchTerm"]);
    }
}
