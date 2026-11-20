using System.Linq.Expressions;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>What the order list is narrowed by — the list's and the Excel's, the same filter.</summary>
/// <remarks>
/// The kind, group, stock-or-drawing, product, chain, size, figure, plating and stage all describe one piece: an order is
/// shown when one of its pieces answers all of them at once — "a Kolye from stock" is not a Kolye beside a stock
/// Bileklik, and "Aile Kolyesi in 60 cm" is not an Aile Kolyesi beside another necklace in 60 cm.
/// </remarks>
public interface ITrackedOrderFilter
{
    /// <summary>The statuses to show; none means every status.</summary>
    TrackedOrderStatus[]? Statuses { get; }

    OrderChannel? Channel { get; }

    OrderKind? Kind { get; }

    /// <summary>Orders with a piece of this kind (Kolye, Yüzük …).</summary>
    int? ProductKindId { get; }

    /// <summary>Orders with a piece in this group (Tasma, Aile …).</summary>
    int? ProductGroupId { get; }

    /// <summary>Orders with a piece picked from stock, or one to be drawn.</summary>
    CatalogFulfilment? Fulfilment { get; }

    /// <summary>Orders with a piece of this catalogue product.</summary>
    int? ProductId { get; }

    /// <summary>
    /// Orders with a piece of this chain type — one of the web shop's values, matched whatever its spacing and case.
    /// </summary>
    string? ChainType { get; }

    /// <summary>Orders with a piece of this chain length or ring size, matched whatever its spacing and case.</summary>
    string? Size { get; }

    /// <summary>
    /// Orders with a piece carrying this figure, as its first charm or its second alike, matched whatever its spacing and
    /// case.
    /// </summary>
    string? Figure { get; }

    /// <summary>
    /// Orders with a piece of this plating — a web-shop value, or one of the tenant's own list for a product the web shop
    /// sells in none — matched whatever its spacing and case. A piece's chain and its charm may each hold one, so either
    /// finds it.
    /// </summary>
    string? Plating { get; }

    /// <summary>Orders with a piece at any one of these production stages; none means every stage.</summary>
    int[]? StageIds { get; }

    /// <summary>
    /// Orders with a piece no stage has been given yet — no stage and no deleted stage's name — alone, or beside
    /// <see cref="StageIds"/>: "P18 or no stage yet" is one question, which a piece answers by being at one of them or
    /// at none. A piece on a deleted stage is at neither.
    /// </summary>
    bool? WithoutStage { get; }

    /// <summary>"Güncellenenler": orders the tenant marked "Güncellendi" — a mark of the order, not of a
    /// piece.</summary>
    bool? UpdatedOnly { get; }

    bool? UrgentOnly { get; }

    /// <summary>"Mükerrerler": orders offered as a possible duplicate of another (<see cref="OrderDuplicates"/>).</summary>
    bool? DuplicatesOnly { get; }

    /// <summary>
    /// "Çakışmalar": web orders cancelled or returned here that ikas has closed neither way
    /// (<see cref="TrackedOrder.InChannelConflict"/>).
    /// </summary>
    bool? ConflictsOnly { get; }

    /// <summary>
    /// "DHL çakışmaları": cancelled orders of either channel that hold a parcel of DHL's export
    /// (<see cref="TrackedOrder.InDhlConflict"/>) — another list than <see cref="ConflictsOnly"/>, asked together they
    /// are the orders in both.
    /// </summary>
    bool? DhlConflictsOnly { get; }

    /// <summary>
    /// "DHL durumu": orders whose parcel of DHL's export is at one of these steps ("Teslim edilemedi": the customers to
    /// call); none means every order. An order DHL holds no parcel of is at no step, so it is in none.
    /// </summary>
    CarrierStep[]? CarrierSteps { get; }

    /// <summary>
    /// The parcel's province, as the place list names it (<c>turkey-places.json</c>) — both channels store it that way.
    /// </summary>
    string? City { get; }

