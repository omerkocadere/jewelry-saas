using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// What a fiş leaves on the customer's account, and which register it is carried in.
/// </summary>
/// <param name="Amount">
/// Signed, in <paramref name="Unit"/>. Positive means the customer owes — the ledger's own
/// convention, kept through the conversion so a debt cannot change direction on the way.
/// </param>
/// <param name="RateUsed">
/// The fine-gram price the money was divided by, or <c>null</c> when nothing was converted.
/// </param>
/// <remarks>
/// <para><b>Carrying a debt in grams is not the same deal as carrying it in lira</b>, and the choice
/// is the seller's to make out loud: "kalan 20 gram olsun". Gold moves, and which side that exposure
/// falls on is exactly what the two of them are agreeing. This type is what carries that decision
/// from the counter to the ledger in one piece, instead of a unit and a figure that travel apart and
/// eventually disagree.</para>
///
/// <para>The money residual on the document is untouched by any of this — it is the balance
/// invariant, and it stays the document's own currency however the debt is carried.</para>
/// </remarks>
public readonly record struct LedgerResidual(SettlementUnit Unit, decimal Amount, decimal? RateUsed)
{
    /// <summary>The residual left in the document's own money — nothing converted.</summary>
    public static LedgerResidual InMoney(SettlementUnit currency, decimal amount) => new(currency, amount, null);

    /// <summary>The residual converted to grams of fine metal at <paramref name="gramRate"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="metalUnit"/> is not a weight unit.</exception>
    public static LedgerResidual InMetal(SettlementUnit metalUnit, decimal money, decimal gramRate)
    {
        if (!metalUnit.IsMetal())
            throw new ArgumentException($"{metalUnit} is money, not a weight unit.", nameof(metalUnit));

        return new LedgerResidual(metalUnit, ValuationMath.FineGramsOf(money, gramRate), gramRate);
    }

    /// <summary>Whether the debt was carried as metal rather than money.</summary>
    public bool IsMetal => Unit.IsMetal();

    /// <summary>
    /// Whether the ledger would hold this debt as nothing: a figure here, zero at the ledger's own
    /// precision (<see cref="CurrentAccountEntry.AtLedgerPrecision"/>).
    /// </summary>
    /// <remarks>
    /// Only a converted debt can be. Twenty lira at 6.600 a gram is 0,003 g: the fiş keeps the milligram,
    /// the ledger the centigram. Posted, it was a statement line of 0,00 that moved no balance, under a
    /// fiş that went on saying something was owed. So it is asked before the fiş exists, and the seller
    /// leaves the debt in money, where it is a figure.
    /// </remarks>
    public bool IsNothingOnTheLedger => Amount != 0m && CurrentAccountEntry.AtLedgerPrecision(Amount) == 0m;
}
