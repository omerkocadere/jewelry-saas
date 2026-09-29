namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>The rate table's newest row as this process last saw it, and a way to wait for a newer one.</summary>
/// <remarks>
/// Held in this process's memory, like the pairing codes and the SSE buses: a second server keeps its own.
/// </remarks>
public interface IRateFeed
{
    /// <summary>The largest <c>ExchangeRates.Id</c> seen so far; 0 before the first read.</summary>
    long Version { get; }

    /// <summary>Completes the next time <see cref="Version"/> moves forward.</summary>
    Task ChangedAsync(CancellationToken cancellationToken);
}
