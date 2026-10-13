using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.GetSaleById;

/// <summary>One fiş in full — every leg, and what it earned for a reader who may know.</summary>
public sealed record GetSaleByIdQuery(int Id) : IQuery<SaleDocumentDto>, ITenantScoped;

internal sealed class GetSaleByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    SaleInvoiceBadges invoiceBadges
) : IQueryHandler<GetSaleByIdQuery, SaleDocumentDto>
{
    public async Task<Result<SaleDocumentDto>> Handle(GetSaleByIdQuery request, CancellationToken cancellationToken)
    {
        var document = await context
            .SaleDocuments.AsNoTracking()
            .Include(d => d.Items)
            .Include(d => d.Tenders)
            // Items, tenders and the owned profit rows are three independent collections: joined, a
            // ten-line fiş with four tenders and two profit rows comes back as eighty wide rows.
            .AsSplitQuery()
            .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);

        if (document is null)
            return Result.Failure<SaleDocumentDto>(SaleErrors.NotFound(request.Id));

        var reachable = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .AnyAsync(v => v.Id == document.VaultId, cancellationToken);

        if (!reachable)
            return Result.Failure<SaleDocumentDto>(VaultErrors.NotAssigned);

        // Through the card rule: a seller who reaches the drawer reads the fiş, and not the name of
        // a supplier it was rung to — see CounterpartyAccess.
        var counterparty = document.CounterpartyId is { } counterpartyId
            ? await context
                .Counterparties.AsNoTracking()
                .VisibleTo(currentUser)
                .Where(c => c.Id == counterpartyId)
                .Select(c => new { c.FullName, c.PhoneNumber })
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var vaultNames = await context.VaultNamesAsync(SaleLegProjection.PlacesOf(document), cancellationToken);
        var invoice = await invoiceBadges.ForSaleAsync(document, cancellationToken);

        // What the shop makes is the owner's business. StoreStaff ring the sale and never see the
        // margin behind it — the same rule that already nulls ProfitMargin and Workmanship on a
        // product. Enforced here rather than left to the screen: hiding a column in a template is an
        // honest UI, never a boundary, and this payload is one fetch away in any browser.
        //
        // Built in full and then gated, so the whole rule lives in EarningsConfidentiality rather than in a
        // ternary per field.
        return Result.Success(
            EarningsConfidentiality.Redact(
                new SaleDocumentDto(
                    document.Id,
                    document.DocumentNo,
                    document.Status,
                    document.OccurredAt,
                    document.StoreId,
                    document.VaultId,
                    vaultNames.GetValueOrDefault(document.VaultId, string.Empty),
                    document.CounterpartyId,
                    counterparty?.FullName,
                    counterparty?.PhoneNumber,
                    document.Currency,
                    document.Kind,
                    document.ItemsTotal,
                    document.TendersTotal,
                    document.CurrentAccountAmount,
                    document.CurrentAccountUnit,
                    document.CurrentAccountUnitAmount,
                    document.CurrentAccountRate,
                    document.PureGoldRate,
                    document.PureGoldRateSource,
                    document.PureSilverRate,
                    ProfitAmountDto.ListOf(document.Profits),
                    document.IsProfitUncomputed,
                    document.SellerFullName,
                    document.Notes,
                    document.CancelledAt,
                    document.CancelledByFullName,
                    SaleLegProjection.Of(document, vaultNames),
                    invoice,
                    document.IdentificationAmountTry,
                    document.IdentityVerificationId is not null,
                    document.LinkedAnswer
                ),
                currentUser.CanSeeEarnings
            )
        );
    }
}