    /// <summary>The parcel's district, as the place list names it.</summary>
    string? District { get; }

    /// <summary>How the customer pays — "Havale/EFT" with <see cref="PaymentStatus"/> Awaiting is "havale bekleniyor".</summary>
    OrderPaymentMethod? PaymentMethod { get; }

    /// <summary>Whether a WhatsApp order's money is in.</summary>
    OrderPaymentStatus? PaymentStatus { get; }

    /// <summary>Orders with this payment note — one of the tenant's own list, so matched exactly.</summary>
    string? PaymentNote { get; }

    /// <summary>
    /// Orders whose note holds this one of the tenant's ready-made order notes as a line of its own — what the note box's
    /// one-tap button adds (<see cref="TrackedOrder.Note"/>). The note is free text and the list only a shortcut, so the
    /// order holds the words, not a link to the list: a note since renamed or dropped from the list is found by its old
    /// words only.
    /// </summary>
    string? OrderNote { get; }

    /// <summary>
    /// Cancelled orders with this reason — one of the tenant's own list, or a system one (<see cref="TrackedOrder.SystemCancelReasons"/>),
    /// so matched exactly.
    /// </summary>
    string? CancelReason { get; }

    /// <summary>One customer's orders — the phone and the folded name (<see cref="TrackedOrder.CustomerKey"/>).</summary>
    string? CustomerKey { get; }

    /// <summary>
    /// "Arama": the orders to call (<see cref="CallFilter.Planned"/> — every one holding a call-back day — or
    /// <see cref="CallFilter.Due"/>, only those whose day has come) or those called (<see cref="CallFilter.Called"/>).
    /// The row shows each call-back day (<see cref="TrackedOrderListItemDto.CallBackInDays"/>).
    /// </summary>
    CallFilter? Call { get; }

    /// <summary>Orders of this day or later (<see cref="DateOf"/>) — the tenant's day (Europe/Istanbul), not UTC's.</summary>
    DateOnly? From { get; }

    /// <summary>Orders of this day or earlier, the whole of it.</summary>
    DateOnly? To { get; }

    /// <summary>Which day <see cref="From"/> and <see cref="To"/> read; none is the order day.</summary>
    OrderDate? DateOf { get; }

    /// <summary>
    /// What is written on a piece, the customer's name, a phone, the order or parcel number — matched however it is
    /// spaced or punctuated (<see cref="OrderSearchText"/>). Never the product's name.
    /// </summary>
    string? SearchTerm { get; }

    /// <summary>
    /// Where <see cref="SearchTerm"/> is looked for; none is everywhere. <see cref="OrderSearchScope.Letters"/> reads it
    /// otherwise: its letters in any order, on a piece's letter charms.
    /// </summary>
    OrderSearchScope? SearchIn { get; }
}

