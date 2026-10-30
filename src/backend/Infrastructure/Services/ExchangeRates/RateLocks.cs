using System.Collections.Concurrent;
using KuyumSmart.Application.Common.Models;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>The rate copies baskets are being priced on, held in this process's memory.</summary>
/// <remarks>
/// <para><b>Singleton.</b> A basket's lock is opened on one request and read on the ones after it — every
/// price asked while the basket fills, then the fiş. All of them must see one table. One process is the
/// deployment today (IIS in-process, no web garden); a second server would need a shared store here, the
/// same as the pairing codes (<c>PriceScreenPairings</c>). A restart forgets every lock, and the counter
/// reads that as an expired one: it opens another and prices the basket again.</para>
///
/// <para><b>An id and a reference, nothing else.</b> A <see cref="RateSnapshot"/> is immutable and the
/// cache already hands every request the one copy, so a lock copies nothing: baskets priced within the
/// same few seconds hold the same object. No tenant is on it either — the rates are the same for every
/// tenant — which is why the id is the whole credential and is drawn at random.</para>
///
/// <para><b>Swept on every open, and bounded by who can open.</b> Opening is behind a tenant role and
/// the global per-user budget, so the table needs no cap of its own — unlike the pairing codes, which a
/// stranger can ask for. An entry is an id and a date beside a copy, and the copy is what it costs: the
/// cache drops a copy within seconds, a lock keeps the one it holds alive for the lock's lifetime.</para>
/// </remarks>
public sealed class RateLocks(TimeProvider timeProvider)
{
    private readonly ConcurrentDictionary<Guid, (RateSnapshot Snapshot, DateTimeOffset ExpiresAt)> _locks = new();

    /// <summary>How many locks the table holds, expired ones it has not swept yet included.</summary>
    /// <remarks>For the tests that pin the sweep; nothing else has a use for it.</remarks>
    internal int Count => _locks.Count;

    /// <summary>Holds <paramref name="snapshot"/> under a new id for <paramref name="lifetime"/>.</summary>
    /// <param name="lifetime">
    /// Handed in rather than read here: the options it comes from are reloaded per request, and this
    /// table outlives every request. A lock keeps the lifetime it was opened with.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="lifetime"/> is zero or negative. Such a lock is born expired — <see cref="Find"/>
    /// never answers it — so the counter would be handed an id that prices nothing. The option the
    /// lifetime comes from is validated at startup; this is the table saying so for any other caller.
    /// </exception>
    public RateLock Open(RateSnapshot snapshot, TimeSpan lifetime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);

        var now = timeProvider.GetUtcNow();
        Sweep(now);

        var opened = new RateLock(Guid.NewGuid(), now + lifetime);
        _locks[opened.Id] = (snapshot, opened.ExpiresAt);

        return opened;
    }

    /// <summary>The copy <paramref name="id"/> holds, or <c>null</c> when it names no lock or one whose time is up.</summary>
    /// <remarks>
    /// One answer for both, on purpose: the counter does the same thing either way — opens a new lock —
    /// and telling "expired" from "never existed" would only tell a guesser which ids were once real.
    /// </remarks>
    public RateSnapshot? Find(Guid id) =>
        _locks.TryGetValue(id, out var held) && held.ExpiresAt > timeProvider.GetUtcNow() ? held.Snapshot : null;

    /// <summary>Forgets every lock whose time is up, so a copy nobody can read any more can be collected.</summary>
    private void Sweep(DateTimeOffset now)
    {
        foreach (var (id, held) in _locks)
        {
            if (held.ExpiresAt <= now)
                _locks.TryRemove(id, out _);
        }
    }
}
