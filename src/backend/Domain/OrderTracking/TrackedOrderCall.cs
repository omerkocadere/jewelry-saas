namespace KuyumSmart.Domain.OrderTracking;

/// <summary>The tenant called the customer about the order: when, and what was said.</summary>
/// <remarks>
/// Who called is the row's <see cref="BaseAuditableEntity{T}.CreatedBy"/>. A log, never a plan: the day to call again is
/// the order's own (<see cref="TrackedOrder.CallBackOn"/>), and its changes are steps of the order's timeline.
/// </remarks>
public sealed class TrackedOrderCall : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NoteMaxLength = 1000;

    /// <summary>The tenant of the order it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

    public int TrackedOrderId { get; init; }

    public DateTimeOffset CalledAt { get; private set; }

    public string? Note { get; private set; }

    private TrackedOrderCall() { }

    internal static TrackedOrderCall Create(DateTimeOffset calledAt, string? note) =>
        new() { CalledAt = calledAt, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim() };
}
