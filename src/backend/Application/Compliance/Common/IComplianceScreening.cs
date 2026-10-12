using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Common;

/// <summary>Screens a card before a transaction with it goes through — today against MASAK's freeze list.</summary>
/// <remarks>The seam the sale, the card and the invoice call. It reaches the network, so a test hands in
/// <c>FakeScreening</c>, and a handler calls it outside any retried transaction.</remarks>
public interface IComplianceScreening
{
    Task<ScreeningVerdict> ScreenAsync(
        int tenantId,
        int counterpartyId,
        ScreeningTrigger trigger,
        CancellationToken cancellationToken
    );
}

/// <param name="Held">The transaction must not go through until the owner decides — the caller answers
/// <c>ComplianceErrors.ApprovalRequired</c>.</param>
public sealed record ScreeningVerdict(bool Held)
{
    public static readonly ScreeningVerdict Clear = new(false);
}
