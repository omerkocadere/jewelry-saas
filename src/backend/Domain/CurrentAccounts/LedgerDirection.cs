namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>
/// Which way a movement pushes a current account, in the accountant's own words: <b>borç</b> /
/// <b>alacak</b>.
/// </summary>
/// <remarks>
/// Only needed for the entry types that genuinely go both ways — a correction and an opening
/// balance. Every other type's direction is fixed by what it is, and asking the caller for it again
/// would just be one more place to get it wrong.
/// </remarks>
public enum LedgerDirection
{
    /// <summary>Borç — the customer owes more.</summary>
    Debit = 1,

    /// <summary>Alacak — the customer owes less.</summary>
    Credit = -1,
}
