namespace KuyumSmart.Domain.OrderTracking;

/// <summary>One variant type a product is sold in, with the values it offers: "Zincir Uzunluğu" — 40, 50, 60, 70 cm.</summary>
public sealed record CatalogVariant
{
    public required string Name { get; init; }

    public required IReadOnlyList<string> Values { get; init; }

    /// <summary>
    /// The variant with each value in the one spelling a piece stores (<see cref="OrderText.Choice"/>): a blank value is
    /// none, and two that spell the same are one — ikas's "BÜYÜK  KALP" beside "BÜYÜK KALP".
    /// </summary>
    public CatalogVariant Spelt() =>
        this with
        {
            Values =
            [
                .. Values
                    .Select(value => OrderText.Choice(value, TrackedOrderLine.AttributeMaxLength))
                    .OfType<string>()
                    .Distinct(StringComparer.Ordinal),
            ],
        };
}

/// <summary>A product of the web shop as the panel knows it — what an order picks from, with its picture.</summary>
/// <remarks>
/// <para><b>Two owners.</b> Name, picture, variants and the personalization prompt are the web shop's, refreshed by the
/// catalogue sync (<see cref="TakeChannel"/>). Kind, groups and stock-or-drawing are the tenant's: how its staff
/// look a piece up and whether it is made for the order — the sync never touches them.</para>
/// <para><b>Never deleted.</b> A product gone from the web shop is <see cref="IsActive"/> false: old orders still point at
/// it, and new ones cannot pick it.</para>
/// </remarks>
public sealed class OrderCatalogProduct : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 300;
    public const int PromptMaxLength = 300;
    public const int SearchKeyMaxLength = 1000;

    public int TenantId { get; set; }

    public string ExternalProductId { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? ImageId { get; private set; }

    /// <summary>The web shop's price for the product, its first variant's — what a typed order starts from.</summary>
    public decimal? Price { get; private set; }

    /// <summary>What the web shop asks the customer to write: "Harflerinizi yazınız".</summary>
    public string? PersonalizationPrompt { get; private set; }

    public bool IsActive { get; private set; }

    public List<CatalogVariant> Variants { get; private set; } = [];

    public int? KindId { get; private set; }

    public CatalogFulfilment? Fulfilment { get; private set; }

    public ICollection<OrderCatalogProductGroup> Groups { get; private set; } = [];

    /// <summary>The name, folded the way the panel searches (<see cref="OrderSearchText"/>): "kesisen" finds "Kesişen".</summary>
    public string SearchKey { get; private set; } = string.Empty;

    private OrderCatalogProduct() { }

    public static OrderCatalogProduct FromChannel(string externalProductId) =>
        new() { ExternalProductId = externalProductId, IsActive = true };

    /// <summary>The web shop's current version of the product.</summary>
    public void TakeChannel(
        string name,
        string? imageId,
        decimal? price,
        string? personalizationPrompt,
        bool isActive,
        IReadOnlyList<CatalogVariant> variants
    )
    {
        Name = OrderText.Fit(name.Trim(), NameMaxLength);
        ImageId = imageId;
        Price = price;
        PersonalizationPrompt = string.IsNullOrWhiteSpace(personalizationPrompt)
            ? null
            : OrderText.Fit(personalizationPrompt.Trim(), PromptMaxLength);
        IsActive = isActive;
        // Each value in the one spelling a piece stores, so the form offers what the check accepts.
        Variants = [.. variants.Select(v => v.Spelt())];
        RefreshSearchKey();
    }

    /// <summary>Gone from the web shop: kept for the orders that point at it, closed to new ones.</summary>
    public void Retire() => IsActive = false;

    /// <summary>The tenant's own classification of the product.</summary>
    public void Classify(int? kindId, IReadOnlyCollection<int> groupIds, CatalogFulfilment? fulfilment)
    {
        KindId = kindId;
        Fulfilment = fulfilment;
        SetGroups(groupIds);
    }

    /// <summary>Replaces the product's groups, keeping the rows that stay.</summary>
    public void SetGroups(IReadOnlyCollection<int> groupIds)
    {
        foreach (var gone in Groups.Where(g => !groupIds.Contains(g.GroupId)).ToList())
            Groups.Remove(gone);
        foreach (var added in groupIds.Where(id => Groups.All(g => g.GroupId != id)))
            Groups.Add(new OrderCatalogProductGroup(added));
    }

    private void RefreshSearchKey() => SearchKey = OrderText.Fit(OrderSearchText.KeyOf([Name]), SearchKeyMaxLength);
}

/// <summary>A product's membership of a group — a product can sit in several ("Eş" and "Aile" both).</summary>
public sealed class OrderCatalogProductGroup : ITenantEntity
{
    /// <summary>The tenant of the product and of the group, held to both by the database.</summary>
    public int TenantId { get; set; }

    public int ProductId { get; init; }

    public int GroupId { get; private set; }

    private OrderCatalogProductGroup() { }

    internal OrderCatalogProductGroup(int groupId) => GroupId = groupId;
}
