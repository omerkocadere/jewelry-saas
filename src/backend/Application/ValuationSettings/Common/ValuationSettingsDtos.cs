using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.ValuationSettings.Common;

/// <summary>The shop's milyem spread on scrap at one purity.</summary>
/// <param name="BuyFineness">
/// What the shop pays on. A jeweler takes 22K in at around 890‰ rather than its 916‰ hallmark, and
/// that gap is the margin on metal.
/// </param>
public sealed record ScrapRateDto(Karat Purity, decimal BuyFineness, decimal SellFineness);

/// <summary>The shop's premium over melt for one minted coin, per side, as a percentage.</summary>
/// <param name="BuyPremiumPercent">Typically negative — a coin is bought under its market price.</param>
public sealed record CoinPremiumDto(
    int GoldCoinId,
    string Code,
    decimal GramWeight,
    decimal BuyPremiumPercent,
    decimal SellPremiumPercent
);

/// <summary>
/// Everything the counter prices metal against, as one editable sheet.
/// </summary>
/// <remarks>
/// Complete, never sparse: every purity and every active coin is returned whether or not the tenant
/// has saved a row for it, with the hallmark and zero standing in. A screen that had to distinguish
/// "not configured" from "configured at the hallmark" would make the jeweler discover a missing row
/// by finding a price they did not expect.
/// </remarks>
public sealed record ValuationSettingsDto(
    IReadOnlyList<ScrapRateDto> ScrapRates,
    IReadOnlyList<CoinPremiumDto> CoinPremiums
);
