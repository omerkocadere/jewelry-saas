namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// A value chosen for a piece: the column it fills, the web-shop option it was picked under ("1. CHARM", none for a
/// plating from the tenant's own list), and the value. An option no column takes is <see cref="LineField.Ignored"/>,
/// kept as it came.
/// </summary>
public sealed record LineChoice(LineField Field, string? Option, string Value)
{
    /// <summary>
    /// The choice as a piece stores it, the value in its one spelling (<see cref="OrderText.Choice"/>); a blank one is
    /// none. The option is the web shop's name for it, kept exactly: the tenant's mappings are matched to it as sent.
    /// </summary>
    public LineChoice? Spelt()
    {
        if (OrderText.Choice(Value, TrackedOrderLine.AttributeMaxLength) is not { } value)
            return null;
        var option = string.IsNullOrWhiteSpace(Option)
            ? null
            : OrderText.Fit(Option, TrackedOrderLine.AttributeMaxLength);
        return new LineChoice(Field, option, value);
    }
}

/// <summary>What a piece is to be made as — the columns of the tenant's order sheet.</summary>
/// <param name="Personalization">The letters or names to write on it, as the customer gave them.</param>
/// <param name="Choices">
/// Every value chosen for it, in the order they were picked: two charms are two figures, each under its own option.
/// </param>
public sealed record LineAttributes(string? Personalization = null, IReadOnlyList<LineChoice>? Choices = null);

/// <summary>A line as it arrives — typed in the panel, or read from the web shop.</summary>
public sealed record OrderLineDraft(
    int? CatalogProductId,
    string? ExternalProductId,
    string ProductName,
    string? ImageId,
    int Quantity,
    decimal UnitPrice,
    LineAttributes Attributes,
    bool FontByImage = false,
    string? ExternalLineId = null
);

