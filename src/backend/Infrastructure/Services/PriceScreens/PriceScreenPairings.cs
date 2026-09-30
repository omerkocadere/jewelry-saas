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

    /// <summary>
    /// A code is claimable only while a TV is asking about it. The TV asks every four seconds, so ten
    /// seconds of silence means it was switched off, reloaded, or moved on — and a claim then would
    /// create a screen nobody collects.
    /// </summary>
    internal static readonly TimeSpan Watched = TimeSpan.FromSeconds(10);

    /// <summary>How long a claimed code outlives its expiry, and how long a collected one can be collected again — so a claim in its last second, or a "paired" answer lost on the way, still reaches the TV.</summary>
    internal static readonly TimeSpan Collect = TimeSpan.FromMinutes(1);

    private const int MaxWaiting = 10_000;

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public PairingTicket? Open()
    {
        var now = timeProvider.GetUtcNow();
        Sweep(now);

        if (_entries.Count >= MaxWaiting)
            return null;

        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var entry = new Entry(secret, now + Lifetime, askedAt: now);

        // A million codes and a few hundred waiting at most: a collision is rare, and retrying is the
        // whole of the answer.
        while (true)
        {
            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            if (_entries.TryAdd(code, entry))
                return new PairingTicket(code, secret, entry.ExpiresAt);
        }
    }

    public bool IsPending(string code) => Live(code) is { } entry && Claimable(entry, timeProvider.GetUtcNow());

    public bool Claim(string code, PairedScreen screen)
    {
        if (Live(code) is not { } entry)
            return false;

        lock (entry)
        {
            var now = timeProvider.GetUtcNow();
            if (!Claimable(entry, now))
                return false;

            entry.Screen = screen;
            if (entry.ExpiresAt < now + Collect)
                entry.ExpiresAt = now + Collect;

            return true;
        }
    }

    public PairingPoll? Poll(string code, string secret)
    {
        if (Live(code) is not { } entry || !SameSecret(entry.Secret, secret))
            return null;

        lock (entry)
        {
            var now = timeProvider.GetUtcNow();
            entry.AskedAt = now;

            if (entry.Screen is not { } screen)
                return new PairingPoll(Screen: null);

            // Collected: the TV holds a cookie now — unless the answer was lost on the way. The same secret
            // may collect again for a minute from the first collection; after that the sweep forgets it.
            if (!entry.Collected)
            {
                entry.Collected = true;
                entry.ExpiresAt = now + Collect;
            }

            return new PairingPoll(screen);
        }
    }

    private static bool Claimable(Entry entry, DateTimeOffset now) => entry.Screen is null && now - entry.AskedAt <= Watched;

    private Entry? Live(string code) =>
        _entries.TryGetValue(code, out var entry) && entry.ExpiresAt > timeProvider.GetUtcNow() ? entry : null;

    private void Sweep(DateTimeOffset now)
    {
        foreach (var (code, entry) in _entries)
        {
            if (entry.ExpiresAt <= now)
                // The pair, not the key: a code swept here may already belong to a newer TV.
                _entries.TryRemove(KeyValuePair.Create(code, entry));
        }
    }

    private static bool SameSecret(string expected, string given) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given));

    private sealed class Entry(string secret, DateTimeOffset expiresAt, DateTimeOffset askedAt)
    {
        public string Secret { get; } = secret;
        public DateTimeOffset ExpiresAt { get; set; } = expiresAt;

        /// <summary>When the TV last asked about this code — at opening, then at every poll.</summary>
        public DateTimeOffset AskedAt { get; set; } = askedAt;

        public PairedScreen? Screen { get; set; }

        /// <summary>Whether the TV has had its paired answer — from then, the code lives one more minute at most.</summary>
        public bool Collected { get; set; }
    }
}
