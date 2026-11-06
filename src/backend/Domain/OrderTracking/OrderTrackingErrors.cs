namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// Domain errors for the order-tracking panel (Sipariş Takip).
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
public static class OrderTrackingErrors
{
    // ─── Access ───────────────────────────────────────────────────────────────
    public static readonly Error ModuleNotEnabled = Error.Forbidden(
        "OrderTracking.Access.ModuleNotEnabled",
        "Order tracking is not enabled for this tenant's subscription plan."
    );

    // ─── Orders ───────────────────────────────────────────────────────────────
    public static readonly Error OrderNotFound = Error.NotFound(
        "OrderTracking.Order.NotFound",
        "The order was not found."
    );

    public static readonly Error LineNotFound = Error.NotFound(
        "OrderTracking.Order.LineNotFound",
        "The line was not found on this order."
    );

    /// <summary>
    /// What only a WhatsApp order has, asked of a web order: being deleted (it stays in ikas, and the sync takes a row
    /// that is gone again as soon as ikas changes the order — say, when the tenant cancels it there), its
    /// customer record set right, or its gift note changed with the tenant's terms rather than in the "Güncelle" form,
    /// which marks the order.
    /// </summary>
    public static readonly Error ChannelOwned = Error.Conflict(
        "OrderTracking.Order.ChannelOwned",
        "A web order is not deleted, its customer is not corrected from another order, and its gift note changes only in the edit form."
    );

    public static readonly Error Cancelled = Error.Conflict("OrderTracking.Order.Cancelled", "The order is cancelled.");

    /// <summary>
    /// A cancel reason named like one of the system's own ("ikas'ta iptal edildi") would read as it: the list's filter and
    /// the report name a reason by its words, and those words are the system's.
    /// </summary>
    public static readonly Error SystemReasonName = Error.Validation(
        "OrderTracking.Choice.SystemReasonName",
        "This name is one of the system's own cancel reasons."
    );

    /// <summary>What is left to collect at the door is part of the order's total: more than the total is more than was ever owed.</summary>
    public static readonly Error RemainingAboveTotal = Error.Validation(
        "OrderTracking.Order.RemainingAboveTotal",
        "What is left to collect cannot exceed the order's total."
    );

    /// <summary>Nothing left to collect is 0; a negative amount is owed to nobody.</summary>
    public static readonly Error RemainingBelowZero = Error.Validation(
        "OrderTracking.Order.RemainingBelowZero",
        "What is left to collect cannot be negative."
    );

    /// <summary>The amount left to collect is a bank-transfer WhatsApp order's: a web order never holds one, nor does an order paid any other way.</summary>
    public static readonly Error RemainingOnlyForTransfer = Error.Conflict(
        "OrderTracking.Order.RemainingOnlyForTransfer",
        "Only a WhatsApp order paid by bank transfer has an amount left to collect."
    );

    // ─── DHL's shipment export ────────────────────────────────────────────────
    /// <summary>One DHL parcel per order: a second one for an order that holds one waits for a person.</summary>
    public static readonly Error DhlOrderHasParcel = Error.Conflict(
        "OrderTracking.Dhl.OrderHasParcel",
        "This order already holds a DHL parcel."
    );

    /// <summary>A parcel DHL's export wrote is read-only in "Kargo bilgisi": "Eşleşmeyi kaldır" is the way to change it.</summary>
    public static readonly Error DhlParcelLocked = Error.Conflict(
        "OrderTracking.Dhl.ParcelLocked",
        "This parcel came from DHL's export; undo the match instead."
    );

    /// <summary>"Eşleşmeyi kaldır" on an order DHL's export never tied a parcel to — or one already undone.</summary>
    public static readonly Error DhlNoParcel = Error.Conflict(
        "OrderTracking.Dhl.NoParcel",
        "This order holds no DHL parcel."
    );

    /// <summary>A row of DHL's export without a tracking number is no parcel: nothing keys it, and no order can hold it.</summary>
    public static readonly Error DhlParcelIncomplete = Error.Validation(
        "OrderTracking.Dhl.ParcelIncomplete",
        "This DHL row has no tracking number."
    );

