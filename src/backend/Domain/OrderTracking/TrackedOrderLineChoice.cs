namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// One value chosen for a piece, in the column it fills and under the web-shop option it was picked in: the "1. CHARM"
/// Nazar and the "2. CHARM" Kalp of one necklace are two rows, so a filter for Kalp finds the piece by either.
/// </summary>
/// <remarks>
/// The tenant's number is the piece's, and the database refuses another (the key to the piece is the pair), so a row
/// can never sit under one tenant and its piece under another.
/// </remarks>
public sealed class TrackedOrderLineChoice : BaseEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int TrackedOrderLineId { get; init; }

    /// <summary>The column of the tenant's order sheet it fills; <see cref="LineField.Ignored"/> for an option no column takes.</summary>
    public LineField Field { get; private set; }

    /// <summary>
    /// The web-shop option it was picked under ("1. CHARM", "Zincir Uzunluğu"), as the web shop names it. Null for a
    /// plating from the tenant's own list, and for a value none of the product's options holds.
    /// </summary>
    public string? Option { get; private set; }

    /// <summary>The value in its one spelling (<see cref="OrderText.Choice"/>).</summary>
    public string Value { get; private set; } = string.Empty;

    /// <summary>Its place on the piece: the order the web shop sent the options in, or the form's.</summary>
    public int Position { get; private set; }

    private TrackedOrderLineChoice() { }

    internal static TrackedOrderLineChoice Of(LineChoice choice, int position) =>
        new()
        {
            Field = choice.Field,
            Option = choice.Option,
            Value = choice.Value,
            Position = position,
        };

    internal void MoveTo(int position) => Position = position;

    /// <summary>Whether this row is the choice: the same column, option and value, each exactly.</summary>
    internal bool Is(LineChoice choice) =>
        Field == choice.Field
        && string.Equals(Option, choice.Option, StringComparison.Ordinal)
        && string.Equals(Value, choice.Value, StringComparison.Ordinal);
}
