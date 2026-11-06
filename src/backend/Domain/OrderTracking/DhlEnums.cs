namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// Where DHL says a parcel is, read from its shipment export (<see cref="DhlParcel.StepOf"/>) — finer than the order's
/// status, which is Kargoda for every step but the last two: the list's "who do I call today" filter reads these.
/// </summary>
public enum CarrierStep
{
    /// <summary>"Transfer Aşamasında" / Yolda — and any sentence DHL writes that is not known yet.</summary>
    InTransit = 1,

    /// <summary>"Varış Birimine Ulaştı" / Şubede.</summary>
    AtBranch = 2,

    /// <summary>"Alıcı Adresine Yönlendirildi" / Kuryede.</summary>
    OutForDelivery = 3,

    /// <summary>"Teslim Edilemedi" / Devir — the courier found no one, or was refused: the customer is to be called.</summary>
    Undelivered = 4,

    /// <summary>"Geri Geliyor" / İade, not yet back at the sender.</summary>
    ComingBack = 5,

    /// <summary>"Teslim Edildi" / Teslim.</summary>
    Delivered = 6,

    /// <summary>"Geri Geliyor" / İade with the day the return reached the sender (<c>IADE TESLIM TARIHI</c>).</summary>
    Returned = 7,
}

/// <summary>Why a parcel of DHL's export waits for a person instead of tying itself to an order.</summary>
public enum DhlWaitReason
{
    /// <summary>No order passed the rules — none, or more than one.</summary>
    NoOrder = 1,

    /// <summary>Its ikas order holds another tracking number (<see cref="DhlParcel.WaitOrderId"/>).</summary>
    OrderHasOtherNumber = 2,

    /// <summary>Its order already holds another DHL parcel (<see cref="DhlParcel.WaitOrderId"/>): one parcel per order.</summary>
    OrderHasParcel = 3,

    /// <summary>
    /// A person took it off its order ("Eşleşmeyi kaldır", <see cref="DhlParcel.Untied"/>): no rule ties it again — not the
    /// ikas number, not name, city and amount, not its tracking number on an order — only a person does.
    /// </summary>
    UntiedByHand = 4,

    /// <summary>
    /// A person set it aside ("Yok say", <see cref="DhlParcel.Dismiss"/>): it waits for no one — it is in no waiting list, no
    /// rule ties it, an upload only brings its news — until a person ties it or takes it back
    /// (<see cref="DhlParcel.Restore"/>). Kept, never deleted: the report carries the parcel again with every upload, and a
    /// parcel the table did not remember would come back as waiting.
    /// </summary>
    Dismissed = 5,
}