    /// <summary>The upload is no workbook, or one without DHL's "GONDERI TARIHI" / "GONDERI NO" header row.</summary>
    public static readonly Error DhlUnreadable = Error.Validation(
        "OrderTracking.Dhl.Unreadable",
        "The file is not DHL's shipment report."
    );

    /// <summary>An upload while the owner has DHL's export turned off.</summary>
    public static readonly Error DhlOff = Error.Conflict(
        "OrderTracking.Dhl.Off",
        "DHL's export is turned off for this business."
    );

    /// <summary>The parcel is not one of the tenant's — an id that is another's, or that never was.</summary>
    public static readonly Error DhlParcelNotFound = Error.NotFound(
        "OrderTracking.Dhl.ParcelNotFound",
        "The DHL parcel was not found."
    );

    /// <summary>Taking DHL's amount as the order's remainder is for one order, paid by bank transfer: only it has a remainder.</summary>
    public static readonly Error DhlTakeAmountNeedsOneTransfer = Error.Validation(
        "OrderTracking.Dhl.TakeAmountNeedsOneTransfer",
        "DHL's amount can be taken as the amount left to collect only for exactly one order paid by bank transfer."
    );

    /// <summary>Another upload, tie or untie of the tenant's DHL parcels still runs after a short wait: ask again.</summary>
    public static readonly Error DhlBusy = Error.Conflict(
        "OrderTracking.Dhl.Busy",
        "Another DHL upload or match is still running for this business. Try again in a moment."
    );

    /// <summary>A parcel is set aside only while it waits: one tied to orders is untied first.</summary>
    public static readonly Error DhlParcelNotWaiting = Error.Conflict(
        "OrderTracking.Dhl.ParcelNotWaiting",
        "Only a parcel that waits for a person can be set aside."
    );

    /// <summary>Only a parcel that was set aside can be taken back.</summary>
    public static readonly Error DhlParcelNotDismissed = Error.Conflict(
        "OrderTracking.Dhl.ParcelNotDismissed",
        "This parcel was not set aside."
    );

    /// <summary>
    /// The list a person confirmed is not the list now: an upload landed, or a colleague acted, while the dialog was open.
    /// Nothing was changed; the list is read again.
    /// </summary>
    public static readonly Error DhlSelectionChanged = Error.Conflict(
        "OrderTracking.Dhl.SelectionChanged",
        "The list changed while you were deciding. Nothing was changed; look at it again."
    );

    // ─── Calls ────────────────────────────────────────────────────────────────
    /// <summary>A call that leaves the call-back as it is changes nothing but its row, so the row must say something.</summary>
    public static readonly Error CallEmpty = Error.Validation(
        "OrderTracking.Call.Empty",
        "A call that leaves the call-back as it is must say something."
    );

    public static readonly Error CallBackDayMissing = Error.Validation(
        "OrderTracking.Call.DayMissing",
        "Setting the call-back needs a day."
    );

    public static readonly Error CallNotFound = Error.NotFound(
        "OrderTracking.Call.NotFound",
        "The call was not found on this order."
    );

    /// <summary>A call is taken out by the one who logged it, or by the tenant's owner — not by another member of the staff.</summary>
    public static readonly Error CallNotYours = Error.Forbidden(
        "OrderTracking.Call.NotYours",
        "Only the one who logged a call, or the tenant's owner, may delete it."
    );

    public static readonly Error CustomerChangeUnstated = Error.Conflict(
        "OrderTracking.Order.CustomerChangeUnstated",
        "The customer has other orders: say whether their details are being corrected or the order is another customer's."
    );

    public static readonly Error CustomerNotFound = Error.NotFound(
        "OrderTracking.Customer.NotFound",
        "The customer was not found."
    );

    public static readonly Error CustomerExists = Error.Conflict(
        "OrderTracking.Customer.Exists",
        "A customer with this phone and name is already recorded."
    );

    /// <summary>A WhatsApp customer is never recorded without a number — a resend of a web order that has none waits.</summary>
    public static readonly Error PhoneMissing = Error.Conflict(
        "OrderTracking.Customer.PhoneMissing",
        "This order has no phone number the customer can be recorded by."
    );

