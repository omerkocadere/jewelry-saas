using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.CardCommissions.SaveCardCommissions;

/// <summary>
/// Guards a commission sheet against figures the counter could not act on.
/// </summary>
/// <remarks>
/// <para>The bounds mirror the sale line exactly, and they have to: this sheet's whole job is to
/// pre-fill <c>SaleDocumentTender.CommissionRate</c> and to say which instalment runs the tender
/// dialog offers. A sheet allowed to hold 48 taksit or a 120% rate would put a run on screen that
/// <c>CompleteSaleDocumentCommandValidator</c> then refuses — the seller finding out after the
/// customer has agreed.</para>
///
/// <para><b>Zero is allowed and 100 is not.</b> An interest-free single charge is a real product a
/// bank sells; a rate that takes the whole charge leaves the tenant nothing and is a typo every time.
/// Between them nothing is judged — a tenant on a bad rate is on a bad rate, and refusing to record it
/// would not make it better.</para>
/// </remarks>
public class SaveCardCommissionsCommandValidator : AbstractValidator<SaveCardCommissionsCommand>
{
    public SaveCardCommissionsCommandValidator(ILocalizer localizer)
    {
        RuleForEach(x => x.Sheets)
            .ChildRules(sheet =>
            {
                sheet.RuleFor(s => s.VaultId).GreaterThan(0).WithName(localizer["PropertyName.BankAccount"]);

                sheet
                    .RuleForEach(s => s.Rows)
                    .ChildRules(row =>
                    {
                        row.RuleFor(r => r.Instalments)
                            .InclusiveBetween(1, SaleTenderCardTerms.MaxInstalments)
                            .WithName(localizer["PropertyName.Instalments"]);

                        row.RuleFor(r => r.Rate)
                            .GreaterThanOrEqualTo(0m)
                            .LessThan(SaleTenderCardTerms.CommissionRateCeiling)
                            .WithMessage(localizer["Validation.CommissionRate.Range"])
                            .WithName(localizer["PropertyName.CommissionRate"]);
                    });

                // One row per run. Two rows for 6 taksit are two answers to one question, and the
                // counter would take whichever the query happened to order first.
                sheet
                    .RuleFor(s => s.Rows)
                    .Cascade(CascadeMode.Stop)
                    .NotNull()
                    .Must(rows => rows.Select(r => r.Instalments).Distinct().Count() == rows.Count)
                    .WithMessage(localizer["Validation.Instalments.Duplicate"])
                    .WithName(localizer["PropertyName.Instalments"]);
            });

        // The same terminal twice would make the last sheet silently win over the first.
        RuleFor(x => x.Sheets)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(sheets => sheets.Select(s => s.VaultId).Distinct().Count() == sheets.Count)
            .WithMessage(localizer["Validation.BankAccount.Duplicate"])
            .WithName(localizer["PropertyName.BankAccount"]);
    }
}
