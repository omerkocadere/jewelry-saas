namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Produces deterministic 96-bit (24 hex char) EPC values for RFID labels.
/// </summary>
/// <remarks>
/// Layout (24 hex chars / 96 bits, EPC Gen2 standard width):
/// <code>
///   4B535  {TID:X4}  {SID:X3}  0000  {PID:X8}
///   ─────  ────────  ────────  ────  ──────────
///   5 ch   4 ch      3 ch      4 ch  8 ch
///   "KS5"  tenant    store     pad   product id
/// </code>
/// <list type="bullet">
///   <item><c>4B53</c> = ASCII "KS" (company identifier); <c>5</c> = application version → "KS5".</item>
///   <item>Deterministic: re-tagging the same product regenerates the identical EPC, so a previously-printed tag stays valid.</item>
///   <item>Cross-tenant uniqueness is guaranteed by the tenant + store segment.</item>
///   <item>Overflow: tenantId must fit in 4 hex chars (≤ 65 535) and storeId in 3 hex chars (≤ 4 095).</item>
/// </list>
/// </remarks>
internal static class EpcGenerator
{
    /// <summary>Max tenantId that fits in 4 hex chars (2^16 - 1).</summary>
    public const int MaxTenantId = 0xFFFF;

    /// <summary>Max storeId that fits in 3 hex chars (2^12 - 1).</summary>
    public const int MaxStoreId = 0xFFF;

    public static string Generate(int tenantId, int storeId, int productId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tenantId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tenantId, MaxTenantId);
        ArgumentOutOfRangeException.ThrowIfLessThan(storeId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(storeId, MaxStoreId);
        ArgumentOutOfRangeException.ThrowIfLessThan(productId, 1);
        return $"4B535{tenantId:X4}{storeId:X3}0000{productId:X8}";
    }
}
