namespace KuyumSmart.Domain.Counterparties;

/// <summary>How a conversation with a customer happened.</summary>
public enum CounterpartyNoteKind
{
    Visit = 0,
    Call = 1,
    Whatsapp = 2,
    Other = 3,
}
