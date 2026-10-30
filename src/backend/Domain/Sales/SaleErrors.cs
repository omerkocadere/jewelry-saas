using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Sales;

public static class SaleErrors
{
    public static Error NotFound(int id) => Error.NotFound("Sale.Get.NotFound", "Sale document {0} was not found.", id);

    /// <summary>
    /// The document does not settle and names no customer.
    /// </summary>
    /// <remarks>
    /// The one refusal a seller will meet often, and the whole reason veresiye is safe here: a debt
    /// with nobody's name on it cannot be collected, chased, or shown to anyone. Validation rather
    /// than conflict — there is a field to fill in, and the POS screen puts the cursor in it.
    /// </remarks>
    public static readonly Error CounterpartyRequiredForCredit = Error.Validation(
        "Sale.CounterpartyRequiredForCredit",
        "A document that does not settle in full must name a customer."
    );

    /// <summary>Nothing bought and nothing sold. Not a document.</summary>
    public static readonly Error Empty = Error.Validation(
        "Sale.Empty",
        "A document needs at least one item or one tender."
    );

    /// <summary>
    /// The basket mixes kinds a single document cannot settle in — gold with silver, metal with a
    /// fixed-cost piece, or a watch paid for in hurda.
    /// </summary>
    /// <remarks>
    /// <b>A fiş earns one number, in one unit.</b> Has altın and has gümüş are different metals and a
    /// watch's margin is money; adding any two of them produces a figure with no unit at all. The POS
    /// warns before the seller gets here, so this is the backstop for a client that did not — and for
    /// the debt a document leaves, which names a unit of its own.
    /// </remarks>
    public static readonly Error MixedKinds = Error.Validation(
        "Sale.MixedKinds",
        "A document settles in one unit: gold, silver, or a fixed-cost piece's own currency. Split it."
    );

    /// <summary>
    /// A barcoded product is not in a state that can be sold, and the code says which state.
    /// </summary>
    /// <remarks>
    /// <para>Conflict, not not-found: the product exists and the seller is looking at it.</para>
    ///
    /// <para><b>One code per state, because the state is the answer.</b> A single
    /// "not available for sale" covered draft, archived, binned and already-sold alike — four
    /// different one-step fixes behind one sentence that named none of them, so the seller was left
    /// holding the piece with nothing to do. The state was in hand at the refusal and dropped on the
    /// floor; it goes in the code instead, which is what the resource files are keyed on.</para>
    ///
    /// <para>A state with no entry of its own falls back to the developer message below — which
    /// names it too — so a member added to <c>ProductState</c> degrades to English rather than to
    /// silence.</para>
    /// </remarks>
    public static Error ProductNotSellable(string code, ProductState state) =>
        Error.Conflict(
            $"Sale.Product.NotSellable.{state}",
            "Product {0} is not available for sale — {1}.",
            code,
            state
        );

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

    /// <summary>
    /// The residual, turned into fine grams, is less than the ledger can hold
    /// (<see cref="LedgerResidual.IsNothingOnTheLedger"/>).
    /// </summary>
    /// <remarks>
    /// Refused rather than posted as nothing or quietly dropped: the money is still owed, and in the
    /// document's own currency the ledger can say so.
    /// </remarks>
    public static readonly Error ResidualTooSmallForMetal = Error.Validation(
        "Sale.ResidualTooSmallForMetal",
        "The residual is too small to be carried in fine grams. Leave it in the document's own currency."
    );

    /// <summary>The account still has transfers pointing at it, so it is closed rather than removed.</summary>
    public static readonly Error BankAccountInUse = Error.Conflict(
        "BankAccount.InUse",
        "This bank account is used by existing documents and cannot be deleted. Close it instead."
    );

    /// <summary>
    /// A seller went outside the latitude the tenant gave them, and the limit cannot be named.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately carries no figure.</b> Naming the floor would hand back the label times a
    /// percentage — harmless — but naming why it is that floor, or reporting a limit bound by the cost
    /// instead, gives up the one number a seller must not have.
    ///
    /// <para>So this is the silent half of the pair, kept for the case
    /// <see cref="PriceRuling.Limit"/> comes back <c>null</c>: the line the price actually broke was
    /// the cost, or nothing priced the line at all. Where the seller's own line is the binding one,
    /// <see cref="PriceBelowSellerFloor"/> says so instead — the docblock this replaces assumed a
    /// refused seller had "gone past what the POS showed them", which is true right up until the
    /// metal moves between the scan and the fiş and the screen is quoting a floor that has since
    /// risen.</para>
    /// </remarks>
    public static readonly Error PriceOutsideSellerLatitude = Error.Validation(
        "Sale.Price.OutsideSellerLatitude",
        "This price is outside what you may agree to. Ask a manager."
    );

