using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Common;

namespace KuyumSmart.Infrastructure.Services.Images;

/// <summary>A tenant's logo: checked like any upload, cut to header size, kept as WebP.</summary>
/// <remarks>
/// <para><b>512 px on the longest side.</b> A TV header draws the logo a few hundred pixels tall; a
/// phone photo of the tenant's sign does not need to reach the TV at full size, only crisply at that.</para>
///
/// <para><b>Transparency survives.</b> The decoder keeps the alpha channel and WebP carries it, so a
/// logo on a clear ground sits on the dark screen as a mark, not as a white box.</para>
///
/// <para><b>Under the product-image prefix.</b> <see cref="EnvironmentScopedObjectStorage"/> only lets an
/// environment write under its own prefixes, and a branding folder per tenant inside the image prefix is
/// the tenant's own corner of it: <c>{prefix}/{tenantId}/branding/</c>.</para>
/// </remarks>
internal sealed partial class TenantLogoStorage(
    IObjectStorage storage,
    IOptions<AwsOptions> awsOptions,
    IOptions<ImageOptions> imageOptions,
    ILogger<TenantLogoStorage> logger
) : ITenantLogoStorage
{
    internal const int MaxDimension = 512;

    /// <summary>
    /// No floor worth the name. A logo is a strip as often as a square, and the product-photo minimum of
    /// 200 px on both sides refused a 600 × 120 sign outright; the settings screen recommends a size
    /// instead. The ceiling, the file size and the formats are the product photo's, unchanged.
    /// </summary>
    internal const int MinDimension = 1;

    public async Task<Result<string>> SaveAsync(int tenantId, Stream content, CancellationToken cancellationToken)
    {
        var key = $"{awsOptions.Value.S3.ImageKeyPrefix}/{tenantId}/branding/logo-{Guid.CreateVersion7():N}.webp";

        try
        {
            var load = await ImageDecoder.LoadNormalizedAsync(
                content,
                imageOptions.Value,
                MinDimension,
                cancellationToken
            );
            if (load.IsFailure)
                return Result.Failure<string>(load.Error);

            using var image = load.Value;
            using var webp = await WebpEncoding.EncodeResizedAsync(
                image,
                MaxDimension,
                WebpEncoding.SourceQuality,
                cancellationToken
            );

            await storage.PutAsync(key, webp, WebpEncoding.ContentType, cancellationToken);
            return Result.Success(key);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogSaveFailed(logger, ex, tenantId);
            return Result.Failure<string>(ImageErrors.ProcessingFailed);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await storage.DeleteAsync(key, cancellationToken);
        }
        catch (Exception ex) when (ResultBoundary.IsFault(ex, cancellationToken))
        {
            LogDeleteFailed(logger, ex, key);
        }
    }

    [LoggerMessage(LogLevel.Error, "Storing the logo of tenant {TenantId} failed")]
    private static partial void LogSaveFailed(ILogger logger, Exception exception, int tenantId);

    [LoggerMessage(LogLevel.Warning, "Removing the replaced logo {Key} failed; it is left behind")]
    private static partial void LogDeleteFailed(ILogger logger, Exception exception, string key);
}
