using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>What the Kargolar list is narrowed by — the list and its Excel ask the same question.</summary>
public interface IDhlParcelFilter
{
    /// <summary>
    /// False: the parcels tied to their orders. True, or not given: those waiting for a person. Read as
    /// <c>Waiting ?? true</c>: binding leaves a parameter the client did not send null, whatever default it carries.
    /// </summary>
    bool? Waiting { get; }

    /// <summary>Only parcels at one of these steps of DHL's road.</summary>
    CarrierStep[]? Steps { get; }

    /// <summary>Only waiting parcels that wait for one of these reasons.</summary>
    DhlWaitReason[]? WaitReasons { get; }

    /// <summary>Shipped on or after this day.</summary>
    DateOnly? From { get; }

    /// <summary>Shipped on or before this day.</summary>
    DateOnly? To { get; }

    /// <summary>
    /// The province as the panel names it ("Afyonkarahisar"): every parcel whose DHL spelling of it ("AFYON") reads as
    /// that province.
    /// </summary>
    string? City { get; }

    /// <summary>True: DHL collects something at the door. False: nothing.</summary>
    bool? HasDoorAmount { get; }

    /// <summary>
    /// The recipient or the province, with or without marks and in any case ("hande kar" finds "HANDE KARACA"), or the end
    /// of a tracking number ("4780", "…4780").
    /// </summary>
    string? SearchTerm { get; }
}

