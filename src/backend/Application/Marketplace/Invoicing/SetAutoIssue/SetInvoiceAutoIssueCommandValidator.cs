namespace KuyumSmart.Application.Marketplace.Invoicing.SetAutoIssue;

public sealed class SetInvoiceAutoIssueCommandValidator : AbstractValidator<SetInvoiceAutoIssueCommand>
{
    /// <summary>
    /// How many days before today the run may start from: an owner who switched it off for a while picks up the orders
    /// paid meanwhile, and an e-Arşiv invoice is still due — within the seven days the law gives it.
    /// </summary>
    public const int MaxDaysBack = 5;

    public SetInvoiceAutoIssueCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        // Today read at each request, not when the validator was made.
        RuleFor(x => x.FromDay)
            .Must(day =>
            {
                var today = timeProvider.GetTenantToday();
                return day <= today && day >= today.AddDays(-MaxDaysBack);
            })
            .When(x => x.FromDay.HasValue)
            .WithMessage(localizer.Format("Validation.Invoicing.AutoIssueFrom.OutOfReach", MaxDaysBack))
            .WithName(localizer["PropertyName.From"]);
    }
}
