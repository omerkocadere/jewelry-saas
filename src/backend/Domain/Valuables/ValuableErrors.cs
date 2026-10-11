namespace KuyumSmart.Domain.Valuables;

/// <summary>Domain errors for valuing cash, coins, scrap and bullion.</summary>
public static class ValuableErrors
{
    /// <summary>
    /// The reference does not describe a valuable — wrong discriminator for its kind, or a purity
    /// from the other metal.
    /// </summary>
    public static Error InvalidReference(string assetKey) =>
        Error.Validation("Valuable.InvalidReference", "'{0}' is not a valid valuable reference.", assetKey);

    /// <summary>
    /// Unbarcoded jewellery was put on a fiş, or a quote was asked for it.
    /// </summary>
    /// <remarks>See <see cref="ValuableKindExtensions.IsOnTheCounter"/> for why the counter does not trade it.</remarks>
    public static readonly Error NotOnTheCounter = Error.Validation(
        "Valuable.NotOnTheCounter",
        "Unbarcoded jewellery is not sold or bought on a fiş. Label the pieces first, or record a stock purchase."
    );

    /// <summary>
    /// Gold other than 24 ayar was put on the giving side of a fiş.
    /// </summary>
    /// <remarks>
    /// Gold is taken in at any karat, but the counter hands out only gram altın
    /// (<see cref="Products.KaratFineness.GramGoldKarat"/>): 22 ayar and 14 ayar leave the shop as finished
    /// pieces, priced on the piece's own card. The till's giving side offers no other tile, so this is the
    /// answer to a request that never saw the till.
    /// </remarks>
    public static readonly Error OnlyGramGoldIsHandedOut = Error.Validation(
        "Valuable.OnlyGramGoldIsHandedOut",
        "Only 24 ayar gram altın is handed out over the counter. Other gold leaves the shop as a finished piece."
    );

    /// <summary>The tender names a coin that is not in the catalog, or one that has been retired.</summary>
    public static Error CoinNotFound(int goldCoinId) =>
        Error.NotFound("Valuable.Coin.NotFound", "Gold coin with ID {0} was not found.", goldCoinId);

    /// <summary>
    /// A negative quantity reached the valuation. Direction is carried by
    /// <see cref="ValuationSide"/> and by the ledger entry, never by the sign of a quantity.
    /// </summary>
    public static readonly Error NegativeQuantity = Error.Validation(
        "Valuable.NegativeQuantity",
        "Quantity cannot be negative. Use the valuation side to express direction."
    );
}
