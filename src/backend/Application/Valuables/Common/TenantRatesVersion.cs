using System.Collections.Concurrent;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>Each tenant's margin version: a new one at every save.</summary>
/// <remarks>
/// <para>The margin cache keys on it, so a save makes a new key rather than deleting an old one: a read that
/// began before the save can only ever write the old key, and cannot put yesterday's margin back in front
/// of the counter. In this process's memory — one server, like the pairing codes.</para>
///
/// <para><b>Counted from where no earlier process counted.</b> A count from zero would start again at every
/// restart, and the keys with it: an entry a distributed cache kept across the restart — written before
/// the tenant's last save — would be read as current for as long as it lives. Each process starts every
/// tenant at a random origin of its own instead, so its keys are ones no earlier process wrote.</para>
/// </remarks>
public sealed class TenantRatesVersion
{
    private readonly long _origin = Random.Shared.NextInt64();
    private readonly ConcurrentDictionary<int, long> _versions = new();

    public long For(int tenantId) => _versions.GetValueOrDefault(tenantId, _origin);

    public void Advance(int tenantId) => _versions.AddOrUpdate(tenantId, _origin + 1, (_, version) => version + 1);
}
