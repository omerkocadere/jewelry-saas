using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Banking;

/// <summary>
/// One of the shop's bank accounts — where a havale lands.
/// </summary>
/// <remarks>
/// <para><b>A lookup, not a ledger.</b> It names the account a transfer arrived in and nothing more:
/// there is no balance here, and no movements. The shop already has that in its own banking, and a
/// second copy would be a number that drifts and that nobody reconciles. What KuyumSmart owes an
/// answer for is "which account did today's transfers go to", and the documents carry that.</para>
///
/// <para>Closed rather than deleted once documents point at it — the same rule the rest of the
/// counter runs on.</para>
/// </remarks>
public sealed class BankAccount : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>What the seller calls it — "Garanti", "İş Bankası ticari".</summary>
    public string Name { get; set; } = string.Empty;

    public string? Iban { get; set; }

    /// <summary>The money the account is held in. Never a metal unit.</summary>
    public SettlementUnit Currency { get; set; } = SettlementUnit.TRY;

    public bool IsActive { get; set; } = true;
}