internal static class TrackedOrderFilterExtensions
{
    /// <remarks>
    /// <para><b>The search is a substring match, on purpose</b> — with the catalogue's and ikas's own, an exception to "a
    /// search box matches a prefix". The tenant looks an order up by letters anywhere on a piece: "NKC" must find "N, K, C 6 numara
    /// kalp", and "unut" must find "Unutkan". A prefix cannot. What keeps it cheap is how little it scans: one tenant's
    /// orders, narrowed by the other filters first, from pre-folded columns — the order's
    /// customer, phone and number keys and each line's (<see cref="TrackedOrderLine.SearchKey"/>) — a tenant taking
    /// 1,500 orders a week has under 80,000 a year.</para>
    /// <para><b>The search can be narrowed to one place</b> (<see cref="ITrackedOrderFilter.SearchIn"/>): "nkc" looked for
    /// in the letters only does not bring Cüneyt Dinkçi.</para>
    /// <para><b>The letters are looked for on the piece the filters chose.</b> With "Bileklik" picked, "NKC" written on
    /// the order's Kolye does not bring the order: the tenant asked for the bracelet with those letters.</para>
    /// <para><b>"Harflerle"</b> (<see cref="OrderSearchScope.Letters"/>) finds a piece whose letter charms hold the term's
    /// letters, each as often as the term has it, in any order (<see cref="HoldingAll"/>). It reads the same orders the
    /// substring search does; <see cref="InListOrder"/> puts the exact set first.</para>
    /// </remarks>
    /// <param name="duplicateIds">
    /// With "Mükerrerler" on, the orders that may duplicate another, read first (<see cref="OrderDuplicates.FlaggedIdsAsync"/>);
    /// null with it off.
    /// </param>
    public static IQueryable<TrackedOrder> Filter(
        this IQueryable<TrackedOrder> orders,
        ITrackedOrderFilter filter,
        IApplicationDbContext context,
        DateOnly today,
        IReadOnlyCollection<int>? duplicateIds
    )
    {
        var scope = filter.SearchIn ?? OrderSearchScope.Everywhere;
        // By letters the term is read as letters alone: no substring of it is looked for anywhere.
        var term = scope == OrderSearchScope.Letters ? string.Empty : OrderSearchText.Compact(filter.SearchTerm);
        var letters = filter.SearchedLetters();
        var holdingAll = HoldingAll(letters);
        var piece = filter.Piece(context);
        var inLetters = scope is OrderSearchScope.Everywhere or OrderSearchScope.Personalization;
        var inCustomer = scope is OrderSearchScope.Everywhere or OrderSearchScope.Customer;
        var inPhone = scope is OrderSearchScope.Phone;
        var inNumber = scope is OrderSearchScope.Everywhere or OrderSearchScope.Number;
        // The note between its line breaks, so "A" finds the line "A" and never the "A" inside "BAŞKA": a line of its own is
        // how the note box adds a ready-made note. Searched for with Contains, which sends no LIKE wildcard of its own.
        // A system reason ("ikas'ta iptal edildi") is a column of its own; the tenant's are entries looked up by their words.
        var systemReason = TrackedOrder.SystemReasonNamed(filter.CancelReason);
        var noteLine = OrderText.Clean(filter.OrderNote, TrackedOrder.NoteMaxLength) is { } note ? $"\n{note}\n" : null;

        return orders
            .WhereIf(filter.Statuses, o => filter.Statuses!.Contains(o.Status))
            .WhereIf(filter.Channel, o => o.Channel == filter.Channel!.Value)
            .WhereIf(filter.Kind, o => o.Kind == filter.Kind!.Value)
            .WhereIf(filter.NarrowsThePiece(), o => o.Lines.AsQueryable().Any(piece))
            .WhereIf(filter.UrgentOnly == true, o => o.IsUrgent)
            .WhereIf(filter.UpdatedOnly == true, o => o.MarkedUpdatedAt != null)
            // Not the collection overload: it reads an empty set as no filter, and a tenant with no duplicates shows none.
            .WhereIf(duplicateIds is not null, o => duplicateIds!.Contains(o.Id))
            .WhereIf(filter.ConflictsOnly == true, TrackedOrder.InChannelConflict)
            .WhereIf(filter.DhlConflictsOnly == true, TrackedOrder.InDhlConflict)
            .WhereIf(
                filter.CarrierSteps,
                o => o.CarrierStep != null && filter.CarrierSteps!.Contains(o.CarrierStep.Value)
            )
            .WhereIf(filter.CustomerKey, o => o.CustomerKey == filter.CustomerKey)
            .WhereIf(filter.PaymentMethod, o => o.PaymentMethod == filter.PaymentMethod)
            .WhereIf(filter.PaymentStatus, o => o.PaymentStatus == filter.PaymentStatus)
            .WhereIf(
                filter.PaymentNote,
                o => context.OrderPaymentNotes.Any(n => n.Id == o.PaymentNoteId && n.Name == filter.PaymentNote)
            )
            .WhereIf(noteLine, o => ("\n" + o.Note!.Replace("\r", "") + "\n").Contains(noteLine!))
            .WhereIf(
                filter.CancelReason,
                o =>
                    systemReason != null
                        ? o.CancelSystemReason == systemReason
                        : context.OrderCancelReasons.Any(r => r.Id == o.CancelReasonId && r.Name == filter.CancelReason)
            )
            .WithCall(filter.Call, today)
            .WhereIf(filter.City, o => o.City == filter.City)
            .WhereIf(filter.District, o => o.District == filter.District)
            .Dated(filter)
            .WhereIf(
                term.Length > 0,
                o =>
                    (inCustomer && o.CustomerSearchKey.Contains(term))
                    || (inPhone && o.PhoneSearchKey.Contains(term))
                    || (inNumber && o.NumberSearchKey.Contains(term))
                    || (inLetters && o.Lines.AsQueryable().Where(piece).Any(l => l.SearchKey.Contains(term)))
            )
            .WhereIf(
                letters.Length > 0,
                o => o.Lines.AsQueryable().Where(piece).Any(l => EF.Functions.Like(l.LetterKey, holdingAll))
            );
    }

