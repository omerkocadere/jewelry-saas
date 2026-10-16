namespace KuyumSmart.Domain.OrderTracking;

/// <summary>The shop called the customer about the order: when, what was said, and when to call again.</summary>
/// <remarks>Who called is the row's <see cref="BaseAuditableEntity{T}.CreatedBy"/>.</remarks>
public sealed class TrackedOrderCall : BaseAuditableEntity<int>
{
    public const int NoteMaxLength = 1000;

    public int TrackedOrderId { get; private set; }

    public DateTimeOffset CalledAt { get; private set; }

    public string? Note { get; private set; }

    public DateOnly? CallBackOn { get; private set; }

    private TrackedOrderCall() { }

    internal static TrackedOrderCall Create(DateTimeOffset calledAt, string? note, DateOnly? callBackOn) =>
        new()
        {
            CalledAt = calledAt,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CallBackOn = callBackOn,
        };
}