    /// <summary>Two records merged keep both notes; together past the limit, the tenant shortens one first.</summary>
    public static readonly Error NotesTooLongToMerge = Error.Conflict(
        "OrderTracking.Customer.NotesTooLongToMerge",
        "The two customers' notes do not fit together; shorten one before merging."
    );

    public static readonly Error CustomerHasOrders = Error.Conflict(
        "OrderTracking.Customer.HasOrders",
        "The customer has orders; merge the record into the right customer instead."
    );

    public static readonly Error NotCancelled = Error.Conflict(
        "OrderTracking.Order.NotCancelled",
        "Only a cancelled order can be deleted."
    );

    public static readonly Error NotCancelledToReopen = Error.Conflict(
        "OrderTracking.Order.NotCancelledToReopen",
        "Only a cancelled order can be reopened."
    );

    /// <summary>The web shop cancelled the order too: reopened here, the sync's next turn would cancel it again.</summary>
    public static readonly Error ChannelCancelled = Error.Conflict(
        "OrderTracking.Order.ChannelCancelled",
        "The web shop has cancelled this order too, so it stays cancelled."
    );

    public static readonly Error HasCopies = Error.Conflict(
        "OrderTracking.Order.HasCopies",
        "A resend or a repair was made from this order; it cannot be deleted."
    );

    public static readonly Error NotOpen = Error.Conflict(
        "OrderTracking.Order.NotOpen",
        "The order has gone out; its pieces are past production."
    );

    public static readonly Error NotReturned = Error.Conflict(
        "OrderTracking.Order.NotReturned",
        "Only an order that came back can be sent again."
    );

    public static readonly Error AlreadyResent = Error.Conflict(
        "OrderTracking.Order.AlreadyResent",
        "This returned order has been sent again already."
    );

    public static readonly Error NotDelivered = Error.Conflict(
        "OrderTracking.Order.NotDelivered",
        "Only a delivered order can be sent for repair."
    );

    // ─── Catalogue and lookups ────────────────────────────────────────────────
    public static readonly Error ProductNotFound = Error.NotFound(
        "OrderTracking.Catalog.ProductNotFound",
        "The product was not found in the catalogue."
    );

    public static readonly Error KindNotFound = Error.NotFound(
        "OrderTracking.Catalog.KindNotFound",
        "The kind was not found."
    );

    public static readonly Error GroupNotFound = Error.NotFound(
        "OrderTracking.Catalog.GroupNotFound",
        "The group was not found."
    );

    public static readonly Error KindInUse = Error.Conflict(
        "OrderTracking.Catalog.KindInUse",
        "Products or groups still use this kind."
    );

    public static readonly Error GroupInUse = Error.Conflict(
        "OrderTracking.Catalog.GroupInUse",
        "Products still use this group."
    );

    public static readonly Error StageNotFound = Error.NotFound(
        "OrderTracking.Stage.NotFound",
        "The production stage was not found."
    );

    public static readonly Error ChoiceNotFound = Error.NotFound(
        "OrderTracking.Choice.NotFound",
        "The entry of the list was not found."
    );

    /// <summary>A cancel reason or payment note an order holds is turned off, never deleted: the order still reads it.</summary>
    public static Error ChoiceInUse(int orders) =>
        Error.Conflict(
            "OrderTracking.Choice.InUse",
            "{0} order(s) hold this entry; turn it off instead of deleting it.",
            orders
        );

    /// <summary>A cancel is picked from the list of reasons, so one stays in use: the last cannot be turned off or deleted.</summary>
    public static readonly Error LastCancelReason = Error.Conflict(
        "OrderTracking.Choice.LastCancelReason",
        "At least one cancel reason must stay in use: a cancel is picked from the list."
    );

    /// <summary>A stage a piece stands on is turned off ("Kullanımda"), never deleted: the piece still reads where it is.</summary>
    public static Error StageInUse(int pieces) =>
        Error.Conflict(
            "OrderTracking.Stage.InUse",
            "{0} piece(s) stand on this stage; turn it off instead of deleting it.",
            pieces
        );

    public static readonly Error MappingNotFound = Error.NotFound(
        "OrderTracking.Mapping.NotFound",
        "The variant mapping was not found."
    );

    public static readonly Error DuplicateName = Error.Conflict(
        "OrderTracking.Lookup.DuplicateName",
        "Another entry already has this name."
    );
}
