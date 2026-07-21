namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Where the next paid period would begin under fair billing: the <see cref="Date"/> it starts on and
/// whether that is a fresh start (grace expired, the gap is forgiven) rather than a seamless
/// continuation from the last valid period.
/// </summary>
public readonly record struct NextPeriodStart(DateOnly Date, bool IsFreshStart);
