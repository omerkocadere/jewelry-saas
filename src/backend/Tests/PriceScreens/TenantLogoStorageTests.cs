using KuyumSmart.Application.Common.Interfaces.Storage;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Images;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>A tenant's logo, as it goes up to storage for its price screens.</summary>
public class TenantLogoStorageTests
{
    private const int Tenant = 7;
    private static readonly Rgba32 Gold = new(212, 175, 55, 255);
    private static readonly Rgba32 Clear = new(0, 0, 0, 0);

    private readonly CapturingObjectStorage _storage = new();

    [Fact]
    public async Task ALogo_IsStoredAsWebp_UnderTheTenantsOwnBrandingKey()
    {
        var key = (await Logos().SaveAsync(Tenant, Png(400, 200), CancellationToken.None)).Value;

        Assert.StartsWith("product-images-test/7/branding/logo-", key, StringComparison.Ordinal);
        Assert.EndsWith(".webp", key, StringComparison.Ordinal);
        Assert.Equal("image/webp", _storage.ContentType);
        Assert.IsType<WebpFormat>(Image.DetectFormat(_storage.Body));
    }

    /// <summary>
    /// A logo is drawn on a dark TV. One that came back with a white box behind it would look like a
    /// sticker slapped on the screen.
    /// </summary>
    [Fact]
    public async Task ATransparentLogo_StaysTransparent()
    {
        await Logos().SaveAsync(Tenant, Png(400, 200), CancellationToken.None);

        using var stored = Image.Load<Rgba32>(_storage.Body);
        Assert.Equal(0, stored[2, 2].A);
        Assert.Equal(255, stored[stored.Width / 2, stored.Height / 2].A);
    }

    /// <summary>A TV header is a band a few hundred pixels tall; a phone photo of a sign is not needed whole.</summary>
    [Fact]
    public async Task ALargeLogo_IsScaledDownToItsLongestSide()
    {
        await Logos().SaveAsync(Tenant, Png(1600, 400), CancellationToken.None);

        using var stored = Image.Load<Rgba32>(_storage.Body);
        Assert.Equal((512, 128), (stored.Width, stored.Height));
    }

    /// <summary>
    /// A tenant's logo is its sign, and a sign is a strip: 600 by 120 is an ordinary logo, not a bad photo.
    /// The product-photo minimum (200 px on both sides) would refuse it, so a logo has no minimum at all —
    /// the settings screen recommends a size instead of enforcing one.
    /// </summary>
    [Theory]
    [InlineData(600, 120)]
    [InlineData(64, 64)]
    public async Task ASmallOrStripShapedLogo_IsStored(int width, int height)
    {
        var result = await Logos().SaveAsync(Tenant, Png(width, height), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(_storage.Key);
    }

    /// <summary>The ceiling stays: past it a file is a camera original or a mistake, not a logo.</summary>
    [Fact]
    public async Task ALogoPastTheUpperLimit_IsRefused_AndNothingIsStored()
    {
        var result = await Logos()
            .SaveAsync(Tenant, Png(new ImageOptions().MaxResolution + 1, 40), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Null(_storage.Key);
    }

    [Fact]
    public async Task SomethingThatIsNotAnImage_IsRefused_AndNothingIsStored()
    {
        var result = await Logos()
            .SaveAsync(Tenant, new MemoryStream("not an image"u8.ToArray()), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Null(_storage.Key);
    }

    private TenantLogoStorage Logos() =>
        new(
            _storage,
            Options.Create(
                new AwsOptions
                {
                    Region = "eu-north-1",
                    S3 = new S3Options
                    {
                        BucketName = "kuyumsmart",
                        ImageKeyPrefix = "product-images-test",
                        AiStudioKeyPrefix = "ai-studio-test",
                    },
                }
            ),
            Options.Create(new ImageOptions()),
            NullLogger<TenantLogoStorage>.Instance
        );

    /// <summary>A gold mark on a transparent ground, with a clear margin all round.</summary>
    private static MemoryStream Png(int width, int height)
    {
        using var image = new Image<Rgba32>(width, height, Clear);
        for (var y = height / 4; y < height * 3 / 4; y++)
        {
            for (var x = width / 4; x < width * 3 / 4; x++)
            {
                image[x, y] = Gold;
            }
        }

        var stream = new MemoryStream();
        image.SaveAsPng(stream);
        stream.Position = 0;
        return stream;
    }

    private sealed class CapturingObjectStorage : IObjectStorage
    {
        public string? Key { get; private set; }
        public string? ContentType { get; private set; }
        public byte[] Body { get; private set; } = [];

        public async Task PutAsync(string key, Stream body, string contentType, CancellationToken cancellationToken)
        {
            using var copy = new MemoryStream();
            await body.CopyToAsync(copy, cancellationToken);
            (Key, ContentType, Body) = (key, contentType, copy.ToArray());
        }

        public Task<Stream> GetAsync(string key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ObjectBatchDeleteResult> DeleteManyAsync(
            IReadOnlyCollection<string> keys,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public string GetPresignedGetUrl(string key, TimeSpan ttl) => throw new NotSupportedException();
    }
}
