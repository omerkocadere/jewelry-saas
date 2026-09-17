namespace KuyumSmart.Application.Vaults.GetVaultTransactions;

public sealed class GetVaultTransactionsQueryValidator : AbstractValidator<GetVaultTransactionsQuery>
{
    private const int MaxPageSize = 50;

    public GetVaultTransactionsQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        RuleFor(x => x.PageNumber)
            .GreaterThan(0)
            .When(x => x.PageNumber.HasValue)
            .WithMessage(localizer["Validation.PageNumber.Invalid"])
            .WithName(localizer["PropertyName.PageNumber"]);

        // The paging base caps a larger size silently; saying so here is kinder than a page that is
        // shorter than the one asked for.
        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MaxPageSize)
            .When(x => x.PageSize.HasValue)
            .WithMessage(localizer.Format("Validation.PageSize.Range", 1, MaxPageSize))
            .WithName(localizer["PropertyName.PageSize"]);

        // Transaction time is the only order a history of blocks has: a leg-level column would sort
        // the rows inside a block, and a profit is not a property every transaction has.
        RuleFor(x => x.OrderBy)
            .Must(BeATransactionOrder)
            .WithMessage(localizer["Validation.VaultTransactions.OrderBy"])
            .WithName(localizer["PropertyName.SortOrder"]);

        RuleFor(x => x.MovementType)
            .IsInEnum()
            .When(x => x.MovementType.HasValue)
            .WithName(localizer["PropertyName.MovementType"]);

        // A backwards range is not an empty history, it is a mistake.
        RuleFor(x => x.To)
            .GreaterThanOrEqualTo(x => x.From)
            .When(x => x.From.HasValue && x.To.HasValue)
            .WithName(localizer["PropertyName.Date"]);

        // A valuable the domain would refuse matches nothing, and an empty list would read as "never
        // held" rather than "asked wrongly".
        RuleFor(x => x)
            .Must(x => x.Asset()!.IsValid())
            .When(x => x.AssetKind.HasValue)
            .WithName(localizer["PropertyName.Kind"])
            .WithMessage(localizer["Valuable.InvalidReference"]);
    }

    private static bool BeATransactionOrder(string? orderBy) =>
        string.IsNullOrWhiteSpace(orderBy)
        || string.Equals(orderBy.Trim(), GetVaultTransactionsQuery.NewestFirst, StringComparison.OrdinalIgnoreCase)
        || string.Equals(orderBy.Trim(), GetVaultTransactionsQuery.OldestFirst, StringComparison.OrdinalIgnoreCase);
}
