using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using KuyumSmart.Application.Common.Interfaces.Storage;
using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Infrastructure.Configuration;
using KuyumSmart.Infrastructure.Services.Storage;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The S3 adapter against a stubbed store: the real SDK parses the store's answer, so these tests also pin how the
/// SDK reports a batch delete. A refused key reaches the adapter as a <see cref="DeleteObjectsException"/> rather than
/// in a returned response, and the adapter must turn it back into data (<see cref="IObjectStorage"/>'s contract).
/// </summary>
public class S3ObjectStorageTests
{
    private const string Bucket = "kuyumsmart";

    [Fact]
    public async Task DeleteMany_reports_a_refused_key_as_data_and_counts_it()
    {
        // The store answers 200 and names one key it deleted and one it refused.
        var storage = Storage(
            HttpStatusCode.OK,
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><DeleteResult xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\">"
                + "<Deleted><Key>a</Key></Deleted>"
                + "<Error><Key>b</Key><Code>AccessDenied</Code><Message>Access Denied</Message></Error></DeleteResult>"
        );
        using var failedCount = new CounterSum(KuyumSmartTelemetry.Metrics.StorageDeletionsFailed);

        var result = await storage.DeleteManyAsync(["a", "b"], CancellationToken.None);

        Assert.Equal(["a"], result.Deleted);
        Assert.Equal(
            new ObjectDeleteError { Key = "b", Code = "AccessDenied", Message = "Access Denied" },
            Assert.Single(result.Failed)
        );
        Assert.Equal(1, failedCount.Total);
    }

    [Fact]
    public async Task DeleteMany_reports_a_batch_whose_every_key_was_refused()
    {
        // No <Deleted> element at all: SDK 4 leaves the list null rather than empty.
        var storage = Storage(
            HttpStatusCode.OK,
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><DeleteResult xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\">"
                + "<Error><Key>b</Key><Code>AccessDenied</Code><Message>Access Denied</Message></Error></DeleteResult>"
        );

        var result = await storage.DeleteManyAsync(["b"], CancellationToken.None);

        Assert.Empty(result.Deleted);
        Assert.Equal("b", Assert.Single(result.Failed).Key);
    }

    [Fact]
    public async Task DeleteMany_throws_when_the_whole_request_fails()
    {
        // No per-key outcome: the store refused the request itself, which stays an exception.
        var storage = Storage(
            HttpStatusCode.Forbidden,
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>AccessDenied</Code><Message>Access Denied</Message></Error>"
        );

        var exception = await Assert.ThrowsAsync<AmazonS3Exception>(() =>
            storage.DeleteManyAsync(["a"], CancellationToken.None)
        );

        Assert.Equal("AccessDenied", exception.ErrorCode);
    }

    private static S3ObjectStorage Storage(HttpStatusCode status, string xml)
    {
        var client = new AmazonS3Client(
            new BasicAWSCredentials("test", "test"),
            new AmazonS3Config
            {
                RegionEndpoint = Amazon.RegionEndpoint.EUNorth1,
                HttpClientFactory = new StubClientFactory(new StubHandler(status, xml)),
                MaxErrorRetry = 0,
            }
        );
        var options = Options.Create(
            new AwsOptions
            {
                Region = "eu-north-1",
                S3 = new S3Options
                {
                    BucketName = Bucket,
                    ImageKeyPrefix = "product-images-test",
                    AiStudioKeyPrefix = "ai-studio-test",
                },
            }
        );
        return new S3ObjectStorage(client, options);
    }

    /// <summary>Answers every request with one fixed XML body.</summary>
    private sealed class StubHandler(HttpStatusCode status, string xml) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(status) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") }
            );
    }

    /// <summary>Routes the SDK through <see cref="StubHandler"/>.</summary>
    private sealed class StubClientFactory(HttpMessageHandler handler) : HttpClientFactory
    {
        private readonly HttpClient _client = new(handler, disposeHandler: false);

        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => _client;

        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => false;
    }

    /// <summary>
    /// Sums what one counter records while it listens. Only <see cref="S3ObjectStorage"/> records
    /// <c>StorageDeletionsFailed</c>, and only this class drives it.
    /// </summary>
    private sealed class CounterSum : IDisposable
    {
        private readonly MeterListener _listener = new();
        private int _total;

        public CounterSum(Counter<int> counter)
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (ReferenceEquals(instrument, counter))
                    listener.EnableMeasurementEvents(instrument);
            };
            _listener.SetMeasurementEventCallback<int>(
                (_, value, _, _) => Interlocked.Add(ref _total, value)
            );
            _listener.Start();
        }

        public int Total => Volatile.Read(ref _total);

        public void Dispose() => _listener.Dispose();
    }
}
