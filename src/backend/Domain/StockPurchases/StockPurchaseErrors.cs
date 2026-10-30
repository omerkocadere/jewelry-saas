namespace KuyumSmart.Domain.StockPurchases;

public static class StockPurchaseErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("StockPurchase.Get.NotFound", "Stock purchase {0} was not found.", id);

    /// <summary>
    /// The drawer named is a bank account.
    /// </summary>
    /// <remarks>
    /// A field-level answer rather than the vault's own refusal a step later: the condition is knowable
    /// from the drawer alone, and "a bank account holds only its own money" names the wrong mistake to
    /// someone who picked the wrong row of a list.
    /// </remarks>
    public static readonly Error VaultNotADrawer = Error.Validation(
        "StockPurchase.Vault.NotADrawer",
        "Goods are taken into a drawer, not a bank account."
    );

    /// <summary>
    /// The card named is a customer's, not a supplier's.
    /// </summary>
    /// <remarks>
    /// <b>The rule that keeps what the tenant paid off the counter's screens.</b> A purchase debits the
    /// card it names with the has and the labour of the goods, and a customer's card is read by every
    /// seller — a purchase posted there would print its labour on a statement the counter can open.
    /// Supplier cards are read only by those who may see cost, so that is the only kind a purchase may
    /// name.
    /// </remarks>
    public static readonly Error NotASupplier = Error.Validation(
        "StockPurchase.Supplier.NotASupplier",
        "Goods are bought from a wholesaler's or a workshop's card, not a customer's."
    );

    public static readonly Error AlreadyCancelled = Error.Conflict(
        "StockPurchase.Cancel.AlreadyCancelled",
        "This stock purchase has already been cancelled."
    );

    /// <summary>Somebody else changed the document between the read and the write.</summary>
    public static readonly Error DocumentChanged = Error.Conflict(
        "StockPurchase.DocumentChanged",
        "The stock purchase was changed by someone else. Reload and try again."
    );

    /// <summary>
    /// The drawer no longer holds what the purchase put into it.
    /// </summary>
    /// <remarks>
    /// Its own error rather than the vault's bare "not enough": the reader needs to be told why a
    /// purchase cannot be taken back — the goods were barcoded, moved or sold since — and what to do
    /// about it, which is to correct the drawer by hand first.
    /// </remarks>
    public static readonly Error GoodsNoLongerInDrawer = Error.Conflict(
        "StockPurchase.Cancel.GoodsNoLongerInDrawer",
        "The drawer no longer holds the goods this purchase put into it, so it cannot be cancelled."
    );
}
