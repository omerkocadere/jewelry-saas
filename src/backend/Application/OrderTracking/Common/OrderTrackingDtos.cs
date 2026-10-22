using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>One piece of an order, with what the shop decided about its product.</summary>
/// <param name="ThumbnailUrl">The product's picture, small — null when the shop's store is not known yet.</param>
/// <param name="Fulfilment">From the catalogue: picked off the shelf or drawn for the order. Null when not decided.</param>
public sealed record TrackedOrderLineDto(
    int Id,
    int? CatalogProductId,
    string ProductName,
    string? ThumbnailUrl,
    string? ImageUrl,
    int Quantity,
    decimal UnitPrice,
    string? Personalization,
    string? Figure,
    string? ChainType,
    string? Size,
    string? Plating,
    string? StoneStyle,
    string? DesignTemplate,
    bool FontByImage,
    int? StageId,
    string? StageName,
    bool IsReadyToShip,
    CatalogFulfilment? Fulfilment,
    string? KindName,
    IReadOnlyList<LineOption> ExtraOptions
);

/// <summary>The stage an open order waits on: its least advanced piece's.</summary>
/// <param name="Name">Null when a piece has no stage yet — that piece is the least advanced.</param>
/// <param name="IsReadyToShip">Every piece is ready: the order waits only for the carrier.</param>
public sealed record TrackedOrderStageDto(string? Name, bool IsReadyToShip);

/// <summary>An order as the list shows it.</summary>
/// <param name="DelayDays">Shop days it has waited to go: from the day it was due to leave (its ship-after day, if later than the order) to its shipping — to today while it is still here. Null for a closed order whose leaving day the web shop did not say.</param>
/// <param name="Stage">The stage it waits on; null once it has left, or with no pieces.</param>
public sealed record TrackedOrderListItemDto(
    int Id,
    int Number,
    OrderChannel Channel,
    OrderKind Kind,
    TrackedOrderStatus Status,
    string? ExternalOrderNumber,
    DateTimeOffset OrderedAt,
    DateOnly? SpecialShipDate,
    bool IsUrgent,
    string CustomerName,
    string Phone,
    string City,
    string District,
    int CustomerOrderCount,
    decimal Total,
    OrderPaymentMethod? PaymentMethod,
    string? PaymentNote,
    string? Note,
    string? TrackingNumber,
    string? TrackingLink,
    int? DelayDays,
    TrackedOrderStageDto? Stage,
    IReadOnlyList<TrackedOrderLineDto> Lines
);

/// <summary>The shop called the customer.</summary>
public sealed record TrackedOrderCallDto(
    int Id,
    DateTimeOffset CalledAt,
    string? Note,
    DateOnly? CallBackOn,
    UserDisplay? CalledBy
);

/// <summary>One step of an order's timeline. Null <paramref name="By"/>: the web shop's sync.</summary>
public sealed record TrackedOrderEventDto(
    TrackedOrderEventKind Kind,
    DateTimeOffset At,
    string? Detail,
    UserDisplay? By
);

/// <summary>An order in full: everything on the list, and its address, notes, parcel, calls and timeline.</summary>
public sealed record TrackedOrderDetailDto(
    TrackedOrderListItemDto Order,
    bool IsManual,
    string AddressLine,
    string? GiftNote,
    string? CustomerNote,
    decimal ShippingFee,
    string? Carrier,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<TrackedOrderCallDto> Calls,
    IReadOnlyList<TrackedOrderEventDto> Events
);

/// <summary>A product of the catalogue: the web shop's half and the shop's half.</summary>
public sealed record CatalogProductDto(
    int Id,
    string Name,
    string? ThumbnailUrl,
    string? ImageUrl,
    decimal? Price,
    string? PersonalizationPrompt,
    bool IsActive,
    int? KindId,
    IReadOnlyList<int> GroupIds,
    CatalogFulfilment? Fulfilment,
    IReadOnlyList<CatalogVariant> Variants
);

public sealed record ProductGroupDto(int Id, int KindId, string Name, int SortOrder);

public sealed record ProductKindDto(int Id, string Name, int SortOrder, IReadOnlyList<ProductGroupDto> Groups);

public sealed record ProductionStageDto(int Id, string Name, int SortOrder, bool IsReadyToShip, bool IsActive);

/// <summary>Which line column a web-shop variant type fills, and how many catalogue products carry it.</summary>
public sealed record VariantMappingDto(int Id, string VariantTypeName, LineField Field, int ProductCount);

/// <summary>Where the sync stands.</summary>
/// <param name="IsConnected">The shop's ikas store is connected — the sync and the catalogue need it.</param>
/// <param name="ConnectionRefusedAt">When ikas refused the connection; the sync waits for the store to be connected again.</param>
public sealed record OrderTrackingStatusDto(
    bool IsConnected,
    DateOnly ImportFrom,
    DateTimeOffset? OrdersCheckedUntil,
    DateTimeOffset? CatalogSyncedAt,
    DateTimeOffset? ConnectionRefusedAt
);

/// <summary>Everything the panel's forms and its settings screen choose from, in one read.</summary>
public sealed record OrderTrackingSetupDto(
    IReadOnlyList<ProductKindDto> Kinds,
    IReadOnlyList<ProductionStageDto> Stages,
    IReadOnlyList<VariantMappingDto> Mappings,
    OrderTrackingStatusDto Status
);
