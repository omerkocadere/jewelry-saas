namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>Orders placed in [<see cref="From"/>, <see cref="To"/>) — the instants a span of the shop's days opens and closes at.</summary>
public sealed record IkasOrderPeriod(DateTimeOffset From, DateTimeOffset To);
