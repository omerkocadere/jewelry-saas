namespace KuyumSmart.Domain.OrderTracking;

/// <summary>One step in an order's life, for its timeline. Who took it is the row's <see cref="BaseAuditableEntity{T}.CreatedBy"/>.</summary>
/// <remarks>
/// <see cref="Detail"/> is data, not prose: a stage name, a status, a note. The screen words each
/// <see cref="Kind"/> in the reader's language.
/// </remarks>
public sealed class TrackedOrderEvent : BaseAuditableEntity<int>
{
    public const int DetailMaxLength = 500;

    public int TrackedOrderId { get; init; }

    public TrackedOrderEventKind Kind { get; private set; }

    public DateTimeOffset At { get; private set; }

    public string? Detail { get; private set; }

    private TrackedOrderEvent() { }

    internal static TrackedOrderEvent Create(TrackedOrderEventKind kind, string? detail, DateTimeOffset at) =>
        new()
        {
            Kind = kind,
            At = at,
            Detail = Fit(detail),
        };

    /// <summary>Clipped to its column; a blank one is no detail.</summary>
    private static string? Fit(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
            return null;
        return detail.Length > DetailMaxLength ? detail[..DetailMaxLength] : detail;
    }
}
