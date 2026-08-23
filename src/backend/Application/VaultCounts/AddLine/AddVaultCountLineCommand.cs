using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.AddLine;

/// <summary>
/// Adds a line for something found in the drawer that the book has no row for.
/// </summary>
/// <remarks>
/// The surplus case, and the reason a count sheet is not simply the balance list. Two çeyrek somebody
/// put in the drawer and never booked are the whole point of counting; without this the only way to
/// record them is a manual deposit, which says the shop received them today rather than that a count
/// found them.
/// </remarks>
public sealed record AddVaultCountLineCommand(
    int CountId,
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId
) : ICommand<int>, ITenantScoped
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);
}

internal sealed class AddVaultCountLineCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<AddVaultCountLineCommand, int>
{
    public async Task<Result<int>> Handle(AddVaultCountLineCommand request, CancellationToken cancellationToken)
    {
        var countResult = await VaultCountAccess.FindOpenAsync(context, currentUser, request.CountId, cancellationToken);
        if (countResult.IsFailure)
            return Result.Failure<int>(countResult.Error);

        var count = countResult.Value;
        var asset = request.Asset;

        if (count.Lines.Any(l => l.Asset == asset))
            return Result.Failure<int>(VaultCountErrors.DuplicateAsset);

        // The one thing the validator cannot check: a coin id that is well-formed and names nothing.
        // Such a line would settle into a drawer row no count sheet and no valuation can ever resolve.
        if (asset.Kind == ValuableKind.GoldCoin)
        {
            var coinExists = await context.GoldCoins.AnyAsync(c => c.Id == asset.GoldCoinId, cancellationToken);
            if (!coinExists)
                return Result.Failure<int>(ValuableErrors.CoinNotFound(asset.GoldCoinId!.Value));
        }

        var line = count.AddSurplusLine(asset);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(line.Id);
    }
}