/// <summary>The Kargolar list's question asked of the tenant's parcels, its order, and its bounds.</summary>
/// <remarks>
/// The search is a substring match over the recipient and province kept folded (<see cref="DhlParcel.SearchKey"/>,
/// binary-collated), or a suffix match over the tracking number. Neither is a seek: parcels are never deleted and the table
/// only grows, so both columns ride in the tab's index (<c>IX_DhlParcels_TenantId_WaitReason_ShippedOn</c>), and a search
/// reads the tenant's range of the tab it is on there, never the table's rows; the list then reads its page's rows by id
/// (<c>GetDhlParcelsQueryHandler</c>, <c>backend.md</c>, "Search boxes").
/// </remarks>
public static class DhlParcelFilter
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    public static readonly SortColumns Sorts = SortColumns.Of(
        ("shippedOn", nameof(DhlParcel.ShippedOn)),
        ("recipientName", nameof(DhlParcel.RecipientName)),
        ("doorAmount", nameof(DhlParcel.DoorAmount))
    );

    /// <summary>The list's own order, and its Excel's: the newest ship day first.</summary>
    public const string DefaultOrder = "shippedOn desc";

    /// <summary>
    /// The parcels <paramref name="filter"/> asks for. A province reads the tenant's DHL spellings first — a few dozen
    /// names — so the list asks by the ones that are that province.
    /// </summary>
    public static async Task<IQueryable<DhlParcel>> FilterAsync(
        this IQueryable<DhlParcel> parcels,
        IDhlParcelFilter filter,
        IApplicationDbContext context,
        CancellationToken cancellationToken
    )
    {
        var spellings = string.IsNullOrWhiteSpace(filter.City)
            ? null
            : await SpellingsOfAsync(context, filter.City, cancellationToken);
        var (key, numberEnd) = TermsOf(filter.SearchTerm);

        return parcels
            .WhereIf(filter.Waiting ?? true, p => p.WaitReason != null)
            .WhereIf(filter.Waiting is false, p => p.WaitReason == null)
            .WhereIf(filter.Steps, p => filter.Steps!.Contains(p.Step))
            .WhereIf(filter.WaitReasons, p => p.WaitReason != null && filter.WaitReasons!.Contains(p.WaitReason.Value))
            .WhereIf(filter.From, p => p.ShippedOn >= filter.From!.Value)
            .WhereIf(filter.To, p => p.ShippedOn <= filter.To!.Value)
            .WhereIf(filter.HasDoorAmount is true, p => p.DoorAmount > 0)
            .WhereIf(filter.HasDoorAmount is false, p => p.DoorAmount == 0)
            // Not the collection overload: it reads an empty list as no filter, and a province no parcel went to has none.
            .WhereIf(spellings is not null, p => spellings!.Contains(p.City))
            .WhereIf(numberEnd.Length > 0, p => p.TrackingNumber.EndsWith(numberEnd))
            .WhereIf(key.Length > 0, p => p.SearchKey.Contains(key));
    }

    /// <summary>
    /// A typed term as the list asks it: digits alone — however written, "…4780" included — are a tracking number's end;
    /// anything else is folded as <see cref="DhlParcel.SearchKeyOf"/> folds the recipient and the province, its spaces run
    /// together, and the key's separator taken out so no term reaches across it.
    /// </summary>
    private static (string Key, string NumberEnd) TermsOf(string? term)
    {
        var compact = OrderSearchText.Compact(term);
        if (compact.Length == 0)
            return (string.Empty, string.Empty);
        if (compact.All(char.IsAsciiDigit))
            return (string.Empty, compact);

        var words = term!
            .Replace(DhlParcel.SearchKeySeparator, ' ')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return (string.Join(' ', words).FoldDiacritics(), string.Empty);
    }

    /// <summary>The tenant's DHL spellings of a province — "AFYON" and "AFYONKARAHİSAR" for "Afyonkarahisar".</summary>
    private static async Task<List<string>> SpellingsOfAsync(
        IApplicationDbContext context,
        string city,
        CancellationToken cancellationToken
    )
    {
        var wanted = OrderSearchText.Compact(TurkeyPlaces.FindCity(city) ?? city);
        var spellings = await context.DhlParcels.Select(p => p.City).Distinct().ToListAsync(cancellationToken);
        return [.. spellings.Where(s => OrderSearchText.Compact(TurkeyPlaces.FindCity(s) ?? s) == wanted)];
    }

    /// <summary>
    /// The orders holding each parcel, lowest number first — by parcel id; a parcel no order holds has none.
    /// <paramref name="holding"/> is the tenant's orders that hold one of the parcels asked about.
    /// </summary>
    public static async Task<ILookup<int, DhlTiedOrderDto>> HoldersAsync(
        IQueryable<TrackedOrder> holding,
        CancellationToken cancellationToken
    )
    {
        var held = await holding
            .AsNoTracking()
            .Where(o => o.DhlParcelId != null)
            .OrderBy(o => o.Number)
            .Select(o => new
            {
                ParcelId = o.DhlParcelId!.Value,
                o.Id,
                o.Number,
            })
            .ToListAsync(cancellationToken);
        return held.ToLookup(o => o.ParcelId, o => new DhlTiedOrderDto(o.Id, o.Number));
    }

    /// <summary>
    /// The numbers of the orders the waits name (<see cref="DhlParcel.WaitOrderId"/>), by order id — <paramref name="named"/>
    /// is those orders. A plain column with no key behind it: an order deleted since is missing, and its note goes.
    /// </summary>
    public static Task<Dictionary<int, int>> WaitOrderNumbersAsync(
        IQueryable<TrackedOrder> named,
        CancellationToken cancellationToken
    ) =>
        named
            .AsNoTracking()
            .Select(o => new { o.Id, o.Number })
            .ToDictionaryAsync(o => o.Id, o => o.Number, cancellationToken);

    /// <summary>The list's term and period, bounded as the list and its Excel both take them.</summary>
    public static void ApplyDhlParcelFilterRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : IDhlParcelFilter
    {
        validator
            .RuleFor(x => x.SearchTerm)
            .MaximumLength(DhlParcel.SearchKeyMaxLength)
            .WithMessage(localizer.Format("Validation.SearchTerm.MaxLength", DhlParcel.SearchKeyMaxLength))
            .WithName(localizer["PropertyName.SearchTerm"]);
        validator.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
    }
}
