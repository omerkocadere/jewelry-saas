namespace KuyumSmart.Domain.Sales;

public static class SaleErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("Sale.Get.NotFound", "Sale document {0} was not found.", id);

    /// <summary>
    /// The document does not settle and names no customer.
    /// </summary>
    /// <remarks>
    /// The one refusal a seller will meet often, and the whole reason veresiye is safe here: a debt
    /// with nobody's name on it cannot be collected, chased, or shown to anyone. Validation rather
    /// than conflict — there is a field to fill in, and the POS screen puts the cursor in it.
    /// </remarks>
    public static readonly Error CustomerRequiredForCredit = Error.Validation(
        "Sale.CustomerRequiredForCredit",
        "A document that does not settle in full must name a customer."
    );

    /// <summary>Nothing bought and nothing sold. Not a document.</summary>
    public static readonly Error Empty = Error.Validation(
        "Sale.Empty",
        "A document needs at least one item or one tender."
    );

    /// <summary>
    /// A barcoded product is not in a state that can be sold.
    /// </summary>
    /// <remarks>
    /// Conflict, not not-found: the product exists and the seller is looking at it. It is already
    /// sold, still a draft, or in the bin — all of which the seller fixes by picking a different
    /// piece, not by correcting a field.
    /// </remarks>
    public static Error ProductNotSellable(string code) =>
        Error.Conflict("Sale.Product.NotSellable", "Product {0} is not available for sale.", code);

    /// <summary>The product belongs to another store — a seller cannot sell stock they do not hold.</summary>
    public static Error ProductNotInStore(string code) =>
        Error.Conflict("Sale.Product.NotInStore", "Product {0} belongs to another store.", code);

    public static Error ProductNotFound(int productId) =>
        Error.NotFound("Sale.Product.NotFound", "Product {0} was not found.", productId);

    /// <summary>
    /// The same product appears on the document twice.
    /// </summary>
    /// <remarks>
    /// A <c>Product</c> row is one physical piece, so a second line is the same ring sold twice. Left
    /// alone it takes the price twice and marks the product sold once.
    /// </remarks>
    public static Error ProductListedTwice(string code) =>
        Error.Validation("Sale.Product.ListedTwice", "Product {0} is on this document more than once.", code);

    public static readonly Error AlreadyCancelled = Error.Conflict(
        "Sale.AlreadyCancelled",
        "This document has already been cancelled."
    );

    /// <summary>
    /// Raised when DbUpdateConcurrencyException is caught — two phones acted on the same document at
    /// once and the second lost the race.
    /// </summary>
    public static readonly Error DocumentChanged = Error.Conflict(
        "Sale.Conflict.DocumentChanged",
        "The document was changed by another operation. Please reload and try again."
    );

    public static Error BankAccountNotFound(int bankAccountId) =>
        Error.NotFound("Sale.BankAccount.NotFound", "Bank account {0} was not found.", bankAccountId);

    public static Error BankAccountInactive(string name) =>
        Error.Conflict("Sale.BankAccount.Inactive", "Bank account '{0}' is closed.", name);

    public static Error BankAccountNameAlreadyExists(string name) =>
        Error.Conflict("BankAccount.Name.AlreadyExists", "A bank account named '{0}' already exists.", name);

    /// <summary>
    /// The residual was asked for in a currency the document is not written in.
    /// </summary>
    /// <remarks>
    /// Converting it would need a second rate on top of the line prices, and the document's own
    /// totals would then no longer explain the ledger entry beside them. A debt in another currency
    /// is a separate agreement and belongs on a separate entry.
    /// </remarks>
    public static readonly Error ResidualCurrencyMismatch = Error.Validation(
        "Sale.ResidualCurrencyMismatch",
        "A residual can only be carried in the document's own currency or in fine grams."
    );

    /// <summary>The account still has transfers pointing at it, so it is closed rather than removed.</summary>
    public static readonly Error BankAccountInUse = Error.Conflict(
        "BankAccount.InUse",
        "This bank account is used by existing documents and cannot be deleted. Close it instead."
    );

    /// <summary>
    /// A seller went outside the latitude the shop gave them.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately carries no figure.</b> Naming the floor would hand back the label times a
    /// percentage — harmless — but naming why it is that floor, or reporting a limit bound by the cost
    /// instead, gives up the one number a seller must not have. The POS already prints the limit where
    /// no customer can read it; a seller who reaches this has gone past what it showed them.
    /// </remarks>
    public static readonly Error PriceOutsideSellerLatitude = Error.Validation(
        "Sale.Price.OutsideSellerLatitude",
        "This price is outside what you may agree to. Ask a manager."
    );

    /// <summary>The shop would lose on this line, and nobody has said they mean it.</summary>
    /// <remarks>
    /// Distinct from <see cref="PriceOutsideSellerLatitude"/> because the client does something
    /// different with it: staff never see it — the latitude refuses them first — and an owner is asked
    /// a question and may resend with <c>AcceptLoss</c>. A single error code for both would make the
    /// screen guess which of the two it was looking at.
    /// </remarks>
    public static readonly Error PriceBelowCostNeedsConfirmation = Error.Conflict(
        "Sale.Price.BelowCostNeedsConfirmation",
        "This line trades below what the goods are worth to the shop. Confirm to continue."
    );
}