    /// <summary>
    /// A sale line came in under the seller's own floor, which is quoted back at them.
    /// </summary>
    /// <remarks>
    /// <b>Discloses nothing.</b> The figure is <c>label × (1 − latitude)</c> — both of which the counter
    /// already has, and which <c>SellerLimits</c> computes client-side to print the same number. What
    /// it adds is the <i>current</i> one: the tenant's floor tracks the metal, so a piece scanned before
    /// a rate tick is quoted against a floor that has since moved, and the seller was reading a
    /// snapshot. Without the figure they retype until something sticks, with a customer waiting.
    /// </remarks>
    /// <param name="currency">The document's own money — the figure means nothing without it.</param>
    public static Error PriceBelowSellerFloor(decimal floor, string currency) =>
        Error.Validation(
            "Sale.Price.BelowSellerFloor",
            "The least you may take on this line is {0:N2} {1}.",
            floor,
            currency
        );

    /// <summary>A purchase line came in over the seller's own ceiling, which is quoted back at them.</summary>
    /// <remarks>The buying mirror of <see cref="PriceBelowSellerFloor"/>, and safe for the same reason.</remarks>
    public static Error PriceAboveSellerCeiling(decimal ceiling, string currency) =>
        Error.Validation(
            "Sale.Price.AboveSellerCeiling",
            "The most you may pay on this line is {0:N2} {1}.",
            ceiling,
            currency
        );

    /// <summary>A barcoded piece with no label came in at nothing.</summary>
    /// <remarks>
    /// With no rate to price it by, a piece has no label and no cost to judge a price against, so the
    /// policy lets any price stand — a ₺0,00 one included, which is no agreement at all, only a box nobody
    /// typed in. Refused for every role: the till never sends it (<c>ProductLineDialog</c> opens on an empty
    /// box), so a zero here is a script or a mistake. A labelled piece an owner gives away may still go
    /// for nothing.
    /// </remarks>
    public static Error UnlabelledPieceAtZero(string? productCode) =>
        Error.Validation(
            "Sale.Price.UnlabelledPieceAtZero",
            "{0} has no label price, so it cannot go on the fiş for nothing. Type the price agreed.",
            productCode ?? "?"
        );

    /// <summary>The tenant would lose on these lines, and nobody has said they mean it.</summary>
    /// <remarks>
    /// <para>Distinct from <see cref="PriceOutsideSellerLatitude"/> because the client does something
    /// different with it: staff never see it — the latitude refuses them first — and an owner is asked
    /// a question and may resend with <c>AcceptLoss</c>. A single error code for both would make the
    /// screen guess which of the two it was looking at.</para>
    ///
    /// <para><b>Every losing line, and the figures behind each.</b> "Bir satır zararına" is a sentence
    /// nobody can act on: an owner overruling it has to know which line and by how much, and a basket
    /// refused one line at a time would ask the same question again on the next attempt. The lines ride
    /// in <see cref="Error.Extensions"/> rather than in the sentence — see <see cref="LineLoss"/> for
    /// why the numbers travel as numbers.</para>
    /// </remarks>
    public static Error PriceBelowCostNeedsConfirmation(IReadOnlyList<LineLoss> losses) =>
        Error.Conflict(
            "Sale.Price.BelowCostNeedsConfirmation",
            "This fiş has {0} line(s) trading below what the goods are worth to the tenant. Confirm to continue.",
            losses.Count
        ) with
        {
            Extensions = new Dictionary<string, object?> { ["losses"] = losses },
        };
}

/// <summary>Which basket a losing line sits in — the client finds the row by its own index.</summary>
/// <remarks>
/// The two sides read in opposite directions and must be worded so: an <see cref="Item"/> went out
/// under what it cost, a <see cref="Tender"/> came in over the metal inside it. One word for both —
/// "below cost" — is wrong on the buying half, which is how a jeweler paying over melt for hurda came
/// to be told the piece was under its cost.
/// </remarks>
public enum SaleLineSide
{
    /// <summary>Something the tenant handed over.</summary>
    Item = 0,

    /// <summary>Something the tenant took in.</summary>
    Tender = 1,
}

/// <summary>One line the tenant loses on: where it sits, what was agreed, and the line it crossed.</summary>
/// <remarks>
/// <para><b>An index, not a label.</b> The server knows this line as a karat and a quantity; the
/// counter knows it as "YZK-00007 · HAS karlılık testi" or "0,44 gr 24K Hurda Altın", named by
/// <c>ValuableNamer</c> and the i18n catalogue in the viewer's own language. Rebuilding that name
/// server-side would be a second namer to keep in step with the first, and it would drift the first
/// time a coin was renamed. The client sent these lines in order, so the index is all it needs to
/// point back at the row already on its screen.</para>
///
/// <para><b>Only an owner ever receives one</b> — <c>SalePolicy</c> reaches
/// <see cref="PriceVerdict.NeedsConfirmation"/> under <c>isOwner</c> alone — which is what makes
/// <see cref="Crossed"/> safe to send. See <see cref="PriceRuling.Crossed"/>.</para>
/// </remarks>
/// <param name="Agreed">What the counter settled on, in the document's money.</param>
/// <param name="Crossed">The cost of a piece going out, or the metal inside something coming in.</param>
public sealed record LineLoss(SaleLineSide Side, int Index, decimal Agreed, decimal Crossed);
