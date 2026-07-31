using System.Net;
using System.Text;
using System.Text.Json;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.AiStudio;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>Mirrors <see cref="AnthropicPlannerClientTests"/> for the second, config-switchable provider: the
/// happy-path response parse (<c>choices[0].message.content</c> → the <c>plans</c> array), and the fail-soft
/// timeout contract that must never regress — a genuine network/timeout failure degrades to <c>null</c> rather
/// than throwing out of <see cref="OpenAiPlannerClient.RequestPlansJsonAsync"/>.</summary>
public class OpenAiPlannerClientTests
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

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    /// <summary>Simulates <c>HttpClient.Timeout</c> firing: the handler throws <see cref="TaskCanceledException"/>
    /// — an <see cref="OperationCanceledException"/> — without the caller's <see cref="CancellationToken"/> ever
    /// being cancelled. This is the exact shape that previously slipped past
    /// <c>catch (Exception ex) when (ex is not OperationCanceledException)</c> and propagated unhandled
    /// (fixed in AnthropicPlannerClient; OpenAiPlannerClient must replicate the fix, not reintroduce the bug).</summary>
    private sealed class TimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.");
    }

    private static OpenAiPlannerClient ClientWithHandler(HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.openai.test") };
        var options = new StaticOptionsMonitor(new AiStudioOptions { OpenAi = new OpenAiOptions { ApiKey = "test-key" } });
        return new OpenAiPlannerClient(httpClient, options, NullLogger<OpenAiPlannerClient>.Instance);
    }

    [Fact]
    public async Task RequestPlansJsonAsync_ReturnsWholeResultJson_FromValidChatCompletionResponse()
    {
        const string plansJson =
            """[{"concept":"a","surface":"b","composition":"c","lighting":"d","colorRelation":"e","propApproach":"f"}]""";
        var messageContent = $$"""{"jewelryType":"ring","metalColour":"yellow gold","plans":{{plansJson}}}""";
        var responseBody = $$"""
            {
                "choices": [
                    { "message": { "role": "assistant", "content": {{JsonQuote(messageContent)}} } }
                ]
            }
            """;

        var client = ClientWithHandler(
            new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
            })
        );

        var result = await client.RequestPlansJsonAsync(Req(), CancellationToken.None);

        Assert.NotNull(result);
        using var doc = JsonDocument.Parse(result!);
        Assert.Equal("ring", doc.RootElement.GetProperty("jewelryType").GetString());
        Assert.Equal("yellow gold", doc.RootElement.GetProperty("metalColour").GetString());
        var plans = CreativeScenePlan.ArrayFromJson(doc.RootElement.GetProperty("plans").GetRawText());
        Assert.NotNull(plans);
        Assert.Single(plans!);
        Assert.Equal("a", plans![0].Concept);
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

    private static string JsonQuote(string value) => JsonSerializer.Serialize(value);
}
