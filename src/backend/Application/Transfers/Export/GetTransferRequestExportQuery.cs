using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Products.Export;
using KuyumSmart.Domain.Transfers;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.Transfers.Export;

/// <summary>
/// Exports the products of a single transfer request as an Excel workbook.
/// ITenantScoped applies the tenant filter; StockOfficers are further restricted to transfers
/// involving their assigned store (same rule as the detail query).
/// </summary>
public sealed record GetTransferRequestExportQuery(int Id) : IQuery<byte[]>, ITenantScoped;

internal sealed class GetTransferRequestExportQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    ILocalizer localizer,
    [FromKeyedServices(ExportFormat.Excel)] IExportBuilder excelBuilder
) : IQueryHandler<GetTransferRequestExportQuery, byte[]>
{
    public async Task<Result<byte[]>> Handle(GetTransferRequestExportQuery request, CancellationToken cancellationToken)
    {
        // Single projection: pull the source/target store ids (for authorization) and the item rows.
        var transfer = await dbContext
            .TransferRequests.AsNoTracking()
            .Where(t => t.Id == request.Id)
            .Select(t => new
            {
                t.SourceStoreId,
                t.TargetStoreId,
                Items = t
                    .Items.Select(i => new TransferExportRow
                    {
                        ProductCode = i.ProductCode,
                        ProductName = i.Product!.ProductName,
                        // Snapshotted weights — survive product edit/deletion.
                        GrossWeight = i.GrossWeight,
                        NetWeight = i.NetWeight,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (transfer is null)
            return Result.Failure<byte[]>(TransferRequestErrors.NotFound(request.Id));

        // StockOfficer can only export transfers involving their own store.
        if (
            currentUser.IsStockOfficer
            && currentUser.StoreId != transfer.SourceStoreId
            && currentUser.StoreId != transfer.TargetStoreId
        )
            return Result.Failure<byte[]>(TransferRequestErrors.Forbidden);

        return excelBuilder.Build(transfer.Items, BuildColumns());
    }

    private (string, Func<TransferExportRow, object?>)[] BuildColumns() =>
        [
            (localizer["Export.ProductCode"], r => r.ProductCode),
            (localizer["Export.ProductName"], r => r.ProductName),
            (localizer["Export.GrossWeight"], r => r.GrossWeight),
            (localizer["Export.NetWeight"], r => r.NetWeight),
        ];
}

internal sealed class TransferExportRow
{
    public string ProductCode { get; init; } = string.Empty;
    public string? ProductName { get; init; }
    public decimal? GrossWeight { get; init; }
    public decimal? NetWeight { get; init; }
}
