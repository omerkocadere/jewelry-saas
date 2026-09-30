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
/// <para><b>Bounded, and never full for a TV that is asking.</b> Opening a code is anonymous, and the
/// per-address budget partitions IPv6 by /64 — a single /56 holds 256 of them — so a flood can reach any
/// cap. A full table therefore does not refuse: the unclaimed code its TV asked about least recently makes
/// way. A flood's codes nobody asks about go first; a TV asking every four seconds is the last to go, so
/// pushing a real one out means asking about all ten thousand codes faster than it does. Every open also
/// sweeps what has expired, and a code no TV has asked about for <see cref="Abandoned"/> — which no phone
/// can claim any more anyway.</para>
///
/// <para><b>Dropped under its lock.</b> A code is expired before it leaves the table, under the same lock a
/// claim takes, so a claim racing the drop either lands first — and the claimed code stays — or finds the
/// code gone. Never a claim on a code no TV will collect.</para>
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

    /// <summary>
    /// How long an unclaimed code outlives its TV's last question before the table forgets it. Long past
    /// <see cref="Watched"/>, so a TV whose network drops for half a minute comes back to the code it shows
    /// rather than a fresh one; a TV gone for good costs a minute of memory, not ten.
    /// </summary>
    internal static readonly TimeSpan Abandoned = TimeSpan.FromMinutes(1);

    internal const int MaxWaiting = 10_000;

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public PairingTicket? Open()
    {
        var now = timeProvider.GetUtcNow();
        var (waiting, stalest) = Sweep(now);

        // Full: the least recently asked code makes way (class remarks). Null only when every code in the
        // table is already claimed — ten thousand screens being paired inside one minute.
        if (waiting >= MaxWaiting && (stalest is not { } victim || !TryDrop(victim, now)))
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

    // Expiry is checked here, under the claim's lock, and not only by Live before it: a code dropped
    // between the two is expired by then, and must not be claimed.
    private static bool Claimable(Entry entry, DateTimeOffset now) =>
        entry.Screen is null && entry.ExpiresAt > now && now - entry.AskedAt <= Watched;

    private Entry? Live(string code) =>
        _entries.TryGetValue(code, out var entry) && entry.ExpiresAt > timeProvider.GetUtcNow() ? entry : null;

    /// <summary>
    /// One pass over the table: forgets every code that has expired or been abandoned, and counts the rest —
    /// the table's own count would take every one of its locks on every anonymous open.
    /// </summary>
    /// <returns>How many codes are left, and the unclaimed one its TV asked about least recently.</returns>
    private (int Waiting, KeyValuePair<string, Entry>? Stalest) Sweep(DateTimeOffset now)
    {
        var waiting = 0;
        KeyValuePair<string, Entry>? stalest = null;

        foreach (var pair in _entries)
        {
            var entry = pair.Value;

            if (entry.ExpiresAt <= now)
            {
                // The pair, not the key: a code swept here may already belong to a newer TV.
                _entries.TryRemove(pair);
                continue;
            }

            if (entry.Screen is null && now - entry.AskedAt > Abandoned && TryDrop(pair, now))
                continue;

            waiting++;

            if (entry.Screen is null && (stalest is null || entry.AskedAt < stalest.Value.Value.AskedAt))
                stalest = pair;
        }

        return (waiting, stalest);
    }

    /// <summary>
    /// Takes an unclaimed code out of the table before its time — expired first, under the claim's lock (class
    /// remarks).
    /// </summary>
    /// <returns><c>false</c> if a phone claimed it meanwhile: a claimed code stays until its TV collects it.</returns>
    private bool TryDrop(KeyValuePair<string, Entry> pair, DateTimeOffset now)
    {
        lock (pair.Value)
        {
            if (pair.Value.Screen is not null)
                return false;

            pair.Value.ExpiresAt = now;
        }

        _entries.TryRemove(pair);
        return true;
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
