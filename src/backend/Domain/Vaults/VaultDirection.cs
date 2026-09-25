namespace KuyumSmart.Domain.Vaults;

/// <summary>Which way a movement pushes a drawer: into it, or out of it.</summary>
/// <remarks>
/// <para>Deliberately not <c>LedgerDirection</c>. That enum speaks the accountant's borç/alacak, which
/// is the wrong vocabulary for a physical drawer — "debit the çeyrek" is not a sentence anyone at the
/// counter says, and the word would reach the screen through the generated client.</para>
///
/// <para>Only <see cref="VaultMovementType.Reversal"/> needs it — an undo goes whichever way the
/// movement it undoes did not. Every other type's direction is fixed by what it is.</para>
/// </remarks>
public enum VaultDirection
{
    /// <summary>Giriş — the drawer holds more afterwards.</summary>
    In = 1,

    /// <summary>Çıkış — the drawer holds less afterwards.</summary>
    Out = -1,
}
