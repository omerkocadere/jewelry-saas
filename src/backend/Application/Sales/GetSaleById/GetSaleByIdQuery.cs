using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.GetSaleById;

/// <summary>One fiş in full — every line, both baskets.</summary>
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

        var vaultName =
            await context
                .Vaults.AsNoTracking()
                .Where(v => v.Id == document.VaultId)
                .Select(v => v.Name)
                .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var customer = document.CustomerId is { } customerId
            ? await context
                .Customers.AsNoTracking()
                .Where(c => c.Id == customerId)
                .Select(c => new { c.FullName, c.PhoneNumber })
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var bankAccountNames = await BankAccountNamesAsync(document, cancellationToken);

        // What the shop makes is the owner's business. StoreStaff ring the sale and never see the
        // margin behind it — the same rule that already nulls ProfitMargin and Workmanship on a
        // product. Enforced here rather than left to the screen: hiding a column in a template is an
        // honest UI, never a boundary, and this payload is one fetch away in any browser.
        var showsProfit = currentUser.CanSeeEarnings;

        return Result.Success(
            new SaleDocumentDto(
                document.Id,
                document.DocumentNo,
                document.Status,
                document.OccurredAt,
                document.StoreId,
                document.VaultId,
                vaultName,
                document.CustomerId,
                customer?.FullName,
                customer?.PhoneNumber,
                document.Currency,
                document.ItemsTotal,
                document.TendersTotal,
                document.CurrentAccountAmount,
                document.CurrentAccountUnit,
                document.CurrentAccountUnitAmount,
                document.CurrentAccountRate,
                document.PureGoldOut,
                document.PureGoldIn,
                showsProfit ? document.PureGoldRate : null,
                showsProfit ? document.CostPureGold : 0m,
                showsProfit ? document.TargetPureGold : 0m,
                showsProfit ? document.RealizedPureGold : 0m,
                showsProfit ? document.ItemProfitPureGold : 0m,
                showsProfit ? document.TenderProfitPureGold : 0m,
                showsProfit ? document.TotalProfitPureGold : 0m,
                showsProfit ? document.UncostedLineCount : (short)0,
                document.SellerFullName,
                document.Notes,
                document.CancelledAt,
                document.CancelledByFullName,
                [.. document.Items.Select(i => ToDto(i, showsProfit))],
                [.. document.Tenders.Select(t => ToDto(t, bankAccountNames, showsProfit))]
            )
        );
    }

    private async Task<Dictionary<int, string>> BankAccountNamesAsync(SaleDocument document, CancellationToken ct)
    {
        var ids = document.Tenders.Select(t => t.BankAccountId).OfType<int>().Distinct().ToList();

        if (ids.Count == 0)
            return [];

        // WithDeleted: an account closed and removed since the fiş was written must still name itself
        // on it, or a transfer line reads as landing nowhere.
        return await context
            .BankAccounts.AsNoTracking()
            .WithDeleted()
            .Where(a => ids.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Name, ct);
    }

    private static SaleItemDto ToDto(SaleDocumentItem item, bool showsProfit) =>
        new(
            item.Id,
            item.ProductId,
            item.ProductCode,
            item.ProductName,
            item.Asset is { } asset ? ValuableRefDto.From(asset) : null,
            item.Quantity,
            item.UnitPrice,
            item.LineTotal,
            item.PureGoldGrams,
            showsProfit ? item.CostPureGoldGrams : null,
            showsProfit ? item.TargetPureGoldGrams : null,
            showsProfit ? item.RealizedPureGoldGrams : null,
            showsProfit ? item.ProfitPureGoldGrams : null,
            item.Description
        );

    private static SaleTenderDto ToDto(
        SaleDocumentTender tender,
        Dictionary<int, string> bankAccountNames,
        bool showsProfit
    ) =>
        new(
            tender.Id,
            tender.TenderKind,
            ValuableRefDto.From(tender.Asset),
            tender.Quantity,
            tender.UnitPrice,
            tender.LineAmount,
            tender.ChargedAmount,
            tender.NetAmount,
            tender.PureGoldGrams,
            // The standard value survives the redaction: it is what the seller was shown at the
            // counter to negotiate against, not a margin. The gain it implies does not.
            tender.StandardAmount,
            showsProfit ? tender.PureGoldValue : null,
            showsProfit ? tender.ProfitPureGoldGrams : null,
            tender.RateUsed,
            tender.Instalments,
            tender.CommissionRate,
            tender.CommissionBearer,
            tender.BankAccountId,
            tender.BankAccountId is { } id ? bankAccountNames.GetValueOrDefault(id) : null,
            tender.Description
        );
}
