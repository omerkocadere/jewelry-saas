using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.GetSaleById;

/// <summary>One fiş in full — every leg, and what it earned for a reader who may know.</summary>
public sealed record GetSaleByIdQuery(int Id) : IQuery<SaleDocumentDto>, ITenantScoped;

internal sealed class GetSaleByIdQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetSaleByIdQuery, SaleDocumentDto>
{
    public async Task<Result<SaleDocumentDto>> Handle(GetSaleByIdQuery request, CancellationToken cancellationToken)
    {
        var document = await context
            .SaleDocuments.AsNoTracking()
            .Include(d => d.Items)
            .Include(d => d.Tenders)
            .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);

        if (document is null)
            return Result.Failure<SaleDocumentDto>(SaleErrors.NotFound(request.Id));

        var reachable = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .AnyAsync(v => v.Id == document.VaultId, cancellationToken);

        if (!reachable)
            return Result.Failure<SaleDocumentDto>(VaultErrors.NotAssigned);

        var customer = document.CustomerId is { } customerId
            ? await context
                .Customers.AsNoTracking()
                .Where(c => c.Id == customerId)
                .Select(c => new { c.FullName, c.PhoneNumber })
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var vaultNames = await VaultNamesAsync(document, cancellationToken);

        // What the shop makes is the owner's business. StoreStaff ring the sale and never see the
        // margin behind it — the same rule that already nulls ProfitMargin and Workmanship on a
        // product. Enforced here rather than left to the screen: hiding a column in a template is an
        // honest UI, never a boundary, and this payload is one fetch away in any browser.
        //
        // Built in full and then gated, so the whole rule lives in SaleConfidentiality rather than in a
        // ternary per field.
        return Result.Success(
            SaleConfidentiality.Redact(
                new SaleDocumentDto(
                    document.Id,
                    document.DocumentNo,
                    document.Status,
                    document.OccurredAt,
                    document.StoreId,
                    document.VaultId,
                    vaultNames.GetValueOrDefault(document.VaultId, string.Empty),
                    document.CustomerId,
                    customer?.FullName,
                    customer?.PhoneNumber,
                    document.Currency,
                    document.Kind,
                    document.ItemsTotal,
                    document.TendersTotal,
                    document.CurrentAccountAmount,
                    document.CurrentAccountUnit,
                    document.CurrentAccountUnitAmount,
                    document.CurrentAccountRate,
                    document.PureGoldOut,
                    document.PureGoldIn,
                    document.PureGoldRate,
                    document.PureGoldRateSource,
                    document.PureSilverRate,
                    [.. document.Profits.OrderBy(p => p.Unit).Select(p => new ProfitAmountDto(p.Unit, p.Amount))],
                    document.IsProfitUncomputed,
                    document.SellerFullName,
                    document.Notes,
                    document.CancelledAt,
                    document.CancelledByFullName,
                    SaleLegProjection.Of(document, vaultNames)
                ),
                currentUser.CanSeeEarnings
            )
        );
    }

    /// <summary>The fiş's own drawer and every account a tender settled in, by id.</summary>
    /// <remarks>
    /// One read for all of them. <c>WithDeleted</c> and every kind: an account closed and removed since
    /// the fiş was written must still name itself on it, or a transfer line reads as landing nowhere.
    /// </remarks>
    private async Task<Dictionary<int, string>> VaultNamesAsync(SaleDocument document, CancellationToken ct)
    {
        var ids = document
            .Tenders.Select(t => t.SettlementVaultId)
            .OfType<int>()
            .Append(document.VaultId)
            .Distinct()
            .ToList();

        return await context
            .Vaults.AsNoTracking()
            .WithDeleted()
            .OfAnyKind()
            .Where(v => ids.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => v.Name, ct);
    }
}
