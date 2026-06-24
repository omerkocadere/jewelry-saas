using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.GetDetail;

public sealed record GetTransferRequestDetailQuery(int TransferRequestId)
    : IQuery<TransferRequestDetailDto>,
        ITenantScoped;

internal sealed class GetTransferRequestDetailQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    ICloudFrontSigningService cfSigningService
) : IQueryHandler<GetTransferRequestDetailQuery, TransferRequestDetailDto>
{
    public async Task<Result<TransferRequestDetailDto>> Handle(
        GetTransferRequestDetailQuery request,
        CancellationToken cancellationToken
    )
    {
        // Single projection query — one SQL JOIN covering stores, users, items, and product images.
        // cfSigningService cannot run inside EF LINQ expressions, so URL signing happens below.
        var raw = await dbContext
            .TransferRequests.AsNoTracking()
            .Where(t => t.Id == request.TransferRequestId)
            .Select(t => new
            {
                t.Id,
                t.Status,
                t.SourceStoreId,
                SourceStoreName = t.SourceStore!.Name,
                t.TargetStoreId,
                TargetStoreName = t.TargetStore!.Name,
                t.Description,
                // CreatedBy is set by the audit interceptor and is always the requester's ID.
                RequestedByUserId = t.CreatedBy!.Value,
                RequesterFirstName = t.CreatedByUser!.FirstName,
                RequesterLastName = t.CreatedByUser!.LastName,
                t.Created,
                t.ReviewedAt,
                ReviewerFirstName = t.ReviewedByUser != null ? t.ReviewedByUser.FirstName : null,
                ReviewerLastName = t.ReviewedByUser != null ? t.ReviewedByUser.LastName : null,
                t.ReviewNote,
                Items = t
                    .Items.Select(i => new
                    {
                        i.ProductId,
                        i.ProductCode,
                        i.Product!.ProductName,
                        // Snapshotted weight on the item itself — survives product edit/deletion.
                        i.GrossWeight,
                        MainImageKey = i
                            .Product.Images.OrderBy(img => img.DisplayOrder)
                            .Select(img => img.ImageKey)
                            .FirstOrDefault(),
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (raw is null)
            return Result.Failure<TransferRequestDetailDto>(TransferRequestErrors.NotFound(request.TransferRequestId));

        // StockOfficer can only access transfers involving their own store
        if (
            currentUser.IsStockOfficer
            && currentUser.StoreId != raw.SourceStoreId
            && currentUser.StoreId != raw.TargetStoreId
        )
            return Result.Failure<TransferRequestDetailDto>(TransferRequestErrors.Forbidden);

        static string? FormatName(string? first, string? last) =>
            string.IsNullOrWhiteSpace(first) && string.IsNullOrWhiteSpace(last) ? null : $"{first} {last}".Trim();

        var items = raw
            .Items.Select(i =>
            {
                var urls = !string.IsNullOrEmpty(i.MainImageKey)
                    ? cfSigningService.GetSignedImageUrls(i.MainImageKey)
                    : null;

                // ThumbnailUrl = Small (160px) for the row icon; PreviewUrl = Large (1280px) so the
                // p-image overlay opens the high-res variant on click.
                return new TransferRequestItemDto(
                    i.ProductId,
                    i.ProductCode,
                    i.ProductName,
                    i.GrossWeight,
                    urls?.Small,
                    urls?.Large
                );
            })
            .ToList();

        var dto = new TransferRequestDetailDto(
            raw.Id,
            raw.Status,
            raw.SourceStoreId,
            raw.SourceStoreName,
            raw.TargetStoreId,
            raw.TargetStoreName,
            raw.Items.Count,
            raw.Description,
            FormatName(raw.RequesterFirstName, raw.RequesterLastName) ?? string.Empty,
            raw.RequestedByUserId,
            raw.Created,
            raw.ReviewedAt,
            FormatName(raw.ReviewerFirstName, raw.ReviewerLastName),
            raw.ReviewNote,
            items
        );

        return Result.Success(dto);
    }
}
