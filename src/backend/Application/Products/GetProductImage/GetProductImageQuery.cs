using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application.Products.GetProductImage;

/// <summary>
/// Resolves a product's primary image to a signed CDN URL, addressed by ShortCode.
/// Built for the RFID handheld terminal: it reads a tag, maps the EPC to a ShortCode using the
/// product list it already downloaded via <c>RFID_GetProductSnapshot</c>, and loads the photo.
/// </summary>
/// <remarks>
/// <para><b>Why ShortCode and not EPC.</b> The endpoint is anonymous — a single APK serves ~100
/// tenants and has no per-tenant credential to present. EPCs are deterministic and sequential
/// (<c>4B535{tenantId:D5}0000{productId:D10}</c>), so an EPC-addressed anonymous endpoint would let
/// anyone walk a counter and scrape every tenant's catalog imagery. ShortCodes are Sqids-encoded and
/// therefore unguessable, which is what makes anonymous access defensible here.</para>
/// <para><b>No public-visibility gate — deliberate.</b> Unlike <c>ScanProductQuery</c>, this does not
/// require <c>IsPublic</c> / <c>TenantAllowPublicProducts</c> / <c>Active|Sold</c>. Possession of the
/// ShortCode is the authorization ("secret link" semantics). Gating on public visibility would blank
/// the photo for Draft and non-public stock, which is precisely the inventory the operator is holding.
/// The response carries a single image URL — no pricing, cost, or any confidential field.</para>
/// <para><b>Read in the tenant the code names</b> (<see cref="IDataScopeRunner.InTenantAsync{T}"/>): the caller
/// is anonymous and has no scope of its own to read in.</para>
/// <para>Not cached: the lookup is one PK seek, and caching would serve a stale photo for the TTL
/// after a merchant replaces a product image.</para>
/// </remarks>
/// <param name="ShortCode">The product's Sqids short code.</param>
/// <param name="Size">
/// Requested variant name (<c>small</c> | <c>medium</c> | <c>large</c>), case-insensitive.
/// Null or blank means <see cref="ProductImageVariant.Medium"/>. Kept as the raw client string so
/// this layer — not the endpoint — owns what counts as a valid size.
/// </param>
public sealed record GetProductImageQuery(string ShortCode, string? Size) : IQuery<string>;

internal sealed class GetProductImageQueryHandler(
    IShortCodeService shortCodeService,
    ICloudFrontSigningService cfSigningService,
    IDataScopeRunner scopes
) : IQueryHandler<GetProductImageQuery, string>
{
    public async Task<Result<string>> Handle(GetProductImageQuery request, CancellationToken cancellationToken)
    {
        if (!ProductImageVariantExtensions.TryParseServable(request.Size, out var variant))
            return Result.Failure<string>(ProductErrors.ImageSizeInvalid(request.Size!));

        // Sqids round-trip: only a genuine ShortCode decodes, so a random string never reaches the DB.
        if (!shortCodeService.TryDecode(request.ShortCode.Trim(), out int tenantId, out int productId))
            return Result.Failure<string>(ProductErrors.ImageNotFound);

        // Point lookup on the decoded IDs, in the tenant the code names — same shape as ScanProductQuery's
        // ShortCode path.
        var imageKey = await scopes.InTenantAsync(
            tenantId,
            services =>
                services
                    .GetRequiredService<IApplicationDbContext>()
                    .Products.OnlyScannable()
                    .Where(p => p.Id == productId)
                    .SelectMany(p => p.Images)
                    .OrderBy(i => i.DisplayOrder) // lowest DisplayOrder is the primary image
                    .Select(i => i.ImageKey)
                    .FirstOrDefaultAsync(cancellationToken)
        );

        // Empty, not just null: ImageKey is a non-nullable column defaulting to "", so a placeholder row
        // left by an interrupted upload would otherwise sign the bare suffix and hand the device a
        // dead CDN URL instead of a clean 404.
        if (string.IsNullOrEmpty(imageKey))
            return Result.Failure<string>(ProductErrors.ImageNotFound);

        // Sign exactly the one variant that was asked for — GetSignedImageUrls would sign all four
        // and three would be thrown away.
        return cfSigningService.GetSignedUrl(imageKey + variant.Suffix());
    }
}
