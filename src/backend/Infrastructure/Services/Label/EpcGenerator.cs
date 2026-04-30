namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Produces deterministic 96-bit (24 char) EPC values for RFID labels.
/// </summary>
/// <remarks>
/// Layout (24 chars / 96 bits, EPC Gen2 standard width):
/// <code>
///   4B535  {TID:D5}  0000  {PID:D10}
///   ─────  ────────  ────  ──────────
///   5 ch   5 ch      4     10 ch
///   "KS5"  tenant    pad   product id
/// </code>
/// <list type="bullet">
///   <item><c>4B53</c> = ASCII "KS" (company identifier); <c>5</c> = application version → "KS5".</item>
///   <item>All variable segments use decimal digits (0–9), which are valid hex chars — the chip stores the correct binary representation via <c>^RFW,H</c>.</item>
///   <item>Parse-back: <c>int.Parse(epc[14..24])</c> returns productId directly without hex conversion.</item>
///   <item>Deterministic: re-tagging the same product regenerates the identical EPC, so a previously-printed tag stays valid.</item>
///   <item>Cross-tenant uniqueness is guaranteed by the tenant segment.</item>
///   <item>Overflow: tenantId must fit in 5 decimal chars (≤ 99 999), productId must fit in 10 decimal chars (≤ 2 147 483 647 — int.MaxValue).</item>
/// </list>
/// </remarks>
internal static class EpcGenerator
{
    /// <summary>Max tenantId that fits in 5 decimal chars.</summary>
    public const int MaxTenantId = 99_999;

    public static string Generate(int tenantId, int productId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tenantId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tenantId, MaxTenantId);
        ArgumentOutOfRangeException.ThrowIfLessThan(productId, 1);
        return $"4B535{tenantId:D5}0000{productId:D10}";
    }
}
