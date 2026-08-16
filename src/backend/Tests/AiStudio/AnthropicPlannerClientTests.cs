using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Tests.TestSupport;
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
        var options = new StaticOptionsMonitor<AiStudioOptions>(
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
    public async Task RequestPlansJsonAsync_ReturnsNull_WhenApiKeyMissing()
    {
        // The client is fail-soft ALWAYS: it reports "no plans" and never decides what that means. Whether a
        // missing key degrades to deterministic plans or fails the render is CreativeSetPlanner's single call
        // (AiStudio:Planner:ThrowOnFailure). Deciding it here too meant the client's own exception won the race
        // and the jeweler got a generic "unexpected error" instead of the coded scene-planning message.
        var client = ClientWithHandler(new TimeoutHandler(), apiKey: "", throwOnFailure: true);

        Assert.Null(await client.RequestPlansJsonAsync(Req(), CancellationToken.None));
    }
}
