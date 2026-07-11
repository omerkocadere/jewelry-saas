using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.Interfaces.Security;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Security;

/// <summary>
/// Verifies Cloudflare Turnstile tokens over a typed <see cref="HttpClient"/>. See <see cref="ITurnstileVerifier"/>.
/// </summary>
public sealed partial class TurnstileVerifier(
    HttpClient httpClient,
    IOptions<TurnstileOptions> options,
    IHostEnvironment environment,
    ILogger<TurnstileVerifier> logger
) : ITurnstileVerifier
{
    private readonly TurnstileOptions _options = options.Value;

    // Environment-selected secret (mirrors DatabaseServiceExtensions' Prod/Test split): the real key in
    // Production, Cloudflare's always-pass dummy elsewhere.
    private readonly string _secretKey = environment.IsProduction()
        ? options.Value.ProdSecretKey
        : options.Value.TestSecretKey;

    public async Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken = default)
    {
        // Disabled (local/dev without a Cloudflare account): skip verification entirely.
        if (!_options.Enabled)
            return true;

        // No token → nothing to verify. A scripted POST that skips the widget lands here.
        if (string.IsNullOrWhiteSpace(token))
        {
            LogMissingToken();
            return false;
        }

        try
        {
            using var content = new FormUrlEncodedContent(
                new Dictionary<string, string> { ["secret"] = _secretKey, ["response"] = token }
            );

            using var response = await httpClient.PostAsync(_options.VerifyUrl, content, cancellationToken);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<SiteVerifyResponse>(cancellationToken);
            if (result?.Success == true)
                return true;

            LogVerificationRejected(string.Join(",", result?.ErrorCodes ?? []));
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // Genuine caller cancellation (client disconnect) — not a verification outcome.
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Fail closed on the expected transient failures (network error, HttpClient timeout, or a
            // malformed response) so an unreachable/slow Cloudflare can't become a hole that lets
            // unverified sign-ups through. Anything unexpected propagates and surfaces loudly as a 500.
            LogVerificationError(ex);
            return false;
        }
    }

    private sealed record SiteVerifyResponse(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes
    );

    [LoggerMessage(LogLevel.Warning, "Turnstile verification failed: no token supplied.")]
    private partial void LogMissingToken();

    [LoggerMessage(LogLevel.Warning, "Turnstile verification rejected. Error codes: {ErrorCodes}")]
    private partial void LogVerificationRejected(string errorCodes);

    [LoggerMessage(LogLevel.Warning, "Turnstile verification errored (failing closed).")]
    private partial void LogVerificationError(Exception exception);
}
