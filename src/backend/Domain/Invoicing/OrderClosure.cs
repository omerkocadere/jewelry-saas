namespace KuyumSmart.Domain.Invoicing;

/// <summary>What the sales channel says became of an order after it was paid — read off the order, never typed in.</summary>
/// <remarks>
/// An order invoice already issued does not follow its order: the channel cancelling or refunding all or part of it
/// leaves a real invoice standing at GİB that the owner has to answer for (a credit note, or nothing). The system only
/// says so; it never touches the invoice.
/// </remarks>
public enum OrderClosure
{
    /// <summary>Every line was cancelled.</summary>
    Cancelled = 1,

    /// <summary>Some lines were cancelled, others stand.</summary>
    PartiallyCancelled = 2,

    /// <summary>Every line was refunded.</summary>
    Refunded = 3,

    /// <summary>Some lines were refunded, others stand.</summary>
    PartiallyRefunded = 4,
}

public static class OrderClosures
{
    /// <summary>
    /// The closures that take the whole order — a list rather than a method so a query can ask it of the column
    /// (<c>Full.Contains(i.ChannelClosure.Value)</c>); EF cannot translate <see cref="IsFull"/>.
    /// </summary>
    public static IReadOnlyList<OrderClosure> Full { get; } = [OrderClosure.Cancelled, OrderClosure.Refunded];

    /// <summary>The whole order is gone — cancelled or refunded — rather than some of its lines.</summary>
    public static bool IsFull(this OrderClosure closure) => Full.Contains(closure);
}
