using KuyumSmart.Application.Common.Interfaces.Storage;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The guard that keeps a non-production environment from mutating production's objects. Test and production
/// share one bucket and the test database is restored from production, so after a restore the test environment
/// legitimately holds production's keys — these tests pin the rule that it may read them and may not destroy
/// them.
/// </summary>
public class EnvironmentScopedObjectStorageTests
{
    private const string OwnImage = "product-images-test/1/2/abc_small.webp";
    private const string OwnAiStudio = "ai-studio-test/1/5/0.webp";
    private const string ForeignImage = "product-images/1/2/abc_small.webp";
    private const string ForeignAiStudio = "ai-studio/1/5/0.webp";

    /// <summary>A test environment: it owns the "-test" prefixes and nothing else.</summary>
    private static EnvironmentScopedObjectStorage Build(out RecordingObjectStorage inner)
    {
        inner = new RecordingObjectStorage();
        var options = Options.Create(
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
        );
        return new EnvironmentScopedObjectStorage(inner, options, NullLogger<EnvironmentScopedObjectStorage>.Instance);
    }

    // ── Own namespace: everything passes through ──

    [Theory]
    [InlineData(OwnImage)]
    [InlineData(OwnAiStudio)]
    public async Task Put_WithinOwnPrefixes_ReachesStorage(string key)
    {
        var storage = Build(out var inner);

        await storage.PutAsync(key, new MemoryStream(), "image/webp", CancellationToken.None);

        Assert.Equal([key], inner.Put);
    }

    [Theory]
    [InlineData(OwnImage)]
    [InlineData(OwnAiStudio)]
    public async Task Delete_WithinOwnPrefixes_ReachesStorage(string key)
    {
        var storage = Build(out var inner);

        await storage.DeleteAsync(key, CancellationToken.None);

        Assert.Equal([key], inner.Deleted);
    }

    // ── Another environment's namespace: mutations are refused ──

    [Theory]
    [InlineData(ForeignImage)]
    [InlineData(ForeignAiStudio)]
    public async Task Put_OutsideOwnPrefixes_Throws_AndNeverReachesStorage(string key)
    {
        var storage = Build(out var inner);

        await Assert.ThrowsAsync<ObjectStorageScopeViolationException>(
            () => storage.PutAsync(key, new MemoryStream(), "image/webp", CancellationToken.None)
        );
        Assert.Empty(inner.Put);
    }

    [Theory]
    [InlineData(ForeignImage)]
    [InlineData(ForeignAiStudio)]
    public async Task Delete_OutsideOwnPrefixes_Throws_AndNeverReachesStorage(string key)
    {
        var storage = Build(out var inner);

        await Assert.ThrowsAsync<ObjectStorageScopeViolationException>(
            () => storage.DeleteAsync(key, CancellationToken.None)
        );
        Assert.Empty(inner.Deleted);
    }

    /// <summary>Copying onto another environment's key is a write, so the destination is what gets checked.</summary>
    [Fact]
    public async Task Copy_ToForeignDestination_Throws_AndNeverReachesStorage()
    {
        var storage = Build(out var inner);

        await Assert.ThrowsAsync<ObjectStorageScopeViolationException>(
            () => storage.CopyAsync(OwnImage, ForeignImage, CancellationToken.None)
        );
        Assert.Empty(inner.Copied);
    }

    /// <summary>Copying *from* another environment's object is a read — a restored row promoting an inherited
    /// asset must still work.</summary>
    [Fact]
    public async Task Copy_FromForeignSource_ToOwnDestination_IsAllowed()
    {
        var storage = Build(out var inner);

        await storage.CopyAsync(ForeignImage, OwnAiStudio, CancellationToken.None);

        Assert.Equal([(ForeignImage, OwnAiStudio)], inner.Copied);
    }

    // ── Reads are never guarded: restored data still displays ──

    [Fact]
    public async Task Get_ForeignKey_IsAllowed()
    {
        var storage = Build(out var inner);

        await storage.GetAsync(ForeignImage, CancellationToken.None);

        Assert.Equal([ForeignImage], inner.Got);
    }

    [Fact]
    public void PresignedUrl_ForeignKey_IsAllowed()
    {
        var storage = Build(out _);

        var url = storage.GetPresignedGetUrl(ForeignAiStudio, TimeSpan.FromMinutes(15));

        Assert.Contains(ForeignAiStudio, url, StringComparison.Ordinal);
    }

