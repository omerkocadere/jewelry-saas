namespace KuyumSmart.Domain.Sales;

/// <summary>
/// The fiş number a customer is handed.
/// </summary>
/// <remarks>
/// <para>A receipt number, not an id: it goes on paper, gets read aloud on the phone and is searched
/// for a year later. It carries the year and resets with it, because "fiş 1" is a thing a tenant says
/// every January and a single ever-growing counter is not findable that way.</para>
///
/// <para>The padding widens rather than wrapping past 99.999 — a truncated number would collide with
/// one already in a customer's hand.</para>
/// </remarks>
public static class SaleDocumentNumber
{
    /// <summary>Longest string <see cref="For"/> can produce for a plausible year and sequence.</summary>
    public const int MaxLength = 20;

    public static string For(int year, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sequence);

        return $"{year:D4}-{sequence:D5}";
    }
}
