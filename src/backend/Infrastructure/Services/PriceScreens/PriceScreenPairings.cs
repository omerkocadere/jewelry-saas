using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using KuyumSmart.Application.PriceScreens.Common;

namespace KuyumSmart.Infrastructure.Services.PriceScreens;

/// <summary>The pairing codes TVs are waiting on, held in this process's memory.</summary>
/// <remarks>
/// <para><b>Singleton.</b> A TV opens a code on one request and a phone claims it on another; both must
/// see the same table. One process is the deployment today (IIS in-process, no web garden); a second
/// server would need a shared store here, the same as the SSE buses.</para>
///
/// <para><b>Bounded.</b> Opening a code is anonymous, so the table is capped and swept of expired codes
/// on every open — a flood of requests can fill it, but not grow it.</para>
/// </remarks>
internal sealed class PriceScreenPairings(TimeProvider timeProvider) : IPriceScreenPairings
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const int MaxWaiting = 10_000;

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public PairingTicket? Open()
    {
        var now = timeProvider.GetUtcNow();
        Sweep(now);

        if (_entries.Count >= MaxWaiting)
            return null;

        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var entry = new Entry(secret, now + Lifetime);

        // A million codes and a few hundred waiting at most: a collision is rare, and retrying is the
        // whole of the answer.
        while (true)
        {
            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            if (_entries.TryAdd(code, entry))
                return new PairingTicket(code, secret, entry.ExpiresAt);
        }
    }

    public bool IsPending(string code) =>
        Live(code) is { } entry && entry.Screen is null;

    public bool Claim(string code, PairedScreen screen)
    {
        if (Live(code) is not { } entry)
            return false;

        lock (entry)
        {
            if (entry.Screen is not null)
                return false;

            entry.Screen = screen;
            return true;
        }
    }

    public PairingPoll Poll(string code, string secret)
    {
        if (Live(code) is not { } entry || !SameSecret(entry.Secret, secret))
            return new PairingPoll(PairingStatus.Unknown, null);

        lock (entry)
        {
            if (entry.Screen is not { } screen)
                return new PairingPoll(PairingStatus.Pending, null);

            // Collected once: the TV now holds a cookie, and the code must not hand out a second.
            _entries.TryRemove(code, out _);
            return new PairingPoll(PairingStatus.Paired, screen);
        }
    }

    private Entry? Live(string code) =>
        _entries.TryGetValue(code, out var entry) && entry.ExpiresAt > timeProvider.GetUtcNow() ? entry : null;

    private void Sweep(DateTimeOffset now)
    {
        foreach (var (code, entry) in _entries)
        {
            if (entry.ExpiresAt <= now)
                _entries.TryRemove(code, out _);
        }
    }

    private static bool SameSecret(string expected, string given) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given));

    private sealed class Entry(string secret, DateTimeOffset expiresAt)
    {
        public string Secret { get; } = secret;
        public DateTimeOffset ExpiresAt { get; } = expiresAt;
        public PairedScreen? Screen { get; set; }
    }
}
