namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// A customer the tenant talks to on WhatsApp — "WhatsApp müşterileri". The same phone and the same name are the same
/// person (<see cref="Key"/>, Ünal Bey: "telefon numarası, isim … aynıysa aynı kişidir"); the same phone with another
/// name is someone else. Every WhatsApp order points at one (<see cref="TrackedOrder.CustomerId"/>) and keeps its own
/// copy of the name, phone and address — the parcel's label. A web order's customer is the web shop's and is not here.
/// </summary>
public sealed class WhatsAppCustomer : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NoteMaxLength = 2000;

    public int TenantId { get; set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>E.164 when the number reads as one, else as typed — the order form's rule, so every order has one.</summary>
    public string Phone { get; private set; } = string.Empty;

    /// <summary>The last address — offered to the next order. Null until an order or the tenant gives one.</summary>
    public string? City { get; private set; }

    public string? District { get; private set; }

    public string? AddressLine { get; private set; }

    /// <summary>
    /// When the address became the customer's: the order date of the order it came from, or the moment the tenant typed it.
    /// An order older than that does not replace it — an order typed today from last week's chat holds last week's door.
    /// </summary>
    public DateTimeOffset? AddressAt { get; private set; }

    /// <summary>The phone and the folded name, as <see cref="TrackedOrder.KeyOf"/> — one record per key in a tenant.</summary>
    public string Key { get; private set; } = string.Empty;

    public string SearchKey { get; private set; } = string.Empty;

    public string PhoneSearchKey { get; private set; } = string.Empty;

    /// <summary>The tenant's note on the customer — "kapıda ödeme istemez, havale ister" — seen while typing their orders.</summary>
    public string? Note { get; private set; }

    private WhatsAppCustomer() { }

    public static WhatsAppCustomer Create(string name, string phone)
    {
        var customer = new WhatsAppCustomer();
        customer.Rename(name, phone);
        return customer;
    }

    /// <summary>Another spelling, another number: the record re-keyed. The orders follow by the caller's hand.</summary>
    public void Rename(string name, string phone)
    {
        Name = OrderText.Clean(name, TrackedOrder.NameMaxLength) ?? string.Empty;
        Phone = OrderText.Clean(phone, TrackedOrder.PhoneMaxLength) ?? string.Empty;
        Key = TrackedOrder.KeyOf(Name, Phone);
        SearchKey = TrackedOrder.NameSearchKeyOf(Name);
        PhoneSearchKey = TrackedOrder.PhoneSearchKeyOf(Phone);
    }

    public void SetNote(string? note) => Note = OrderText.Clean(note, NoteMaxLength);

    /// <summary>
    /// Two records of one person became this one: what the tenant wrote on the other is kept under this one's. Never cut —
    /// two notes that do not fit together are refused, for the tenant to shorten one.
    /// </summary>
    public Result TakeNoteOf(WhatsAppCustomer other)
    {
        if (other.Note is null || other.Note == Note)
            return Result.Success();
        var joined = Note is null ? other.Note : Note + "\n" + other.Note;
        if (joined.Length > NoteMaxLength)
            return Result.Failure(OrderTrackingErrors.NotesTooLongToMerge);
        SetNote(joined);
        return Result.Success();
    }

    /// <summary>The address the tenant typed for the customer: the newest there is.</summary>
    public void SetAddress(string? city, string? district, string? addressLine, DateTimeOffset at)
    {
        City = OrderText.Clean(city, TrackedOrder.PlaceMaxLength);
        District = OrderText.Clean(district, TrackedOrder.PlaceMaxLength);
        AddressLine = OrderText.Clean(addressLine, TrackedOrder.AddressMaxLength);
        AddressAt = at;
    }

    /// <summary>Whether the address held is this order's — the one it gave.</summary>
    public bool HasAddressOf(TrackedOrder order) =>
        AddressAt == order.OrderedAt
        && City == order.City
        && District == order.District
        && AddressLine == order.AddressLine;

    /// <summary>No address — the order that gave it has gone, and none is left to give another.</summary>
    public void ForgetAddress()
    {
        City = null;
        District = null;
        AddressLine = null;
        AddressAt = null;
    }

    /// <summary>An order's address, when the order is no older than the address held. Answers whether it was taken.</summary>
    public bool TakeAddressOf(TrackedOrder order)
    {
        if (AddressAt is { } at && order.OrderedAt < at)
            return false;

        City = order.City;
        District = order.District;
        AddressLine = order.AddressLine;
        AddressAt = order.OrderedAt;
        return true;
    }
}
