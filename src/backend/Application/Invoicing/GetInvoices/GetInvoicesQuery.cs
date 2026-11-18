using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.GetInvoices;

/// <summary>
/// The invoices KuyumSmart drew for the tenant — a fiş's and an online order's alike — newest attempt first, one row
/// for each sale: the invoice the tenant's own screens show for it (<see cref="InvoiceQueries"/>), in the tenant's
/// current mode.
/// </summary>
/// <remarks>
/// Not cacheable: an invoice that was just issued, or that PayFlex just refused, is what the owner opens this list to
/// see. <see cref="QueryParamsBase.SearchTerm"/> is the end of the invoice's own number (<see cref="InvoiceNumberSearch"/>);
/// a sale's number is searched on the sale's own screen.
/// </remarks>
public sealed record GetInvoicesQuery : QueryParamsBase, IQuery<PaginatedList<InvoiceListItemDto>>, ITenantScoped
{
    /// <summary>
    /// Issued reads both: PayFlex numbered it, whether or not GİB has it yet. <see cref="InvoiceStatus.Sent"/> is not a
    /// value to ask for (the validator refuses it), so the contract has one way to ask.
    /// </summary>
    public InvoiceStatus? Status { get; init; }

    /// <summary>A fiş, or an online order; left null both are read.</summary>
    public InvoiceSourceKind? Source { get; init; }

    /// <summary>
    /// e-Arşiv or e-Fatura, as the invoice was drawn; left null both are read. A sale never sent from here — unissuable,
    /// or invoiced elsewhere — has no kind, so it is in neither.
    /// </summary>
    public InvoiceKind? Kind { get; init; }

    /// <summary>First day, by when the attempt was made — the tenant's day, in Istanbul. Nullable because minimal-API binding makes a non-nullable value type on an <c>[AsParameters]</c> record required.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day, inclusive — the tenant's day, in Istanbul.</summary>
    public DateOnly? To { get; init; }
}

internal sealed class GetInvoicesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetInvoicesQuery, PaginatedList<InvoiceListItemDto>>
{
    public async Task<Result<PaginatedList<InvoiceListItemDto>>> Handle(
        GetInvoicesQuery request,
        CancellationToken cancellationToken
    )
    {
        var mode = await context.GetInvoicingModeAsync(currentUser.TenantId!.Value, cancellationToken);

        // Days in, instants out, cut at the tenant's midnight rather than UTC's: the automatic run claims an online
        // order's invoice at any hour, and one claimed at 01:30 in Istanbul belongs to that day, as the list prints it —
        // not to the UTC day before. The validator keeps both ends inside the calendar, so the day after never overflows.
        var fromUtc = request.From?.AtTenantMidnight();
        var toExclusiveUtc = request.To?.AddDays(1).AtTenantMidnight();

        // The tenant filter narrows to the tenant: the query is ITenantScoped, so a request without a tenant never gets
        // here. A sale may bring two rows — its demo one and a real one — and the row that stands for it is the real
        // one alone.
        return await context
            .Invoices.AsNoTracking()
            .OnePerSaleIn(mode)
            .WhereIf(
                request.Status,
                i =>
                    request.Status == InvoiceStatus.Issued
                        ? i.Status == InvoiceStatus.Sent || i.Status == InvoiceStatus.Issued
                        : i.Status == request.Status!.Value
            )
            .WhereIf(request.Source == InvoiceSourceKind.SaleDocument, i => i.SaleDocumentId != null)
            .WhereIf(request.Source == InvoiceSourceKind.ChannelOrder, i => i.SaleDocumentId == null)
            // A kind only on a row figured and sent from here (Invoice.Kind): not an unissuable one, which stores e-Arşiv
            // because the column takes a value, nor one invoiced elsewhere — nor one held after being unissuable, which
            // carries no figures, where one held after a refusal keeps what was figured, its total among it.
            .WhereIf(
                request.Kind,
                i =>
                    i.Kind == request.Kind!.Value
                    && i.Status != InvoiceStatus.Unissuable
                    && i.Status != InvoiceStatus.InvoicedElsewhere
                    && (i.Status != InvoiceStatus.Deferred || i.Total > 0)
            )
            .WhereIf(fromUtc, i => i.AttemptedAt >= fromUtc!.Value)
            .WhereIf(toExclusiveUtc, i => i.AttemptedAt < toExclusiveUtc!.Value)
            .WithNumberEndingWith(request.SearchTerm)
            .OrderByDescending(i => i.AttemptedAt)
            .ThenByDescending(i => i.Id)
            .Select(i => new InvoiceListItemDto(
                i.Id,
                i.SaleDocumentId == null ? InvoiceSourceKind.ChannelOrder : InvoiceSourceKind.SaleDocument,
                i.SourceNumber,
                i.SaleDocumentId,
                i.ExternalOrderId,
                i.Mode,
                i.Status,
                i.Kind,
                i.Origin,
                i.InvoiceNumber,
                i.BuyerIsCompany,
                i.Total,
                i.IssuedAt ?? i.AttemptedAt,
                i.ErrorCode,
                i.ChannelClosure
            ))
            .PageByAsync(request, cancellationToken);
    }
}
