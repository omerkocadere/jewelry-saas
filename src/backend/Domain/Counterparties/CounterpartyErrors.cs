namespace KuyumSmart.Domain.Counterparties;

public static class CounterpartyErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("Counterparty.Get.NotFound", "Counterparty with ID {0} was not found.", id);

    /// <summary>
    /// The phone number is how a counter finds a returning customer, so two cards sharing one make
    /// the search useless and split the account history in half.
    /// </summary>
    public static Error PhoneAlreadyExists(string phoneNumber) =>
        Error.Conflict(
            "Counterparty.PhoneAlreadyExists",
            "A counterparty with this phone number already exists.",
            phoneNumber
        );

    /// <summary>
    /// The validator rejects an undiallable number first; this is the guard for a caller that
    /// reached the handler without one. Not a "wrong format" — libphonenumber accepts any country's,
    /// so failing it means the digits are a real number nowhere.
    /// </summary>
    public static readonly Error PhoneInvalid = Error.Validation(
        "Counterparty.PhoneInvalid",
        "That is not a phone number. A number from outside Turkey needs its + country code."
    );

    /// <summary>
    /// Deleting a customer who still owes money — or is owed it — would erase the debt with no
    /// record. Settle the account first.
    /// </summary>
    public static readonly Error HasOpenBalance = Error.Conflict(
        "Counterparty.Delete.HasOpenBalance",
        "This counterparty's current account is not settled. Clear the balance before deleting."
    );

    /// <summary>
    /// A customer whose identity was taken is kept: the identification records stay eight years and are shown on request
    /// (Tedbirler md. 46), and the card is the only way into them. So the card cannot be deleted, nor turned into a
    /// supplier's, which has no such tab.
    /// </summary>
    public static readonly Error HasIdentification = Error.Conflict(
        "Counterparty.HasIdentification",
        "This customer's identification records must be kept, so the card cannot be deleted or turned into a supplier."
    );

    /// <summary>
    /// A seller tried to make a card a supplier's, or to change a card's role at all.
    /// </summary>
    /// <remarks>
    /// A supplier's card is read only by those who may see what the tenant paid
    /// (<c>ICurrentUser.CanSeeProductCost</c>), so the role is theirs to set: a seller who could set it
    /// would be filing cards out of their own sight, or pulling a workshop's statement into it.
    /// </remarks>
    public static readonly Error RoleIsSupervised = Error.Forbidden(
        "Counterparty.Role.Supervised",
        "Only the owner or a stock officer may mark a card as a wholesaler or a workshop."
    );

    /// <summary>
    /// A card goods were bought from cannot be turned back into a customer's.
    /// </summary>
    /// <remarks>
    /// Its statement lists what each delivery owed — the labour of the goods on the shelf — and a
    /// customer's statement is read at the counter. Relabelling the card would publish it.
    /// </remarks>
    public static readonly Error RoleLockedByPurchases = Error.Conflict(
        "Counterparty.Role.LockedByPurchases",
        "Goods have been bought from this card, so it cannot be turned into a customer."
    );

    public static Error TagNotFound(int id) =>
        Error.NotFound("Counterparty.Tag.NotFound", "Tag with ID {0} was not found.", id);

    public static Error TagNameAlreadyExists(string name) =>
        Error.Conflict("Counterparty.Tag.NameAlreadyExists", "A tag named '{0}' already exists.", name);

    /// <summary>
    /// Silently stripping a label off two hundred cards is not something a tenant can undo, and the
    /// chip editor can take it off them first.
    /// </summary>
    /// <remarks>
    /// Names the label and counts the cards, the way the row it was refused from does: a refusal that
    /// says only "at least one" leaves the reader to guess which label and how much work is left.
    /// </remarks>
    public static Error TagInUse(string name, int cardCount) =>
        Error.Conflict(
            "Counterparty.Tag.InUse",
            "The tag '{0}' cannot be deleted yet. Cards still carrying it: {1}. Remove it from them first.",
            name,
            cardCount
        );

    public static Error NoteNotFound(int id) =>
        Error.NotFound("Counterparty.Note.NotFound", "Note with ID {0} was not found.", id);
}
