using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.ValuationSettings.Common;

/// <summary>The shop's milyem spread on scrap at one gold karat.</summary>
/// <param name="BuyFineness">
/// What the shop pays on. A jeweler takes 22K in at around 890‰ rather than its 916‰ hallmark, and
/// that gap is the margin on metal.
/// </param>
public sealed record ScrapRateDto(Karat Purity, decimal BuyFineness, decimal SellFineness);

/// <summary>
/// The shop's margin over the market quote for one minted coin, per side, as a percentage.
/// </summary>
/// <param name="BuyMarginPercent">How far under the provider's bid the shop buys. Non-negative.</param>
/// <param name="SellMarginPercent">How far over the provider's ask the shop sells. Non-negative.</param>
/// <param name="IsQuoted">
/// Whether any provider quotes this coin at all. False for reşat and hamit — no margin the shop sets
/// will ever apply to them, because there is no quote to apply it to, and the screen has to say so
/// rather than show two live-looking fields.
/// </param>
public sealed record CoinMarginDto(
    int GoldCoinId,
    string Code,
    decimal GramWeight,
    decimal BuyMarginPercent,
    decimal SellMarginPercent,
    bool IsQuoted
);

/// <summary>
/// Everything the counter prices metal against, as one editable sheet.
/// </summary>
/// <remarks>
/// Complete, never sparse: every gold karat and every active coin is returned whether or not the
/// tenant has saved a row for it, with the hallmark and zero standing in. A screen that had to
/// distinguish "not configured" from "configured at the hallmark" would make the jeweler discover a
/// missing row by finding a price they did not expect.
/// </remarks>
public sealed record ValuationSettingsDto(
    IReadOnlyList<ScrapRateDto> ScrapRates,
    IReadOnlyList<CoinMarginDto> CoinMargins
);
