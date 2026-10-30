using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>One line a board can carry: its key, what it is, and the valuable behind it when it is one.</summary>
/// <param name="CoinCode">The coin's catalog code (<c>CEYREK_YENI</c>) — a TV has no session to look it up with.</param>
/// <param name="Valuable">
/// The valuable the counter trades on this line, or <c>null</c> on the has line, which is a quote and not a
/// valuable (<see cref="TenantPureGoldRate"/>).
/// </param>
public sealed record PriceScreenLine(
    string AssetKey,
    PriceScreenLineKind Kind,
    Karat? Purity,
    SettlementUnit? Currency,
    string? CoinCode,
    ValuableRef? Valuable
)
{
    /// <summary>Has altın, which every Turkish board heads with.</summary>
    public static readonly PriceScreenLine PureGold = new(
        PriceScreenLines.PureGoldKey,
        PriceScreenLineKind.PureGold,
        Purity: null,
        Currency: null,
        CoinCode: null,
        Valuable: null
    );

    public static PriceScreenLine Of(PriceBoardEntry entry) =>
        new(
            entry.Asset.AssetKey,
            PriceScreenLines.KindOf(entry.Asset.Kind),
            entry.Asset.Purity,
            entry.Asset.Currency,
            entry.CoinCode,
            entry.Asset
        );
}

/// <summary>Everything a price board can show: the has line, then every valuable the counter quotes.</summary>
/// <remarks>
/// <para><b>The counter's catalog plus one line.</b> <see cref="PriceBoardCatalog"/> is what the counter's
/// tiles and a board share, so a valuable cannot be quotable on one and missing from the other; the has
/// line is a board's alone, because nothing at the counter is sold as has.</para>
///
/// <para><b>One list for all three readers</b> — the prices a board draws, the checklist the edit dialog
/// offers and the keys the update validator accepts — so a line cannot be offered and then refused, or
/// accepted and then never priced.</para>
///
/// <para><b>A board carries less than the counter trades.</b> Every karat of gold is on the list, because a
/// tenant may want 18 ayar on its wall; <b>Reşat and Hamit are not</b>
/// (<see cref="PriceScreenLines.CoinsOffTheBoard"/>). Which lines a screen shows by default is
/// <see cref="PriceScreenDefaults"/>'s. The counter still takes in whatever the board leaves off.</para>
/// </remarks>
public sealed class PriceScreenCatalog(PriceBoardCatalog catalog)
{
    public async Task<IReadOnlyList<PriceScreenLine>> AllAsync(CancellationToken cancellationToken) =>
        [
            PriceScreenLine.PureGold,
            .. (await catalog.AllAsync(cancellationToken)).Where(CanBeOnABoard).Select(PriceScreenLine.Of),
        ];

    private static bool CanBeOnABoard(PriceBoardEntry entry) =>
        entry.CoinCode is not { } code || !PriceScreenLines.CoinsOffTheBoard.Contains(code);
}
