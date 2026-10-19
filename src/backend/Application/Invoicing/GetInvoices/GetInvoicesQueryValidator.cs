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
            .WithName(localizer["PropertyName.Status"]);

        RuleFor(x => x.Source)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.Source"]);

        RuleFor(x => x.Kind)
            .IsInEnum()
            .WithMessage(localizer["Validation.Enum.Invalid"])
            .WithName(localizer["PropertyName.InvoiceKind"]);
    }
}
