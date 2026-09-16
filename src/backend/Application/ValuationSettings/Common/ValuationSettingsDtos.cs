using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.ValuationSettings.Common;

/// <summary>The shop's three milyem figures for scrap at one gold karat.</summary>
/// <param name="BuyFineness">
/// What the shop pays on. A jeweler takes 22K in at around 890‰ rather than its 916‰ hallmark, and
/// that gap is the margin on metal.
/// </param>
/// <param name="PureFineness">
/// What the shop <i>counts</i> a gram as — the has milyemi. A fiş earns the has difference between what
/// crossed the counter each way, so this figure decides the profit while the two above only decide the
/// money. Buying under it books the margin the moment the chain arrives.
/// </param>
public sealed record ScrapRateDto(
    Karat Purity,
    decimal BuyFineness,
    decimal SellFineness,
    decimal PureFineness
);

/// <summary>
/// Everything the counter prices scrap against, as one editable sheet.
/// </summary>
/// <remarks>
/// Complete, never sparse: every gold karat is returned whether or not the tenant has saved a row for
/// it, with the hallmark standing in on all three figures. A screen that had to distinguish "not
/// configured" from "configured at the hallmark" would make the jeweler discover a missing row by
/// finding a price they did not expect.
/// </remarks>
public sealed record ValuationSettingsDto(IReadOnlyList<ScrapRateDto> ScrapRates);
