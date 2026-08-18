using KuyumSmart.Infrastructure.Services.AiStudio.Providers.KieAi;
using KuyumSmart.Infrastructure.Services.AiStudio.Providers;
using KuyumSmart.Infrastructure.Services.AiStudio;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The kie.ai wire dialect. Three behaviours of this API make it unlike every other client in the codebase, all
/// verified against the live service on 2026-08-15, and all of them silently break the render if mishandled:
/// errors arrive as HTTP 200 with the real status in the body's <c>code</c>; <c>resultJson</c> is a JSON string
/// nested inside the JSON; and <c>failCode</c>/<c>failMsg</c> are <c>null</c> on success rather than the empty
/// strings the docs show. These tests pin all three.
/// </summary>
public class KieAiDialectTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }

    private static HttpResponseMessage Ok(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (KieAiDialect Dialect, StubHandler Handler) Build(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new StubHandler(respond);
        var options = new StaticOptionsMonitor<AiStudioOptions>(
            new AiStudioOptions { KieAi = new KieAiOptions { ApiKey = "test-key" } }
        );
        return (new KieAiDialect(new HttpClient(handler), options), handler);
    }

    // ─── submit ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Submit_SendsModelInTheBody_WithABearerKey()
    {
        var (dialect, handler) = Build(_ => Ok("""{"code":200,"msg":"success","data":{"taskId":"t-1"}}"""));

        var outcome = await dialect.SubmitAsync("google/nano-banana-edit", new { prompt = "x" }, default);

        var queued = Assert.IsType<SubmitOutcome.Queued>(outcome);
        Assert.Equal("t-1", queued.Ticket.Id);
        Assert.Equal("Bearer", handler.LastRequest!.Headers.Authorization!.Scheme);
        Assert.Equal("test-key", handler.LastRequest.Headers.Authorization.Parameter);
        Assert.EndsWith("/api/v1/jobs/createTask", handler.LastRequest.RequestUri!.AbsolutePath);
        // The model travels in the body, not the URL path — the biggest shape difference from fal.
        Assert.Contains("\"model\":\"google/nano-banana-edit\"", handler.LastBody);
        Assert.Contains("\"input\":", handler.LastBody);
    }

    /// <summary>The kie trap: a 200 status does NOT mean success. Treating IsSuccessStatusCode as the signal
    /// would parse an error body as a task and then poll a task id that never existed.
    /// <para>The <see cref="RejectionKind"/> is the load-bearing half. 401/402 are the shared ACCOUNT's — one
    /// vendor account serves every tenant, so they must escalate rather than read as one jeweler's bad prompt —
    /// while 500 here is kie's PAYLOAD-VALIDATION code, not a server fault, so it must not be retried.</para></summary>
    [Theory]
    [InlineData(401, "Unauthorized – Authentication failed.", RejectionKind.Account)]
    [InlineData(402, "Insufficient credits", RejectionKind.Account)]
    [InlineData(500, "image_urls file type not supported", RejectionKind.Request)]
    [InlineData(429, "Rate limit exceeded", RejectionKind.Transient)]
    public async Task Submit_TreatsBodyCodeAsTheRealStatus_EvenOnHttp200(int code, string message, RejectionKind kind)
    {
        var (dialect, _) = Build(_ => Ok($$"""{"code":{{code}},"msg":"{{message}}","data":null}"""));

        var outcome = await dialect.SubmitAsync("google/nano-banana-edit", new { prompt = "x" }, default);

        var rejected = Assert.IsType<SubmitOutcome.Rejected>(outcome);
        Assert.Equal(code, rejected.Code);
        Assert.Equal(kind, rejected.Kind);
        Assert.Equal(kind is RejectionKind.Transient, rejected.Retryable);
    }

    /// <summary>The SAME number means different things at the two levels, which is why one classifier cannot serve
    /// both. A transport 500 is kie's edge genuinely faulting and is worth another attempt; the envelope's
    /// <c>{"code":500}</c> above is a rejected payload and is not.</summary>
    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, RejectionKind.Account)]
    [InlineData(HttpStatusCode.Unauthorized, RejectionKind.Account)]
    [InlineData(HttpStatusCode.InternalServerError, RejectionKind.Transient)]
    [InlineData(HttpStatusCode.TooManyRequests, RejectionKind.Transient)]
    [InlineData(HttpStatusCode.BadRequest, RejectionKind.Request)]
    public async Task Submit_ClassifiesATransportFailure_SeparatelyFromTheEnvelope(
        HttpStatusCode status,
        RejectionKind kind
    )
    {
        var (dialect, _) = Build(_ => new HttpResponseMessage(status) { Content = new StringContent("nope") });

        var outcome = await dialect.SubmitAsync("nano-banana-2", new { prompt = "x" }, default);

        var rejected = Assert.IsType<SubmitOutcome.Rejected>(outcome);
        Assert.Equal((int)status, rejected.Code);
        Assert.Equal(kind, rejected.Kind);
    }

    [Fact]
    public async Task Submit_RejectsAnUnparseableBody_WithoutThrowing()
    {
        var (dialect, _) = Build(_ => Ok("<html>gateway error</html>"));

        var outcome = await dialect.SubmitAsync("google/nano-banana-edit", new { prompt = "x" }, default);

        var rejected = Assert.IsType<SubmitOutcome.Rejected>(outcome);
        // Not Account: an unreadable body proves nothing about the balance or the key, and a false escalation
        // that pages someone to "top up" an account that is fine is worse than none.
        Assert.Equal(RejectionKind.Request, rejected.Kind);
    }

    // ─── poll ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Poll_UnwrapsTheDoubleEncodedResultJson()
    {
        // resultJson is a JSON STRING inside the JSON — it has to be parsed a second time to reach resultUrls.
        var (dialect, handler) = Build(_ =>
            Ok(
                """
                {"code":200,"msg":"success","data":{"taskId":"t-1","state":"success",
                 "resultJson":"{\"resultUrls\":[\"https://tempfile.aiquickdraw.com/a.png\"]}",
                 "failCode":null,"failMsg":null}}
                """
            )
        );

        var outcome = await dialect.PollAsync(new KieQueueTicket("t-1"), default);

        var done = Assert.IsType<PollOutcome.Completed>(outcome);
        Assert.Equal("https://tempfile.aiquickdraw.com/a.png", Assert.Single(done.ImageUrls));
        Assert.Contains("taskId=t-1", handler.LastRequest!.RequestUri!.Query);
    }

    [Fact]
    public async Task Poll_CarriesWhatTheVendorBilled()
    {
        // creditsConsumed is the only place the vendor's own price appears. It is what makes "an upscale of a 1K
        // master costs twice an upscale of a 2K one" answerable from data instead of by running both by hand.
        var (dialect, _) = Build(_ =>
            Ok(
                """
                {"code":200,"msg":"success","data":{"taskId":"t-1","state":"success",
                 "resultJson":"{\"resultUrls\":[\"https://tempfile.aiquickdraw.com/a.png\"]}",
                 "creditsConsumed":20,"failCode":null,"failMsg":null}}
                """
            )
        );

        var outcome = await dialect.PollAsync(new KieQueueTicket("t-1"), default);

        Assert.Equal(20m, Assert.IsType<PollOutcome.Completed>(outcome).VendorCredits);
    }

    [Fact]
    public async Task Poll_ReportsNoCost_WhenTheVendorOmitsIt()
    {
        // Null, never 0: a missing price means "unknown", and folding it to zero would report the job as free
        // and drag every cost average down with it.
        var (dialect, _) = Build(_ =>
            Ok(
                """
                {"code":200,"msg":"success","data":{"taskId":"t-1","state":"success",
                 "resultJson":"{\"resultUrls\":[\"https://tempfile.aiquickdraw.com/a.png\"]}",
                 "failCode":null,"failMsg":null}}
                """
            )
        );

        var outcome = await dialect.PollAsync(new KieQueueTicket("t-1"), default);

        Assert.Null(Assert.IsType<PollOutcome.Completed>(outcome).VendorCredits);
    }

    [Fact]
    public async Task Poll_ReportsTerminalFailure_WithTheVendorsReason()
    {
        var (dialect, _) = Build(_ =>
            Ok(
                """
                {"code":200,"msg":"success","data":{"taskId":"t-1","state":"fail",
                 "failCode":"content_policy","failMsg":"blocked by moderation"}}
                """
            )
        );

        var outcome = await dialect.PollAsync(new KieQueueTicket("t-1"), default);

        // Failing here — rather than returning Pending — is what stops a moderation refusal from being reported
        // as a timeout three minutes later.
        var failed = Assert.IsType<PollOutcome.Failed>(outcome);
        Assert.Equal("content_policy", failed.Code);
        Assert.Contains("moderation", failed.Message);
    }

    [Theory]
    [InlineData("waiting")]
    [InlineData("queuing")]
    [InlineData("generating")]
    [InlineData("some-future-state-we-have-never-seen")]
    public async Task Poll_TreatsEveryNonTerminalState_AsStillRunning(string state)
    {
        var (dialect, _) = Build(_ =>
            Ok($$$"""{"code":200,"data":{"taskId":"t-1","state":"{{{state}}}"}}""")
        );

        // An unknown state must never turn a healthy render into a hard failure.
        Assert.IsType<PollOutcome.Pending>(await dialect.PollAsync(new KieQueueTicket("t-1"), default));
    }

    [Fact]
    public async Task Poll_ReportsNoUrls_WhenResultJsonIsUnusable()
    {
        var (dialect, _) = Build(_ =>
            Ok("""{"code":200,"data":{"taskId":"t-1","state":"success","resultJson":"not json at all"}}""")
        );

        var outcome = await dialect.PollAsync(new KieQueueTicket("t-1"), default);

        // Completed-with-no-image, which the orchestrator turns into ProviderReturnedNoImage — not a crash.
        Assert.Empty(Assert.IsType<PollOutcome.Completed>(outcome).ImageUrls);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task Poll_KeepsPolling_OnATransientTransportStatus(HttpStatusCode status)
    {
        var (dialect, _) = Build(_ => new HttpResponseMessage(status) { Content = new StringContent("busy") });

        Assert.IsType<PollOutcome.Pending>(await dialect.PollAsync(new KieQueueTicket("t-1"), default));
    }

    // ─── upscale factor ──────────────────────────────────────────────────────

    /// <summary>Topaz accepts only "1", "2" and "4" — as STRINGS — so the continuous factor our print target
    /// implies has to snap to the nearest of them.</summary>
    [Theory]
    [InlineData(1024, "4")] // 4096/1024 = ×4 exactly
    [InlineData(2048, "2")] // ×2 exactly
    [InlineData(1800, "2")] // ×2.27 → nearest allowed is 2
    [InlineData(4096, "1")] // already at target → no upscale
    public async Task BuildUpscaleInput_SnapsTheFactorToTopazsAllowedSet(int sourceLongEdge, string expected)
    {
        var (dialect, _) = Build(_ => Ok("{}"));

        var input = await dialect.BuildUpscaleInputAsync(
            "https://x/y.webp",
            _ => Task.FromResult(new PixelSize(sourceLongEdge, sourceLongEdge)),
            default
        );

        var json = System.Text.Json.JsonSerializer.Serialize(input);
        Assert.Contains($"\"upscale_factor\":\"{expected}\"", json);
    }
}
