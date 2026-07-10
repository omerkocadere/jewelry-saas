using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Minimal in-memory <see cref="IFormFile"/> for validator tests. Only Length / FileName / ContentType
/// are read by the product-image rules; the stream members are never exercised during validation.
/// Defaults describe a valid image so the per-file validator adds no noise to unrelated assertions.
/// </summary>
internal sealed class FakeFormFile(string fileName = "photo.jpg", string contentType = "image/jpeg", long length = 1024)
    : IFormFile
{
    public string ContentType => contentType;
    public string ContentDisposition => string.Empty;
    public IHeaderDictionary Headers => throw new NotSupportedException("Headers are not read during validation.");
    public long Length => length;
    public string Name => "images";
    public string FileName => fileName;

    public void CopyTo(Stream target) { }

    public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Stream OpenReadStream() => new MemoryStream();
}
