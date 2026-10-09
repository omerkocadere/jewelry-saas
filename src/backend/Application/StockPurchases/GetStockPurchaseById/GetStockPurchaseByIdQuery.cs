using KuyumSmart.Application.StockPurchases.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.StockPurchases;

namespace KuyumSmart.Application.StockPurchases.GetStockPurchaseById;

/// <summary>One stock purchase, whole: its lines, what it came to, and where the supplier stands now.</summary>
public sealed record GetStockPurchaseByIdQuery(int Id) : IQuery<StockPurchaseDto>, ITenantScoped;

internal sealed class GetStockPurchaseByIdQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetStockPurchaseByIdQuery, StockPurchaseDto>
{
    public async Task<Result<StockPurchaseDto>> Handle(
        GetStockPurchaseByIdQuery request,
        CancellationToken cancellationToken
    )
    {
        // Out of reach reads as not found: an officer of another branch learns nothing about a
        // purchase by guessing its id, not even that it exists.
        var purchase = await context
            .StockPurchases.AsNoTracking()
            .Accessible(currentUser)
            .Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (purchase is null)
            return Result.Failure<StockPurchaseDto>(StockPurchaseErrors.NotFound(request.Id));

        // Removed cards included — see GetStockPurchasesQuery.
        var counterpartyName =
            await context
                .Counterparties.AsNoTracking()
                .WithDeleted()
                .Where(c => c.Id == purchase.CounterpartyId)
                .Select(c => c.FullName)
                .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var vaultNames = await context.VaultNamesAsync([purchase.VaultId], cancellationToken);

        // Where the supplier stands today, beside the debt this purchase created — see SupplierStanding.
        var standings = await context.SupplierStandingsAsync(currentUser, [purchase.CounterpartyId], cancellationToken);

        return Result.Success(
            new StockPurchaseDto(
                purchase.Id,
                purchase.Number,
                purchase.Status,
                purchase.OccurredAt,
                purchase.CounterpartyId,
                counterpartyName,
                purchase.StoreId,
                purchase.VaultId,
                vaultNames.GetValueOrDefault(purchase.VaultId) ?? string.Empty,
                purchase.Notes,
                purchase.RecordedByFullName,
                purchase.CancelledAt,
                purchase.CancelledByFullName,
                purchase.Lines.Sum(line => line.Grams),
                purchase.Lines.Sum(line => line.FineGrams),
                [
                    .. purchase
                        .Lines.OrderBy(line => line.Id)
                        .Select(line => new StockPurchaseLineDto(
                            line.Id,
                            line.Purity,
                            line.Grams,
                            line.PieceCount,
                            line.LabourRate,
                            line.LabourUnit,
                            line.FineGrams,
                            line.LabourAmount,
                            line.Description
                        )),
                ],
                StockPurchaseDebtDto.ListOf(purchase.Lines),
                standings.GetValueOrDefault(purchase.CounterpartyId) ?? []
            )
        );
    }
}