    // ── Batch delete: partial, reported as data rather than thrown ──

    [Fact]
    public async Task DeleteMany_DeletesOwnKeys_AndReportsForeignOnesAsFailed()
    {
        var storage = Build(out var inner);

        var result = await storage.DeleteManyAsync(
            [OwnImage, ForeignImage, OwnAiStudio, ForeignAiStudio],
            CancellationToken.None
        );

        Assert.Equal([OwnImage, OwnAiStudio], inner.Deleted);
        Assert.Equal([OwnImage, OwnAiStudio], result.Deleted);
        Assert.Equal(
            [ForeignImage, ForeignAiStudio],
            result.Failed.Select(f => f.Key)
        );
        Assert.All(result.Failed, f => Assert.Equal("EnvironmentScopeViolation", f.Code));
    }

    [Fact]
    public async Task DeleteMany_AllKeysForeign_TouchesStorageNotAtAll()
    {
        var storage = Build(out var inner);

        var result = await storage.DeleteManyAsync([ForeignImage, ForeignAiStudio], CancellationToken.None);

        Assert.False(inner.DeleteManyCalled);
        Assert.Empty(result.Deleted);
        Assert.Equal(2, result.Failed.Count);
    }

    // ── The prefix boundary is a path boundary, not a string boundary ──

    /// <summary>
    /// The decisive case for the trailing slash: production's prefix is a strict string prefix of the test
    /// one, so a naive StartsWith would let a production environment ("product-images") write into
    /// "product-images-test/…". Asserted from production's side, where the mistake actually bites.
    /// </summary>
    [Fact]
    public async Task ProductionPrefix_DoesNotClaimTheTestPrefixThatExtendsIt()
    {
        var production = new EnvironmentScopedObjectStorage(
            new RecordingObjectStorage(),
            Options.Create(
                new AwsOptions
                {
                    Region = "eu-north-1",
                    S3 = new S3Options
                    {
                        BucketName = "kuyumsmart",
                        ImageKeyPrefix = "product-images",
                        AiStudioKeyPrefix = "ai-studio",
                    },
                }
            ),
            NullLogger<EnvironmentScopedObjectStorage>.Instance
        );

        await Assert.ThrowsAsync<ObjectStorageScopeViolationException>(
            () => production.DeleteAsync("product-images-test/1/2/abc_small.webp", CancellationToken.None)
        );
    }

    /// <summary>A bare prefix with no key under it is not a path within the namespace.</summary>
    [Fact]
    public async Task PrefixWithoutTrailingPath_IsRefused()
    {
        var storage = Build(out _);

        await Assert.ThrowsAsync<ObjectStorageScopeViolationException>(
            () => storage.DeleteAsync("product-images-test", CancellationToken.None)
        );
    }

    /// <summary>Records what actually reached storage, so each test can assert the call was stopped rather than
    /// merely that it reported failure.</summary>
    private sealed class RecordingObjectStorage : IObjectStorage
    {
        public List<string> Put { get; } = [];
        public List<string> Deleted { get; } = [];
        public List<string> Got { get; } = [];
        public List<(string Source, string Destination)> Copied { get; } = [];
        public bool DeleteManyCalled { get; private set; }

        public Task PutAsync(string key, Stream body, string contentType, CancellationToken cancellationToken)
        {
            Put.Add(key);
            return Task.CompletedTask;
        }

        public Task<Stream> GetAsync(string key, CancellationToken cancellationToken)
        {
            Got.Add(key);
            return Task.FromResult<Stream>(new MemoryStream());
        }

        public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken cancellationToken)
        {
            Copied.Add((sourceKey, destinationKey));
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            Deleted.Add(key);
            return Task.CompletedTask;
        }

        public Task<ObjectBatchDeleteResult> DeleteManyAsync(
            IReadOnlyCollection<string> keys,
            CancellationToken cancellationToken
        )
        {
            DeleteManyCalled = true;
            Deleted.AddRange(keys);
            return Task.FromResult(new ObjectBatchDeleteResult { Deleted = [.. keys], Failed = [] });
        }

        public string GetPresignedGetUrl(string key, TimeSpan ttl) => $"https://example.invalid/{key}";
    }
}
