namespace KuyumSmart.Application.Valuables.Common;

/// <summary>
/// One minted coin's three has multipliers, in has grams per piece.
/// </summary>
/// <param name="Code">
/// The stable identifier the display name is looked up from, client-side, as <c>goldCoin.{Code}</c> —
/// the same convention <c>GoldCoinDto</c> follows, and for the same reason: these are proper nouns in
/// every language.
/// </param>
/// <param name="PureGoldGrams">
/// Has çarpanı — what the shop counts one piece as. Decides a fiş's profit, and nothing else.
/// </param>
/// <param name="BuyPureGoldGrams">
/// Alış çarpanı. The buying price of one piece is this many grams at the day's has altın rate.
/// </param>
/// <param name="SellPureGoldGrams">Satış çarpanı, the same way round.</param>
public sealed record CoinRateDto(
    int GoldCoinId,
    string Code,
    decimal PureGoldGrams,
    decimal BuyPureGoldGrams,
    decimal SellPureGoldGrams
);
