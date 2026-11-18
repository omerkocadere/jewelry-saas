using System.Linq.Expressions;
using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>
/// What narrows the parcels of any one tab of the Kargolar page — the list, its Excel, and the bulk "yok say" / "geri al"
/// all ask the same question, so what a person sees is what a bulk acts on.
/// </summary>
public interface IDhlParcelCriteria
{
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
    /// True: only the tied parcels whose orders expect another amount at the door than DHL collected
    /// (<see cref="DhlDoorGapDto"/>). False or not given: not narrowed.
    /// </summary>
    bool? HasDoorGap { get; }

    /// <summary>
    /// The recipient or the province, with or without marks and in any case ("hande kar" finds "HANDE KARACA"), or the end
    /// of a tracking number ("4780", "…4780").
    /// </summary>
    string? SearchTerm { get; }
}

/// <summary>The Kargolar list's question: one tab, narrowed by <see cref="IDhlParcelCriteria"/> — the list and its Excel ask the same.</summary>
public interface IDhlParcelFilter : IDhlParcelCriteria
{
    /// <summary>
    /// False: the parcels tied to their orders. True, or not given: those waiting for a person. Read as
    /// <c>Waiting ?? true</c>: binding leaves a parameter the client did not send null, whatever default it carries.
    /// </summary>
    bool? Waiting { get; }

    /// <summary>
    /// True: the parcels a person set aside ("Yok sayılanlar"), whatever <see cref="Waiting"/> says. False or not given: not
    /// that tab.
    /// </summary>
    bool? Dismissed { get; }
}

/// <summary>
/// The parcels a bulk "yok say" or "geri al" acts on: the question a list asks, and — when a person picked rows — only
/// those. The tab is the command's own (it sets aside what waits, takes back what was set aside), never the caller's.
/// </summary>
public interface IDhlParcelSelection : IDhlParcelCriteria
{
    /// <summary>
    /// Only these parcels (of those the question matches): one row's button, or the rows picked. Never an empty list — it
    /// would read as no narrowing and act on everything the question matches.
    /// </summary>
    int[]? ParcelIds { get; }

    /// <summary>
    /// How many parcels the person saw and confirmed. A different number now — an upload landed, a colleague acted — refuses
    /// the whole act (<see cref="OrderTrackingErrors.DhlSelectionChanged"/>): what was confirmed is what happens.
    /// </summary>
    int? ExpectedCount { get; }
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

    /// <summary>The parcels waiting for a person: not tied, and not set aside.</summary>
    public static readonly Expression<Func<DhlParcel, bool>> IsWaiting = p =>
        p.WaitReason != null && p.WaitReason != DhlWaitReason.Dismissed;

    /// <summary>The parcels a person set aside ("Yok sayılanlar").</summary>
    public static readonly Expression<Func<DhlParcel, bool>> IsDismissed = p => p.WaitReason == DhlWaitReason.Dismissed;

    /// <summary>
    /// The tab <paramref name="filter"/> is on: the set-aside parcels, the tied ones (<c>Waiting = false</c>), else those
    /// waiting for a person. Each is one range of <c>WaitReason</c>, which is what the tab's index is ordered by.
    /// </summary>
    public static IQueryable<DhlParcel> InTab(this IQueryable<DhlParcel> parcels, IDhlParcelFilter filter) =>
        filter.Dismissed is true ? parcels.Where(IsDismissed)
        : filter.Waiting is false ? parcels.Where(p => p.WaitReason == null)
        : parcels.Where(IsWaiting);

    /// <summary>
    /// The parcels <paramref name="filter"/> asks for. A province reads the tenant's DHL spellings first — a few dozen
    /// names — so the list asks by the ones that are that province.
    /// </summary>
    public static async Task<IQueryable<DhlParcel>> FilterAsync(
        this IQueryable<DhlParcel> parcels,
        IDhlParcelCriteria filter,
        IApplicationDbContext context,
        CancellationToken cancellationToken
    )
    {
        var spellings = string.IsNullOrWhiteSpace(filter.City)
            ? null
            : await SpellingsOfAsync(context, filter.City, cancellationToken);
        var (key, numberEnd) = TermsOf(filter.SearchTerm);

        var narrowed = parcels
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

        return filter.HasDoorGap is true ? narrowed.WithAGap(context.TrackedOrders) : narrowed;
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
                o.PaymentMethod,
                o.Total,
                o.RemainingCollection,
            })
            .ToListAsync(cancellationToken);
        return held.ToLookup(
            o => o.ParcelId,
            o => new DhlTiedOrderDto(
                o.Id,
                o.Number,
                TrackedOrder.ExpectedDoorAmountOf(o.PaymentMethod, o.Total, o.RemainingCollection)
            )
        );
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
        where T : IDhlParcelCriteria
    {
        validator
            .RuleFor(x => x.SearchTerm)
            .MaximumLength(DhlParcel.SearchKeyMaxLength)
            .WithMessage(localizer.Format("Validation.SearchTerm.MaxLength", DhlParcel.SearchKeyMaxLength))
            .WithName(localizer["PropertyName.SearchTerm"]);
        validator.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
    }

    /// <summary>
    /// A bulk's own bounds on top of the list's: the picked ids are a short list, never an empty one (an empty list would
    /// read as no narrowing and act on everything), and the count a person confirmed is a count.
    /// </summary>
    public static void ApplyDhlParcelSelectionRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : IDhlParcelSelection
    {
        validator.ApplyDhlParcelFilterRules(localizer);
        validator
            .RuleFor(x => x.ParcelIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids!.Length <= DhlParcelBulk.MaxParcelIds)
            .WithMessage(localizer.Format("Validation.OrderTracking.Dhl.Parcels.TooMany", DhlParcelBulk.MaxParcelIds))
            .When(x => x.ParcelIds is not null)
            .WithName(localizer["PropertyName.DhlParcels"]);
        validator
            .RuleFor(x => x.ExpectedCount)
            .GreaterThanOrEqualTo(0)
            .When(x => x.ExpectedCount is not null)
            .WithName(localizer["PropertyName.ExpectedCount"]);
    }
}
