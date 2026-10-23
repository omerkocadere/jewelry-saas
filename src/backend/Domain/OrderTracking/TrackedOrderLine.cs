namespace KuyumSmart.Domain.OrderTracking;

/// <summary>A web-shop option the panel has no column for, kept on the line as it came: "1. CHARM: Nazar".</summary>
public sealed record LineOption
{
    public required string Name { get; init; }

    public required string Value { get; init; }
}

/// <summary>What a piece is to be made as — the columns of the shop's order sheet.</summary>
/// <param name="Personalization">The letters or names to write on it, as the customer gave them.</param>
/// <param name="Size">Chain length or ring size.</param>
/// <param name="StoneStyle">Taşlı / taşsız / atlamalı taşlı.</param>
public sealed record LineAttributes(
    string? Personalization = null,
    string? Figure = null,
    string? ChainType = null,
    string? Size = null,
    string? Plating = null,
    string? StoneStyle = null,
    string? DesignTemplate = null
);

/// <summary>A line as it arrives — typed in the panel, or read from the web shop.</summary>
/// <param name="MarkUpdated">The shop says this piece changed — "Güncellendi", on an edit; a mark once set stays.</param>
public sealed record OrderLineDraft(
    int? CatalogProductId,
    string? ExternalProductId,
    string ProductName,
    string? ImageId,
    int Quantity,
    decimal UnitPrice,
    LineAttributes Attributes,
    bool FontByImage = false,
    string? ExternalLineId = null,
    IReadOnlyList<LineOption>? ExtraOptions = null,
    bool MarkUpdated = false
);

/// <summary>One piece of an order: which product, how many, and what to write on it.</summary>
/// <remarks>
/// <para><b>The product is a snapshot.</b> Name and picture are copied from the catalogue, so an order from March still
/// reads as it was taken after the product is renamed in the web shop. The link to the catalogue
/// (<see cref="CatalogProductId"/>) is kept for what the shop decides about a product — its kind, groups, and whether
/// it is picked from stock or drawn — so reclassifying a product reclassifies its open orders too.</para>
/// <para><b>Production is per line.</b> An order of two pieces can have one ready and one still at the workshop; the
/// shop marks the ready one so it is not made twice.</para>
/// </remarks>
public sealed class TrackedOrderLine : BaseEntity<int>
{
    public const int NameMaxLength = 300;
    public const int AttributeMaxLength = 200;
    public const int PersonalizationMaxLength = 500;
    public const int SearchKeyMaxLength = PersonalizationMaxLength;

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

    public string? Figure { get; private set; }

    public string? ChainType { get; private set; }

    public string? Size { get; private set; }

    public string? Plating { get; private set; }

    public string? StoneStyle { get; private set; }

    public string? DesignTemplate { get; private set; }

    /// <summary>"Görsele göre punta": the letters are to be cut at the size the customer's picture shows.</summary>
    public bool FontByImage { get; private set; }

    public int? ProductionStageId { get; private set; }

    /// <summary>
    /// When the shop said this piece changed after the order was taken — "Güncellendi". Never cleared: the workshop sees
    /// that the piece is not as first written.
    /// </summary>
    public DateTimeOffset? MarkedUpdatedAt { get; private set; }

    /// <summary>When the piece entered its stage — "P18" is the punta of the 18th. Null with no stage.</summary>
    public DateTimeOffset? StageSetAt { get; private set; }

    public List<LineOption> ExtraOptions { get; private set; } = [];

    /// <summary>
    /// What is written on the piece, folded for the search (<see cref="OrderSearchText"/>) — kept on the line, so a
    /// search narrowed to a kind or a product looks at that piece's letters and not at another piece of the order.
    /// </summary>
    public string SearchKey { get; private set; } = string.Empty;

    public decimal LineTotal => Quantity * UnitPrice;

    private TrackedOrderLine() { }

    internal static TrackedOrderLine From(OrderLineDraft draft)
    {
        var line = new TrackedOrderLine();
        line.Apply(draft);
        return line;
    }

    /// <summary>Takes the draft's product and attributes. The production stage is the shop's and stays.</summary>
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
        Figure = OrderText.Clean(draft.Attributes.Figure, AttributeMaxLength);
        ChainType = OrderText.Clean(draft.Attributes.ChainType, AttributeMaxLength);
        Size = OrderText.Clean(draft.Attributes.Size, AttributeMaxLength);
        Plating = OrderText.Clean(draft.Attributes.Plating, AttributeMaxLength);
        StoneStyle = OrderText.Clean(draft.Attributes.StoneStyle, AttributeMaxLength);
        DesignTemplate = OrderText.Clean(draft.Attributes.DesignTemplate, AttributeMaxLength);
        FontByImage = draft.FontByImage;
        ExtraOptions = [.. draft.ExtraOptions ?? []];
        SearchKey = OrderSearchText.Compact(Personalization);
    }

    /// <summary>
    /// The same piece going out again — a resend after a return: its product, values and options as they are, without
    /// the catalogue's check a typed piece goes through, and with no stage: it starts its own way through the workshop.
    /// </summary>
    internal static TrackedOrderLine CopyOf(TrackedOrderLine line) =>
        From(
            new OrderLineDraft(
                line.CatalogProductId,
                line.ExternalProductId,
                line.ProductName,
                line.ImageId,
                line.Quantity,
                line.UnitPrice,
                new LineAttributes(
                    line.Personalization,
                    line.Figure,
                    line.ChainType,
                    line.Size,
                    line.Plating,
                    line.StoneStyle,
                    line.DesignTemplate
                ),
                line.FontByImage,
                ExternalLineId: null,
                line.ExtraOptions
            )
        );

    /// <summary>Marks the piece updated; true only the first time — a mark once set stays as it was.</summary>
    internal bool MarkUpdated(DateTimeOffset now)
    {
        if (MarkedUpdatedAt is not null)
            return false;
        MarkedUpdatedAt = now;
        return true;
    }

    internal void SetStage(int? stageId, DateTimeOffset now)
    {
        ProductionStageId = stageId;
        StageSetAt = stageId is null ? null : now;
    }
}
