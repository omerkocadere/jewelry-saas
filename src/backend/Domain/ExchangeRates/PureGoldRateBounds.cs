namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// What a has gram rate typed in by hand is allowed to be.
/// </summary>
/// <remarks>
/// <para><b>The one figure at the counter that nothing downstream can check.</b> A rate typed while
/// the feed is silent seals <c>VaultMovement.CostBasisPureGold</c>, decides every profit column on
/// the fiş, and converts a residual into a metal debt the customer owes. None of it is rewritten
/// afterwards, and there is no second source to disagree with it — which is exactly why the client's
/// ±10% deviation notice is a <i>warning</i>: a real rate can move, and a shop with a customer at the
/// counter must be able to go ahead.</para>
///
/// <para><b>So this refuses only what no rate could be.</b> Not a second opinion on the market — a
/// bound wide enough that every genuine figure passes and a slipped digit does not. Gold has never
/// quadrupled or quartered inside the minutes a feed is down; typing <c>1</c> for <c>7.000</c>, or
/// <c>70.000</c> for <c>7.000</c>, is not a market view. A ₺60.000 fiş settled in has at a rate of
/// <c>1</c> posts a sixty-thousand-gram debt to a cari, and the server took it.</para>
///
/// <para><b>No last known rate means no opinion.</b> A currency the feed has never quoted has nothing
/// to be far from, and inventing a band for it would refuse the one case a typed rate exists for.</para>
/// </remarks>
public static class PureGoldRateBounds
{
    /// <summary>
    /// How many times the last known rate a typed one may be, in either direction.
    /// </summary>
    /// <remarks>
    /// Four, and deliberately absurd: this is a digit-slip guard, not a market band. Every error this
    /// catches is off by a factor of ten or more; every figure it lets through is one a person could
    /// defend. Tightening it would start refusing rates that are merely surprising, which is the
    /// counter's judgement to make and the client's warning to prompt.
    /// </remarks>
    public const decimal MaxFactorFromLastKnown = 4m;

    /// <summary>
    /// Whether <paramref name="entered"/> could be a has gram rate, given the newest one on record.
    /// </summary>
    /// <param name="lastKnown">
    /// The newest reading for this currency at any age — <c>IExchangeRateService.GetLastKnownMetalGramRateAsync</c>,
    /// the same figure the counter is shown beside the field. <c>null</c>, zero or negative all mean
    /// there is nothing to compare against, and this then says yes.
    /// </param>
    public static bool IsPlausible(decimal entered, decimal? lastKnown)
    {
        if (lastKnown is not { } known || known <= 0m)
            return true;

        return entered >= known / MaxFactorFromLastKnown && entered <= known * MaxFactorFromLastKnown;
    }
}