    /// <summary>
    /// The list's order, and its Excel's: the sort asked for, else newest first, and with "Aranacaklar" or "Günü gelmiş"
    /// on the soonest call-back first, the overdue ones on top; the id after it, so a page never repeats or skips an
    /// order. Searched by letters, an order with a piece of exactly the term's letters comes before one whose piece only
    /// holds them, each group in that order; with a piece filter set, it is the piece the filter chose.
    /// </summary>
    /// <remarks>"Aranmışlar" and "Hiç aranmamışlar" have no day to run by, so they stay newest first.</remarks>
    public static IQueryable<TrackedOrder> InListOrder(
        this IQueryable<TrackedOrder> orders,
        ITrackedOrderFilter filter,
        IApplicationDbContext context,
        string? orderBy,
        SortColumns columns
    )
    {
        var sort = orderBy ?? (filter.Call.RunsByDay() ? "callBackOn asc" : "orderedAt desc");
        var letters = filter.SearchedLetters();
        if (letters.Length == 0)
            return orders.OrderBy(sort, columns);

        var piece = filter.Piece(context);
        return orders
            .OrderByDescending(o => o.Lines.AsQueryable().Where(piece).Any(l => l.LetterKey == letters))
            .ThenBy(sort, columns);
    }

    /// <summary>
    /// The term's letters, folded and sorted (<see cref="OrderSearchText.LettersOf"/>), when the list searches by
    /// letters; empty otherwise.
    /// </summary>
    private static string SearchedLetters(this ITrackedOrderFilter filter) =>
        filter.SearchIn == OrderSearchScope.Letters ? OrderSearchText.LettersOf(filter.SearchTerm) : string.Empty;

    /// <summary>
    /// The pattern of a letter key holding <paramref name="letters"/>: each of them in order, anything between them.
    /// "eimr" is "%e%i%m%r%", and "aab" is "%a%a%b%".
    /// </summary>
    /// <remarks>
    /// Both sorted, a key matches exactly when it holds each of the term's letters at least as often as the term does:
    /// the term's letters, read in order, are then found in the key in order, and a key short of one letter has too few
    /// of it to place them all. Letters only, so no character of it is a wildcard.
    /// </remarks>
    private static string HoldingAll(string letters) => $"%{string.Join('%', letters.AsEnumerable())}%";

    /// <summary>"Arama": the orders to call, or the ones called (<see cref="CallFilter"/>).</summary>
    private static IQueryable<TrackedOrder> WithCall(
        this IQueryable<TrackedOrder> orders,
        CallFilter? call,
        DateOnly today
    ) =>
        call switch
        {
            CallFilter.Planned => orders.Where(o => o.CallBackOn != null),
            CallFilter.Due => orders.Where(o => o.CallBackOn != null && o.CallBackOn <= today),
            CallFilter.Called => orders.Where(o => o.Calls.Any()),
            _ => orders,
        };

