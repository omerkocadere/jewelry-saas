namespace KuyumSmart.Domain.Customers;

/// <summary>How a conversation with a customer happened.</summary>
public enum CustomerNoteKind
{
    Visit = 0,
    Call = 1,
    Whatsapp = 2,
    Other = 3,
}