/// <summary>One piece of an order: which product, how many, and what to write on it.</summary>
/// <remarks>
/// <para><b>The product is a snapshot.</b> Name and picture are copied from the catalogue, so an order from March still
/// reads as it was taken after the product is renamed in the web shop. The link to the catalogue
/// (<see cref="CatalogProductId"/>) is kept for what the tenant decides about a product — its kind, groups, and whether
/// it is picked from stock or drawn — so reclassifying a product reclassifies its open orders too.</para>
/// <para><b>Production is per line.</b> An order of two pieces can have one ready and one still at the workshop; the
/// tenant marks the ready one so it is not made twice.</para>
/// <para><b>Its choices are rows</b> (<see cref="Choices"/>), one per value, so a piece holds two charms as two
/// figures and the list's filters find a value by an index. A save changes only the rows that differ: the sync re-reads
/// every order ikas lists, and an unchanged piece writes nothing.</para>
/// </remarks>
public sealed class TrackedOrderLine : BaseEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 300;
    public const int AttributeMaxLength = 200;
    public const int PersonalizationMaxLength = 500;
    public const int SearchKeyMaxLength = PersonalizationMaxLength;

    /// <summary>
    /// The most letter charms a piece's writing holds: each is a part of its own, with a separator before the next, so
    /// at most every other character.
    /// </summary>
    public const int LetterKeyMaxLength = (PersonalizationMaxLength + 1) / 2;

    /// <summary>The order's tenant: taken from the order on the save, and held by the database to it.</summary>
    public int TenantId { get; set; }

    public int TrackedOrderId { get; init; }

    public int? CatalogProductId { get; private set; }

    public string? ExternalProductId { get; private set; }

    public string? ExternalLineId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    /// <summary>The web shop's image id for the product's main picture.</summary>
    public string? ImageId { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public string? Personalization { get; private set; }

    /// <summary>Every value chosen for the piece, one row each (<see cref="LineAttributes.Choices"/>).</summary>
    public List<TrackedOrderLineChoice> Choices { get; private set; } = [];

    /// <summary>"Görsele göre punta": the letters are to be cut at the size the customer's picture shows.</summary>
    public bool FontByImage { get; private set; }

    public int? ProductionStageId { get; private set; }

    /// <summary>When the piece entered its stage — "P18" is the punta of the 18th. Null with no stage.</summary>
    public DateTimeOffset? StageSetAt { get; private set; }

    /// <summary>
    /// The name of the stage the piece stood on when the tenant deleted it — written by the delete, cleared by
    /// <see cref="SetStage"/>, null while the stage exists (its name is read live then and follows a rename).
    /// </summary>
    public string? RetiredStageName { get; private set; }

    /// <summary>
    /// What is written on the piece, folded for the search (<see cref="OrderSearchText"/>) — kept on the line, so a
    /// search narrowed to a kind or a product looks at that piece's letters and not at another piece of the order.
    /// </summary>
    public string SearchKey { get; private set; } = string.Empty;

    /// <summary>
    /// The letter charms written on the piece, folded and sorted (<see cref="OrderSearchText.LetterKeyOf"/>):
    /// "İ+R+E+M+SONSUZ" → "eimr"; empty when it holds none. The list's "Harflerle" finds a piece by it, the letters in any
    /// order.
    /// </summary>
    public string LetterKey { get; private set; } = string.Empty;

    public decimal LineTotal => Quantity * UnitPrice;

    private TrackedOrderLine() { }

    internal static TrackedOrderLine From(OrderLineDraft draft)
    {
        var line = new TrackedOrderLine();
        line.Apply(draft);
        return line;
    }

    /// <summary>Takes the draft's product and attributes. The production stage is the tenant's and stays.</summary>
    internal void Apply(OrderLineDraft draft)
    {
        CatalogProductId = draft.CatalogProductId;
        ExternalProductId = draft.ExternalProductId;
        ExternalLineId = draft.ExternalLineId;
        ProductName = OrderText.Clean(draft.ProductName, NameMaxLength) ?? string.Empty;
        ImageId = draft.ImageId;
        Quantity = draft.Quantity;
        UnitPrice = draft.UnitPrice;
        Personalization = OrderText.Clean(draft.Attributes.Personalization, PersonalizationMaxLength);
        TakeChoices(draft.Attributes.Choices ?? []);
        FontByImage = draft.FontByImage;
        SearchKey = OrderSearchText.Compact(Personalization);
        LetterKey = OrderSearchText.LetterKeyOf(Personalization);
    }

    /// <summary>
    /// The piece's choices made the draft's, each in its one spelling; a blank one is none. A row the piece holds and the
    /// draft still has stays, moved to its new place if it moved; the others go, and the new ones are added.
    /// </summary>
    private void TakeChoices(IReadOnlyList<LineChoice> choices)
    {
        var wanted = choices.Select(c => c.Spelt()).OfType<LineChoice>().ToList();

        // Never cleared and added again: only the difference is written. The sync re-reads every web order each turn,
        // and the re-read of an unchanged one must write nothing (ApplyingTheSameChoices_ChangesNoRow).
        var held = new List<TrackedOrderLineChoice>(Choices);
        for (var position = 0; position < wanted.Count; position++)
        {
            var choice = wanted[position];
            var kept = held.Find(h => h.Is(choice));
            if (kept is null)
            {
                Choices.Add(TrackedOrderLineChoice.Of(choice, position));
                continue;
            }
            held.Remove(kept);
            kept.MoveTo(position);
        }

        foreach (var gone in held)
            Choices.Remove(gone);
    }

    /// <summary>Whether the piece holds this choice, spelt as it stores it (<see cref="LineChoice.Spelt"/>).</summary>
    public bool HasChoice(LineChoice choice) => Choices.Any(c => c.Is(choice));

    /// <summary>Every choice of the piece, in its order.</summary>
    public IReadOnlyList<LineChoice> ChoicesInOrder() =>
        [.. Choices.OrderBy(c => c.Position).Select(c => new LineChoice(c.Field, c.Option, c.Value))];

    /// <summary>
    /// The same piece going out again — a resend after a return: its product, values and options as they are, without
    /// the catalogue's check a typed piece goes through, and with no stage: it starts its own way through the workshop.
    /// </summary>
    internal static OrderLineDraft DraftOf(TrackedOrderLine line) =>
        new(
            line.CatalogProductId,
            line.ExternalProductId,
            line.ProductName,
            line.ImageId,
            line.Quantity,
            line.UnitPrice,
            new LineAttributes(line.Personalization, line.ChoicesInOrder()),
            line.FontByImage,
            ExternalLineId: null
        );

    /// <summary>
    /// Whether <see cref="SetStage"/> would change nothing: the piece is on that stage, or — for none — on no stage and
    /// holds no deleted stage's name (a name is a stage the piece still reads, and "none" clears it).
    /// </summary>
    /// <remarks>
    /// Relies on a piece never holding both a <see cref="ProductionStageId"/> and a <see cref="RetiredStageName"/>:
    /// <see cref="SetStage"/> clears the name, and the stage delete nulls the id in the same update that writes it.
    /// </remarks>
    internal bool IsAtStage(int? stageId) =>
        ProductionStageId == stageId && (stageId is not null || RetiredStageName is null);

    internal void SetStage(int? stageId, DateTimeOffset now)
    {
        ProductionStageId = stageId;
        RetiredStageName = null;
        StageSetAt = stageId is null ? null : now;
    }
}