    /// <summary>The period, on the day the tenant chose (<see cref="ITrackedOrderFilter.DateOf"/>).</summary>
    private static IQueryable<TrackedOrder> Dated(this IQueryable<TrackedOrder> orders, ITrackedOrderFilter filter)
    {
        var from = filter.From?.AtTenantMidnight();
        var until = filter.To?.AddDays(1).AtTenantMidnight();
        return filter.DateOf switch
        {
            OrderDate.Added => orders
                .WhereIf(from, o => o.Created >= from!.Value)
                .WhereIf(until, o => o.Created < until!.Value),
            OrderDate.LastActivity => orders
                .WhereIf(from, o => o.LastActivityAt >= from!.Value)
                .WhereIf(until, o => o.LastActivityAt < until!.Value),
            // An order with no ship day fails both comparisons, so it is in no period — one open at an end included.
            OrderDate.Shipped => orders
                .WhereIf(from, o => o.ShippedAt >= from!.Value)
                .WhereIf(until, o => o.ShippedAt < until!.Value),
            // A day with no time to it: the period's own days, both ends. One with no special day fails both comparisons.
            OrderDate.SpecialShipDate => orders
                .WhereIf(filter.From, o => o.SpecialShipDate >= filter.From!.Value)
                .WhereIf(filter.To, o => o.SpecialShipDate <= filter.To!.Value),
            _ => orders.WhereIf(from, o => o.OrderedAt >= from!.Value).WhereIf(until, o => o.OrderedAt < until!.Value),
        };
    }

