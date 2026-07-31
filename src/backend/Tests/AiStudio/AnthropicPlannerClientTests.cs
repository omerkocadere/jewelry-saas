using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Infrastructure.Services.AiStudio;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>Covers the one thing that must never regress: a genuine network/timeout failure degrades to
/// <c>null</c> (fallback-safe) rather than throwing out of <see cref="AnthropicPlannerClient.RequestPlansJsonAsync"/>.
/// Everything else about the client (request shape, response parsing) is exercised indirectly through
/// <see cref="CreativeSetPlannerTests"/> via a stubbed <see cref="IPlannerClient"/>.</summary>
public class AnthropicPlannerClientTests
{
    private static CreativeSetRequest Req() => AiStudioTestData.SetRequest();

    /// <summary>Always returns the same <see cref="AiStudioOptions"/> — sufficient for a unit test that never
    /// hot-reloads config.</summary>
    private sealed class StaticOptionsMonitor(AiStudioOptions value) : IOptionsMonitor<AiStudioOptions>
    {
        public AiStudioOptions CurrentValue { get; } = value;

        public AiStudioOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<AiStudioOptions, string?> listener) => null;
    }

    /// <summary>Simulates <c>HttpClient.Timeout</c> firing: the handler throws <see cref="TaskCanceledException"/>
    /// — an <see cref="OperationCanceledException"/> — without the caller's <see cref="CancellationToken"/>
    /// ever being cancelled. This is the exact shape that previously slipped past
    /// <c>catch (Exception ex) when (ex is not OperationCanceledException)</c> and propagated unhandled.</summary>
    private sealed class TimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.");
    }

    private static AnthropicPlannerClient ClientWithHandler(
        HttpMessageHandler handler,
        string? apiKey = "test-key",
        bool throwOnFailure = false
    )
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.test") };
        var options = new StaticOptionsMonitor(
            new AiStudioOptions
            {
                Anthropic = new AnthropicOptions { ApiKey = apiKey! },
                Planner = new PlannerOptions { ThrowOnFailure = throwOnFailure },
            }
        );
        return new AnthropicPlannerClient(httpClient, options, NullLogger<AnthropicPlannerClient>.Instance);
    }

    [Fact]
    public async Task RequestPlansJsonAsync_ReturnsNull_OnHttpClientTimeout_DoesNotThrow()
    {
        var client = ClientWithHandler(new TimeoutHandler());

        // The un-cancelled default token proves this is an internal HttpClient.Timeout, not caller cancellation —
        // exactly the case that must fall back, never propagate.
        var result = await client.RequestPlansJsonAsync(Req(), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task RequestPlansJsonAsync_Propagates_OnGenuineCallerCancellation()
    {
        var client = ClientWithHandler(new TimeoutHandler());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Caller-driven cancellation is NOT a planner failure to swallow — it must still propagate.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.RequestPlansJsonAsync(Req(), cts.Token));
    }

    [Fact]
    public async Task RequestPlansJsonAsync_ReturnsNull_WhenApiKeyMissing_AndFallbackAllowed()
    {
        var client = ClientWithHandler(new TimeoutHandler(), apiKey: "");

        Assert.Null(await client.RequestPlansJsonAsync(Req(), CancellationToken.None));
    }

    [Fact]
    public async Task RequestPlansJsonAsync_Throws_WhenApiKeyMissing_AndThrowOnFailureSet()
    {
        // ThrowOnFailure is the diagnostic escape hatch: it must surface the REAL cause (no key configured) from
        // this client, not leave the orchestrator to report a generic "got 0 plans" — the whole point of the flag.
        var client = ClientWithHandler(new TimeoutHandler(), apiKey: "", throwOnFailure: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.RequestPlansJsonAsync(Req(), CancellationToken.None)
        );
        Assert.Contains("AiStudio:Anthropic:ApiKey", ex.Message, StringComparison.Ordinal);
    }
}
