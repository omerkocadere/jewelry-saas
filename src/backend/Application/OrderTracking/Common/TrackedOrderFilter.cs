using System.Linq.Expressions;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>What the order list is narrowed by — the list's and the Excel's, the same filter.</summary>
/// <remarks>
/// The kind, group, stock-or-drawing, product, chain, size, figure and stage all describe one piece: an order is shown
/// when one of its pieces answers all of them at once — "a Kolye from stock" is not a Kolye beside a stock Bileklik, and
/// "Aile Kolyesi in 60 cm" is not an Aile Kolyesi beside another necklace in 60 cm.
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

    /// <summary>Orders with a piece at this production stage.</summary>
    int? StageId { get; }

    /// <summary>Orders with a piece no stage has been given yet.</summary>
    bool? WithoutStage { get; }

    /// <summary>"Güncellenenler": orders the tenant marked "Güncellendi" — a mark of the order, not of a
    /// piece.</summary>
    bool? UpdatedOnly { get; }

    bool? UrgentOnly { get; }

    /// <summary>"Mükerrerler": orders offered as a possible duplicate of another (<see cref="OrderDuplicates"/>).</summary>
    bool? DuplicatesOnly { get; }

    /// <summary>"Çakışmalar": web orders cancelled here that ikas has not cancelled (<see cref="TrackedOrder.InChannelConflict"/>).</summary>
    bool? ConflictsOnly { get; }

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
    /// "Kargo tarihi": orders whose parcel went on this day or later — the tenant's day. A filter of its own beside the
    /// period, which reads the order's days: "3 gün önce kargoya verdiklerim" is asked with no order day in it. An order
    /// with no ship day is in none of it.
    /// </summary>
    DateOnly? ShippedFrom { get; }

    /// <summary>Orders whose parcel went on this day or earlier, the whole of it.</summary>
    DateOnly? ShippedTo { get; }

    /// <summary>
    /// What is written on a piece, the customer's name, a phone, the order or parcel number — matched however it is
    /// spaced or punctuated (<see cref="OrderSearchText"/>). Never the product's name.
    /// </summary>
    string? SearchTerm { get; }

    /// <summary>Where <see cref="SearchTerm"/> is looked for; none is everywhere.</summary>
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
        var term = OrderSearchText.Compact(filter.SearchTerm);
        var piece = filter.Piece(context);
        var scope = filter.SearchIn ?? OrderSearchScope.Everywhere;
        var inLetters = scope is OrderSearchScope.Everywhere or OrderSearchScope.Personalization;
        var inCustomer = scope is OrderSearchScope.Everywhere or OrderSearchScope.Customer;
        var inPhone = scope is OrderSearchScope.Phone;
        var inNumber = scope is OrderSearchScope.Everywhere or OrderSearchScope.Number;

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
            .WhereIf(filter.CustomerKey, o => o.CustomerKey == filter.CustomerKey)
            .WhereIf(filter.PaymentMethod, o => o.PaymentMethod == filter.PaymentMethod)
            .WhereIf(filter.PaymentStatus, o => o.PaymentStatus == filter.PaymentStatus)
            .WhereIf(filter.PaymentNote, o => o.PaymentNote == filter.PaymentNote)
            .WhereIf(filter.CancelReason, o => o.CancelReason == filter.CancelReason)
            .WithCall(filter.Call, today)
            .WhereIf(filter.City, o => o.City == filter.City)
            .WhereIf(filter.District, o => o.District == filter.District)
            .Dated(filter)
            .ShippedBetween(filter)
            .WhereIf(
                term.Length > 0,
                o =>
                    (inCustomer && o.CustomerSearchKey.Contains(term))
                    || (inPhone && o.PhoneSearchKey.Contains(term))
                    || (inNumber && o.NumberSearchKey.Contains(term))
                    || (inLetters && o.Lines.AsQueryable().Where(piece).Any(l => l.SearchKey.Contains(term)))
            );
    }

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
            _ => orders.WhereIf(from, o => o.OrderedAt >= from!.Value).WhereIf(until, o => o.OrderedAt < until!.Value),
        };
    }

    /// <summary>
    /// The day the parcel went (<see cref="ITrackedOrderFilter.ShippedFrom"/> to <see cref="ITrackedOrderFilter.ShippedTo"/>).
    /// An order with no ship day fails both comparisons, so it is in no range, one open at an end included.
    /// </summary>
    private static IQueryable<TrackedOrder> ShippedBetween(
        this IQueryable<TrackedOrder> orders,
        ITrackedOrderFilter filter
    )
    {
        var from = filter.ShippedFrom?.AtTenantMidnight();
        var until = filter.ShippedTo?.AddDays(1).AtTenantMidnight();
        return orders.WhereIf(from, o => o.ShippedAt >= from!.Value).WhereIf(until, o => o.ShippedAt < until!.Value);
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
        var narrows = filter.NarrowsThePiece();
        if (orderIds.Count == 0 || (term.Length == 0 && !narrows))
            return new Dictionary<int, bool>();

        // With no piece filter every piece passes it: only the letters chose one — the others are listed, not marked.
        return await context
            .TrackedOrders.Where(o => orderIds.Contains(o.Id))
            .SelectMany(o => o.Lines.AsQueryable().Where(filter.Piece(context)))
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
        || filter.StageId is not null
        || filter.WithoutStage == true;

    /// <summary>
    /// A value the tenant typed for a chain, size or figure in the one spelling a piece stores it in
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
        var stageId = filter.StageId;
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
            && (stageId == null || l.ProductionStageId == stageId)
            && (!withoutStage || l.ProductionStageId == null);
    }
}
