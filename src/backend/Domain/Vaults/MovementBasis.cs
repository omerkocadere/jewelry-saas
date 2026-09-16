using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// How a movement is to be valued in fine gold — said by the caller that knows, resolved by
/// <c>VaultPosting</c>.
/// </summary>
/// <remarks>
/// <para>Three cases, and the type exists so that no fourth is possible by accident. A bare nullable
/// rate could not tell them apart: <c>null</c> meant both "look it up" and "the original had none",
/// and the second silently became the first — stamping today's rate onto the reversal of a movement
/// that never had one.</para>
///
/// <list type="bullet">
/// <item><see cref="Market"/> — happening now. Today's has gram rate, and what the drawer paid is
/// what it cost.</item>
///
/// <item><see cref="AtStandard"/> — happening now, but the shop's <b>own</b> valuation is the cost
/// basis rather than the money that changed hands. Scrap taken under its milyem is the case: the fiş
/// has already counted it at the shop's own milyem against the money paid, so carrying the paid figure into
/// the drawer would book it a second time when the metal leaves. 10.000 ₺ paid against a 10.374 ₺
/// book value enters the drawer at 10.374 — the 374 is already earned, and what is left to earn is
/// the refining margin.</item>
///
/// <item><see cref="CarriedFrom"/> — undoing something that happened earlier, under the seal it
/// happened under. Today's rate would invent an exchange gain on a transaction that, once cancelled,
/// never took a position at all.</item>
/// </list>
/// </remarks>
public readonly record struct MovementBasis
{
    /// <summary>Today's rate; the movement's own <c>Amount</c> is what it cost.</summary>
    public static MovementBasis Market => new();

    /// <summary>
    /// Today's rate, with <paramref name="standardAmount"/> as the cost basis instead of what was paid.
    /// </summary>
    /// <param name="standardAmount">
    /// The shop's own value for the line, in the movement's own currency. <c>null</c> falls back to
    /// what was paid — a quote the valuation service could not produce is not a reason to guess one.
    /// </param>
    public static MovementBasis AtStandard(decimal? standardAmount) => new() { StandardAmount = standardAmount };

    /// <summary>The seal <paramref name="original"/> carries, for the reversal that undoes it.</summary>
    /// <remarks>
    /// Copies the figures rather than re-deriving them: the original stores the result, and the
    /// standard amount that produced it is on the document, not on the movement. Copying also carries
    /// an <i>absent</i> seal correctly — reversing an unstamped movement leaves the reversal unstamped,
    /// which is the honest outcome.
    /// </remarks>
    public static MovementBasis CarriedFrom(VaultMovement original) =>
        new()
        {
            Carried = new MovementSeal(
                original.PureGoldRate,
                original.CostBasisPureGold,
                original.RealizedProfitPureGold is { } earned ? -earned : null,
                original.PureGoldRateSource
            ),
        };

    /// <summary>The shop's own value for the line, when it has one and it differs from what was paid.</summary>
    public decimal? StandardAmount { get; private init; }

    /// <summary>An earlier movement's seal, to be applied verbatim. <c>null</c> for everything current.</summary>
    /// <remarks>
    /// Verbatim is enforced by going through <c>VaultMovement.Restamp</c> rather than
    /// <c>VaultMovement.Stamp</c>, which falls back to what was paid whenever a basis is absent.
    /// That fallback is right for a figure being worked out and wrong for one being copied: an
    /// absent basis on the original means the original moved the position by nothing reportable, and
    /// the undo has to move it back by the same nothing.
    /// </remarks>
    public MovementSeal? Carried { get; private init; }
}

/// <summary>
/// The two fine-gold figures a movement carries once sealed: the rate it moved at, and what it cost.
/// </summary>
/// <param name="PureGoldRate">
/// The has gram rate in the movement's own <c>ValuationCurrency</c>, or <c>null</c> when there was
/// nothing to value it with.
/// </param>
/// <param name="CostBasisPureGold">
/// What the drawer gave up for this, in grams of fine gold — the figure a position measures against.
/// Coming in it is what the valuable cost; going out it is what was relieved from the average, which
/// only <c>VaultPositionMath.Apply</c> can say and so reaches the movement through
/// <c>VaultMovement.Relieve</c> rather than through this seal.
/// </param>
/// <param name="RealizedProfitPureGold">
/// What the movement earned. <b>Carried only by <see cref="MovementBasis.CarriedFrom"/>, negated
/// there, and read only by <c>VaultMovement.Restamp</c>.</b> A current movement works its own out;
/// an undoing one must book the exact negative of what it undoes, or a cancelled fiş leaves a profit
/// behind it that no sale ever made.
/// </param>
/// <param name="RateSource">
/// Where <paramref name="PureGoldRate"/> came from. Meaningless without a rate — and with no rate
/// <c>Stamp</c> writes nothing at all.
/// </param>
public readonly record struct MovementSeal(
    decimal? PureGoldRate,
    decimal? CostBasisPureGold,
    decimal? RealizedProfitPureGold = null,
    PureGoldRateSource? RateSource = null
);
