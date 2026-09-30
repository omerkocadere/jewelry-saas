using KuyumSmart.Application.Common.DTOs;
using KuyumSmart.Application.Common.Interfaces.Services;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>"Signs" a key by prefixing it — enough to see which key a URL was made from.</summary>
internal sealed class PrefixUrlSigner : ICloudFrontSigningService
{
    public ProductImageUrls GetSignedImageUrls(string imageKey) => throw new NotSupportedException();

    public string GetSignedUrl(string key) => $"signed:{key}";
}
