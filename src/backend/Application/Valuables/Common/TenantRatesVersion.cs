using System.Collections.Concurrent;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>How many times each shop has saved its margins since this process started.</summary>
/// <remarks>
/// The margin cache keys on it, so a save makes a new key rather than deleting an old one: a read that
/// began before the save can only ever write the old key, and cannot put yesterday's margin back in front
/// of the counter. In this process's memory — one server, like the pairing codes.
/// </remarks>
public sealed class TenantRatesVersion
{
    private readonly ConcurrentDictionary<int, long> _versions = new();

    public long For(int tenantId) => _versions.GetValueOrDefault(tenantId);

    public void Advance(int tenantId) => _versions.AddOrUpdate(tenantId, 1, (_, version) => version + 1);
}
