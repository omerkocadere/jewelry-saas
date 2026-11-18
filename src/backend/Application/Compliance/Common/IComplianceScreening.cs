using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Common;

/// <summary>Screens a card before a transaction with it goes through — today against MASAK's freeze list.</summary>
/// <remarks>The seam the sale, the card and the invoice call. It reaches the network, so a test hands in
/// <c>FakeScreening</c>, and a handler calls it outside any retried transaction. The card is the tenant's whose scope
/// the caller runs in.</remarks>
public interface IComplianceScreening
{
    /// <returns>Whether the card is held: the transaction must not go through until the owner decides, and the caller
    /// answers <c>ComplianceErrors.ApprovalRequired</c>.</returns>
    Task<bool> ScreenAsync(int counterpartyId, ScreeningTrigger trigger, CancellationToken cancellationToken);
}
