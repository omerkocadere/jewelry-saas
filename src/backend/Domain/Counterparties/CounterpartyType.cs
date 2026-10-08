namespace KuyumSmart.Domain.Counterparties;

/// <summary>Whether a customer card is a person or a company.</summary>
/// <remarks>
/// Drives which identity field the invoice layer will need — a national ID for a person, a tax
/// number and office for a company.
/// </remarks>
public enum CounterpartyType
{
    Individual = 0,
    Corporate = 1,
}