    /// <summary>
    /// Of these orders' pieces, the ones that brought the order — the piece filters' choice, or with none set the pieces
    /// holding the letters searched — each with whether it holds those letters, so a row leads with the piece it was
    /// found by. Empty when nothing narrows to a piece.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, bool>> MatchingLinesAsync(
        this IApplicationDbContext context,
        ITrackedOrderFilter filter,
        IReadOnlyCollection<int> orderIds,
        CancellationToken cancellationToken
    )
    {
        var scope = filter.SearchIn ?? OrderSearchScope.Everywhere;
        var term = scope is OrderSearchScope.Everywhere or OrderSearchScope.Personalization
            ? OrderSearchText.Compact(filter.SearchTerm)
            : string.Empty;
        var letters = filter.SearchedLetters();
        var narrows = filter.NarrowsThePiece();
        if (orderIds.Count == 0 || (term.Length == 0 && letters.Length == 0 && !narrows))
            return new Dictionary<int, bool>();

        var pieces = context
            .TrackedOrders.Where(o => orderIds.Contains(o.Id))
            .SelectMany(o => o.Lines.AsQueryable().Where(filter.Piece(context)));

        // With no piece filter every piece passes it: only the letters chose one — the others are listed, not marked.
        if (letters.Length > 0)
        {
            var holdingAll = HoldingAll(letters);
            return await pieces
                .WhereIf(!narrows, l => EF.Functions.Like(l.LetterKey, holdingAll))
                .Select(l => new { l.Id, Letters = EF.Functions.Like(l.LetterKey, holdingAll) })
                .ToDictionaryAsync(l => l.Id, l => l.Letters, cancellationToken);
        }

        return await pieces
            .WhereIf(!narrows, l => l.SearchKey.Contains(term))
            .Select(l => new { l.Id, Letters = term.Length > 0 && l.SearchKey.Contains(term) })
            .ToDictionaryAsync(l => l.Id, l => l.Letters, cancellationToken);
    }

    private static bool NarrowsThePiece(this ITrackedOrderFilter filter) =>
        filter.ProductKindId is not null
        || filter.ProductGroupId is not null
        || filter.Fulfilment is not null
        || filter.ProductId is not null
        || ChoiceValue(filter.ChainType) is not null
        || ChoiceValue(filter.Size) is not null
        || ChoiceValue(filter.Figure) is not null
        || ChoiceValue(filter.Plating) is not null
        || filter.NarrowsTheStage();

    /// <summary>A stage or more is picked, or "no stage yet": an empty list is no filter, as a blank box is everywhere else.</summary>
    private static bool NarrowsTheStage(this ITrackedOrderFilter filter) =>
        filter.StageIds is { Length: > 0 } || filter.WithoutStage == true;

    /// <summary>
    /// A value the tenant typed for a chain, size, figure or plating in the one spelling a piece stores it in
    /// (<see cref="OrderText.Choice"/>): "60  cm" finds the pieces holding "60 cm". Its case is left alone, since the
    /// column's collation ignores it: "kalp" finds "KALP". A blank one is no choice, as a blank box is everywhere else.
    /// </summary>
    private static string? ChoiceValue(string? value) => OrderText.Choice(value, TrackedOrderLine.AttributeMaxLength);

    /// <summary>
    /// A piece answering every piece filter at once. Each test stands aside when its filter is not set: the parameters
    /// are known when the query runs, and EF leaves an unset one out of the SQL.
    /// </summary>
    private static Expression<Func<TrackedOrderLine, bool>> Piece(
        this ITrackedOrderFilter filter,
        IApplicationDbContext context
    )
    {
        var catalog = context.OrderCatalogProducts;
        var kindId = filter.ProductKindId;
        var groupId = filter.ProductGroupId;
        var fulfilment = filter.Fulfilment;
        var productId = filter.ProductId;
        var chainType = ChoiceValue(filter.ChainType);
        var size = ChoiceValue(filter.Size);
        var figure = ChoiceValue(filter.Figure);
        var plating = ChoiceValue(filter.Plating);
        var narrowsStage = filter.NarrowsTheStage();
        int?[] stageIds = [.. filter.StageIds ?? []];
        var withoutStage = filter.WithoutStage == true;

        return l =>
            (kindId == null || catalog.Any(p => p.Id == l.CatalogProductId && p.KindId == kindId))
            && (
                groupId == null
                || catalog.Any(p => p.Id == l.CatalogProductId && p.Groups.Any(g => g.GroupId == groupId))
            )
            && (fulfilment == null || catalog.Any(p => p.Id == l.CatalogProductId && p.Fulfilment == fulfilment))
            && (productId == null || l.CatalogProductId == productId)
            && (chainType == null || l.Choices.Any(c => c.Field == LineField.ChainType && c.Value == chainType))
            && (size == null || l.Choices.Any(c => c.Field == LineField.Size && c.Value == size))
            && (figure == null || l.Choices.Any(c => c.Field == LineField.Figure && c.Value == figure))
            && (plating == null || l.Choices.Any(c => c.Field == LineField.Plating && c.Value == plating))
            // The stages and "no stage yet" are alternatives of one test. "No stage yet" is no stage and no deleted
            // stage's name: a piece on a deleted stage has no id either, and is not waiting to be given one.
            && (
                !narrowsStage
                || stageIds.Contains(l.ProductionStageId)
                || (withoutStage && l.ProductionStageId == null && l.RetiredStageName == null)
            );
    }
}

/// <summary>What the list's question must be, on the list and on its Excel alike.</summary>
internal static class TrackedOrderFilterRules
{
    /// <summary>
    /// The fewest letters "Harflerle" looks for: one letter is on nearly every letter necklace, so it would bring the
    /// whole list back in another order.
    /// </summary>
    public const int MinimumLetters = 2;

    /// <summary>By letters, the term holds <see cref="MinimumLetters"/> at least (<see cref="OrderSearchText.LettersOf"/>).</summary>
    public static void ApplyLettersRule<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : ITrackedOrderFilter =>
        validator
            .RuleFor(x => x.SearchTerm)
            .Must(term => OrderSearchText.LettersOf(term).Length >= MinimumLetters)
            .When(x => x.SearchIn == OrderSearchScope.Letters)
            .WithMessage(localizer.Format("Validation.OrderTracking.Letters.TooFew", MinimumLetters))
            .WithName(localizer["PropertyName.SearchTerm"]);
}
