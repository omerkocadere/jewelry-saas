namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// The judgement on one provider's newest reading: whether it may be priced against, and how far it
/// sits from what that provider was quoting a moment ago.
/// </summary>
/// <param name="Status">Whether the reading is usable.</param>
/// <param name="DeviationPercent">
/// Distance from the baseline, as a percentage, or <see langword="null"/> when there was nothing to
/// compare against. Reported even when the reading passes, because a figure creeping toward the
/// threshold is the only warning a feed gives before it breaks.
/// </param>
public readonly record struct RateVerdict(ProviderStatus Status, decimal? DeviationPercent)
{
    /// <summary>The reading may be used to price a trade.</summary>
    public bool IsUsable => Status == ProviderStatus.Valid;

    /// <summary>Nothing recent enough was read for this provider.</summary>
    public static readonly RateVerdict Missing = new(ProviderStatus.Missing, null);

    /// <summary>
    /// Judges <paramref name="rate"/> against <paramref name="baseline"/>.
    /// </summary>
    /// <param name="rate">
    /// The provider's newest reading, or <see langword="null"/> when it had none inside the freshness
    /// window. Age is not re-checked here: a reading only reaches this method by surviving that
    /// window, and re-testing the clock against a cached snapshot reports a provider as silent while
    /// its newer row already sits in the database.
    /// </param>
    /// <param name="baseline">
    /// What this provider was quoting just before, from <see cref="RateBaseline"/>.
    /// <see langword="null"/> skips the comparison rather than failing it.
    /// </param>
    /// <param name="maxDeviationPercent">Tolerance before a reading is called anomalous.</param>
    public static RateVerdict For(ExchangeRate? rate, decimal? baseline, int maxDeviationPercent)
    {
        if (rate is null)
            return Missing;

        // Both legs, not just the one this caller happens to read. Metals price off the bid and fiat
        // conversions off the ask, so a feed that zeroes either leg while leaving the other plausible
        // would pass whichever check the caller ran and corrupt the other.
        if (rate.BuyingPrice <= 0 || rate.SellingPrice <= 0)
            return new RateVerdict(ProviderStatus.Anomalous, null);

        if (baseline is not { } reference || reference <= 0)
            return new RateVerdict(ProviderStatus.Valid, null);

        var deviation = Deviation(rate.BuyingPrice, reference);

        return new RateVerdict(
            deviation > maxDeviationPercent ? ProviderStatus.Anomalous : ProviderStatus.Valid,
            deviation
        );
    }

    /// <summary>How far <paramref name="price"/> sits from <paramref name="baseline"/>, in percent.</summary>
    /// <remarks>
    /// One decimal place: this figure is read by a person deciding whether to trust a feed, and the
    /// digits past the first are noise at the 5% scale the threshold works on.
    /// </remarks>
    public static decimal Deviation(decimal price, decimal baseline) =>
        Math.Round(Math.Abs(price - baseline) / baseline * 100, 1);
}
