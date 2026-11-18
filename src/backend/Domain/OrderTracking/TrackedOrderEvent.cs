namespace KuyumSmart.Domain.OrderTracking;

/// <summary>One step in an order's life, for its timeline. Who took it is the row's <see cref="BaseAuditableEntity{T}.CreatedBy"/>.</summary>
/// <remarks>
/// <see cref="Detail"/> is data, not prose: a stage name, a status, a note. The screen words each
/// <see cref="Kind"/> in the reader's language.
/// </remarks>
public sealed class TrackedOrderEvent : BaseAuditableEntity<int>, ITenantEntity
{
    public const int DetailMaxLength = 500;

    /// <summary>The tenant of the order it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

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
            Detail = OrderText.Clean(detail, DetailMaxLength),
        };
}
