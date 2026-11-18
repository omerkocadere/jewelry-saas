using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.Sales.Export;

/// <summary>
/// The fiş list as a spreadsheet — the day's or the month's takings, in the form a mali müşavir
/// accepts.
/// </summary>
/// <remarks>
/// <para>One row per document, not per line. The sheet answers "what was sold and what came in", and
/// a row per line would repeat every total down the page and stop the columns from summing.</para>
///
/// <para><b>Card money gets two columns of its own.</b> <c>TendersTotal</c> is what settled the fiş,
/// which is not what the bank moved: a customer-borne commission means the terminal was charged more,
/// and a store-borne one means less arrived. Both were invisible here — the sheet showed gross
/// takings and the fee simply vanished between the fiş and the bank statement. The columns are
/// blank on a document with no card, rather than repeating the total.</para>
///
/// <para><b>A money sheet, with no has column.</b> The two it had were nominal fine gold labelled
/// "has", which is not the has a fiş's profit is worked out from — and this sheet is exported from the
/// counter, where the valued has is withheld. The has flows live on the day summary.</para>
/// </remarks>
public sealed record GetSalesExportQuery : IQuery<byte[]>, ITenantScoped, ISaleFilter
{
    public int? VaultId { get; init; }
    public int? CounterpartyId { get; init; }
    public SaleDocumentStatus? Status { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    /// <inheritdoc cref="ISaleFilter.SearchTerm" />
    /// <remarks>Declared here rather than inherited: an export is not paged, so it has no
    /// <c>QueryParamsBase</c> to carry it.</remarks>
    public string? SearchTerm { get; init; }

    public ExportFormat? Format { get; init; }
}

internal sealed class GetSalesExportQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    ILocalizer localizer,
    [FromKeyedServices(ExportFormat.Excel)] IExportBuilder excelBuilder,
    [FromKeyedServices(ExportFormat.Csv)] IExportBuilder csvBuilder
) : IQueryHandler<GetSalesExportQuery, byte[]>
{
    /// <summary>Matches the product export. A sheet past this is not read, it is re-filtered.</summary>
    private const int ExportLimit = 10_000;

    public async Task<Result<byte[]>> Handle(GetSalesExportQuery request, CancellationToken cancellationToken)
    {
        var reachable = context.Vaults.AsNoTracking().OfAnyKind().Accessible(currentUser).Select(v => v.Id);

        // The names the sheet may print and the search may match — the list's own rule, so a seller's
        // export carries exactly the names their screen does. See CounterpartyAccess.
        var cards = context.Counterparties.VisibleTo(currentUser);

        var rows = await context
            .SaleDocuments.AsNoTracking()
            .ApplySaleFilters(request, reachable, cards)
            .OrderByDescending(d => d.OccurredAt)
            .ThenByDescending(d => d.Id)
            .Take(ExportLimit)
            .Select(d => new SaleExportRow
            {
                DocumentNo = d.DocumentNo,
                OccurredAt = d.OccurredAt,
                Status = d.Status,
                // Subqueries rather than joins: SaleDocument carries no navigation to either (both
                // are HasOne<T>().WithMany()). Both are PK equality returning one row, which the
                // optimizer decorrelates into the same outer join a hand-written one would produce —
                // so writing the join out buys nothing and costs the reader ten lines.
                CounterpartyName = cards.Where(c => c.Id == d.CounterpartyId).Select(c => c.FullName).FirstOrDefault(),
                VaultName = context.Vaults.Where(v => v.Id == d.VaultId).Select(v => v.Name).FirstOrDefault(),
                Currency = d.Currency,
                ItemsTotal = d.ItemsTotal,
                TendersTotal = d.TendersTotal,
                CurrentAccountAmount = d.CurrentAccountAmount,
                CurrentAccountUnit = d.CurrentAccountUnit,
                CurrentAccountUnitAmount = d.CurrentAccountUnitAmount,
                SellerFullName = d.SellerFullName,
                // Cards only. Summing every tender would put the cash back in and make the two
                // columns another spelling of TendersTotal.
                CardCharged = d
                    .Tenders.Where(t => t.TenderKind == TenderKind.CreditCard)
                    .Sum(t => (decimal?)t.ChargedAmount),
                CardCommission = d
                    .Tenders.Where(t => t.TenderKind == TenderKind.CreditCard)
                    .Sum(t => (decimal?)(t.ChargedAmount - t.NetAmount)),
            })
            .ToListAsync(cancellationToken);

        IExportBuilder builder = request.Format == ExportFormat.Csv ? csvBuilder : excelBuilder;
        return builder.Build(rows, BuildColumns());
    }

    private (string, Func<SaleExportRow, object?>)[] BuildColumns() =>
        [
            (localizer["Export.DocumentNo"], r => r.DocumentNo),
            (localizer["Export.Date"], r => r.OccurredAt),
            (localizer["Export.State"], r => localizer[$"Export.SaleStatus.{r.Status}"]),
            (localizer["Export.Counterparty"], r => r.CounterpartyName),
            (localizer["Export.Vault"], r => r.VaultName),
            (localizer["Export.SoldCurrency"], r => r.Currency.ToString()),
            (localizer["Export.ItemsTotal"], r => r.ItemsTotal),
            (localizer["Export.TendersTotal"], r => r.TendersTotal),
            (localizer["Export.CurrentAccountAmount"], r => r.CurrentAccountAmount),
            // The register only earns a column when it is not the document's own money — otherwise it
            // repeats the currency column for every row, which is how a reader learns to ignore it.
            (
                localizer["Export.ResidualUnit"],
                r => r.CurrentAccountUnit.IsMetal() ? localizer[$"Export.Unit.{r.CurrentAccountUnit}"] : null
            ),
            (
                localizer["Export.ResidualUnitAmount"],
                r => r.CurrentAccountUnit.IsMetal() ? r.CurrentAccountUnitAmount : null
            ),
            (localizer["Export.CardCharged"], r => r.CardCharged),
            (localizer["Export.CardCommission"], r => r.CardCommission),
            (localizer["Export.SoldBy"], r => r.SellerFullName),
        ];
}

internal sealed class SaleExportRow
{
    public string DocumentNo { get; init; } = string.Empty;
    public DateTimeOffset OccurredAt { get; init; }
    public SaleDocumentStatus Status { get; init; }
    public string? CounterpartyName { get; init; }
    public string? VaultName { get; init; }
    public DisplayCurrency Currency { get; init; }
    public decimal ItemsTotal { get; init; }
    public decimal TendersTotal { get; init; }
    public decimal CurrentAccountAmount { get; init; }
    public SettlementUnit CurrentAccountUnit { get; init; }
    public decimal CurrentAccountUnitAmount { get; init; }

    /// <summary>What the terminals were charged on this fiş, or null when no card was used.</summary>
    public decimal? CardCharged { get; init; }

    /// <summary>The bank's cut on this fiş — charged less what reached the tenant.</summary>
    public decimal? CardCommission { get; init; }
    public string SellerFullName { get; init; } = string.Empty;
}
