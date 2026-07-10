namespace KuyumSmart.Application.Common.Interfaces.Security;

/// <summary>
/// Verifies a Cloudflare Turnstile client token against Cloudflare's siteverify API. Implemented in
/// Infrastructure over a typed <c>HttpClient</c>.
/// <para>
/// Returns <c>true</c> when the token proves a human — or when Turnstile is disabled via config.
/// Returns <c>false</c> when the token is missing, invalid, expired, already-consumed, or verification
/// fails. <b>Fails closed:</b> a Cloudflare error or timeout counts as "not verified", because a rejected
/// registration is recoverable (retry) while a farmed free-credit grant is not.
/// </para>
/// </summary>
public interface ITurnstileVerifier
{
    Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken = default);
}
