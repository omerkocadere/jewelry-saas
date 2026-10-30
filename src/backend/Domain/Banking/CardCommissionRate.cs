namespace KuyumSmart.Domain.Banking;

/// <summary>
/// What one bank charges this tenant for one instalment count on its POS.
/// </summary>
/// <remarks>
/// <para><b>The rate is a contract; the bearer is a negotiation.</b> Only the first is configurable
/// here. <c>CommissionBearer</c> stays on the tender line where it belongs — its own docblock is
/// explicit that who absorbs the fee is decided at the counter, per sale, and nothing in this table
/// is allowed to decide it in advance.</para>
///
/// <para><b>Per bank account, because a jeweler runs several terminals.</b> Garanti at 1,80% on a
/// single charge and Yapı Kredi at 2,10% are the same tenant on the same afternoon, and a single
/// tenant-wide sheet would make one of the two wrong every time it was used. The account is also
/// where the money lands, so the sheet and the settlement name the same thing.</para>
///
/// <para><b>The sheet defines which instalment counts the counter offers.</b> There is no separate
/// list of allowed months: a row exists for 6 taksit because this bank sells 6 taksit. That is what
/// replaced a hard-coded <c>[1,2,3,6,9,12]</c> in the tender dialog, which both offered runs the
/// tenant's bank did not sell and hid the ones it did.</para>
///
/// <para>Shaped after <c>TenantGoldRate</c>: a flat row keyed by what it configures, with no parent
/// settings entity above it.</para>
/// </remarks>
public class CardCommissionRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The POS this rate belongs to. Unique together with <see cref="Instalments"/>.</summary>
    public int VaultId { get; set; }

    /// <summary>Months the charge is split over. <c>1</c> is a single charge, not "no instalments".</summary>
    public int Instalments { get; set; }

    /// <summary>
    /// The bank's cut, as a percentage of what the terminal is charged.
    /// </summary>
    /// <remarks>
    /// Same units and same precision as <c>SaleDocumentTender.CommissionRate</c>, which is what this
    /// pre-fills. Zero is a real answer — banks do sell interest-free single charges — and is stored
    /// rather than treated as "unset", because a missing row and a 0% row say different things: the
    /// first means the tenant has not told us, the second means the run is free.
    /// </remarks>
    public decimal Rate { get; set; }
}
