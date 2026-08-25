using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.CompleteSale;

public class CompleteSaleDocumentCommandValidator : AbstractValidator<CompleteSaleDocumentCommand>
{
    /// <summary>Longest run of instalments any Turkish bank offers on a jewellery POS.</summary>
    private const int MaxInstalments = 36;

    public CompleteSaleDocumentCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        RuleFor(x => x.Currency).IsInEnum().WithName(localizer["PropertyName.Currency"]);

        RuleFor(x => x.Notes).MaximumLength(1000).WithName(localizer["PropertyName.Notes"]);

        RuleForEach(x => x.Items).SetValidator(new SaleItemInputValidator(localizer));
        RuleForEach(x => x.Tenders).SetValidator(new SaleTenderInputValidator(localizer));
    }

    private sealed class SaleItemInputValidator : AbstractValidator<SaleItemInput>
    {
        public SaleItemInputValidator(ILocalizer localizer)
        {
            // Either a barcoded piece or a valuable — never both, never neither. A line that is both
            // would price the ring and take a coin out of the drawer for it.
            RuleFor(x => x)
                .Must(x => x.ProductId.HasValue ^ x.Kind.HasValue)
                .WithName(localizer["PropertyName.Product"])
                .WithMessage(localizer["Valuable.InvalidReference"]);

            // Skipped for a product: its quantity is fixed at one piece and the input's is ignored.
            RuleFor(x => x.Quantity)
                .GreaterThan(0)
                .When(x => x.ProductId is null)
                .WithName(localizer["PropertyName.Quantity"]);

            // Zero is allowed — a piece thrown in for free is a real thing at a counter. Negative is
            // not: it would be a refund smuggled into a sale line, where nothing reverses it.
            RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).WithName(localizer["PropertyName.Price"]);

            RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
        }
    }

    private sealed class SaleTenderInputValidator : AbstractValidator<SaleTenderInput>
    {
        public SaleTenderInputValidator(ILocalizer localizer)
        {
            RuleFor(x => x.TenderKind).IsInEnum().WithName(localizer["PropertyName.TenderKind"]);

            RuleFor(x => x.Quantity).GreaterThan(0).WithName(localizer["PropertyName.Quantity"]);

            RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).WithName(localizer["PropertyName.Price"]);

            // Exactly the discriminator this tender's substance needs. Without it a line can claim to
            // be 22-karat dollars, and nothing downstream has an answer for that.
            RuleFor(x => x)
                .Must(x => x.Asset.IsValid())
                .WithName(localizer["PropertyName.TenderKind"])
                .WithMessage(localizer["Valuable.InvalidReference"]);

            // A havale that does not say where it landed answers none of the questions it exists for.
            RuleFor(x => x.BankAccountId)
                .NotNull()
                .When(x => x.TenderKind.RequiresBankAccount())
                .WithName(localizer["PropertyName.BankAccount"]);

            RuleFor(x => x.Instalments)
                .InclusiveBetween(1, MaxInstalments)
                .When(x => x.Instalments is not null)
                .WithName(localizer["PropertyName.Instalments"]);

            // Only a card is split over months. On anything else it is a number nobody would read
            // again and that would quietly appear on the fiş.
            RuleFor(x => x.Instalments)
                .Null()
                .When(x => !x.TenderKind.AllowsInstalments())
                .WithName(localizer["PropertyName.Instalments"]);

            RuleFor(x => x.CommissionRate)
                .InclusiveBetween(0, 100)
                .When(x => x.CommissionRate is not null)
                .WithName(localizer["PropertyName.CommissionRate"]);

            // Only a card carries a bank's cut, and only a card has anywhere to record it —
            // SaleTenderCardTerms is the one place CommissionRate and CommissionBearer live. Sent on
            // a cash or havale line they used to be accepted and then dropped on the floor, so the
            // fiş reported a net the shop never received. Refused, so nothing goes missing quietly.
            RuleFor(x => x.CommissionRate)
                .Null()
                .When(x => !x.TenderKind.AllowsInstalments())
                .WithName(localizer["PropertyName.CommissionRate"]);

            // A rate with nobody bearing it cannot say what the shop received.
            RuleFor(x => x.CommissionBearer)
                .NotNull()
                .When(x => x.CommissionRate is not null)
                .WithName(localizer["PropertyName.CommissionBearer"]);

            RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
        }
    }
}
