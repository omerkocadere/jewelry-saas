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
        //
        // The two names ride along as subqueries of the one read, as the list's do. Removed cards and
        // closed or removed drawers included: a purchase from last year still has to say whom it was
        // bought from and where it was put — see GetStockPurchasesQuery and VaultNames.
        var found = await context
            .StockPurchases.AsNoTracking()
            .Accessible(context, currentUser)
            .Where(p => p.Id == request.Id)
            .Select(p => new
            {
                Purchase = p,
                Lines = p.Lines.ToList(),
                CounterpartyName = context
                    .Counterparties.WithDeleted()
                    .Where(c => c.Id == p.CounterpartyId)
                    .Select(c => c.FullName)
                    .FirstOrDefault(),
                VaultName = context
                    .Vaults.WithDeleted()
                    .OfAnyKind()
                    .Where(v => v.Id == p.VaultId)
                    .Select(v => v.Name)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (found is null)
            return Result.Failure<StockPurchaseDto>(StockPurchaseErrors.NotFound(request.Id));

        var purchase = found.Purchase;

        // Where the supplier stands today, beside the debt this purchase created — see SupplierStanding.
        var standings = await context.SupplierStandingsAsync(currentUser, [purchase.CounterpartyId], cancellationToken);

        return Result.Success(
            new StockPurchaseDto(
                purchase.Id,
                purchase.Number,
                purchase.Status,
                purchase.OccurredAt,
                purchase.CounterpartyId,
                found.CounterpartyName ?? string.Empty,
                purchase.StoreId,
                purchase.VaultId,
                found.VaultName ?? string.Empty,
                purchase.Notes,
                purchase.RecordedByFullName,
                purchase.CancelledAt,
                purchase.CancelledByFullName,
                found.Lines.Sum(line => line.Grams),
                found.Lines.Sum(line => line.FineGrams),
                [
                    .. found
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
                StockPurchaseDebtDto.ListOf(found.Lines),
                standings.GetValueOrDefault(purchase.CounterpartyId) ?? []
            )
        );
    }
}
