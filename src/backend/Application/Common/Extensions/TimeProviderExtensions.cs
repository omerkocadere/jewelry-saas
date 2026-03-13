namespace KuyumSmart.Application.Common.Extensions;

/// <summary>
/// Extension methods for <see cref="TimeProvider"/>.
/// </summary>
public static class TimeProviderExtensions
{
    /// <summary>
    /// Returns today's UTC date as <see cref="DateOnly"/>.
    /// Equivalent to <c>DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)</c>.
    /// </summary>
    public static DateOnly GetUtcToday(this TimeProvider timeProvider) =>
        DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
}
