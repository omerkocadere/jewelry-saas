using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>Screens a card when it is saved, so a match is waiting for the owner before the customer's first sale.</summary>
/// <remarks>Saving the card is not held — the card is not a transaction; the sale or the invoice it is used in is. A
/// screening that fails here is logged and dropped: the sale screens the card again.</remarks>
internal static partial class CardScreening
{
    public static async Task ScreenQuietlyAsync(
        IComplianceScreening screening,
        ILogger logger,
        int tenantId,
        int counterpartyId,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await screening.ScreenAsync(tenantId, counterpartyId, ScreeningTrigger.CardSaved, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogScreeningFailed(logger, exception, counterpartyId);
        }
    }

    /// <summary>Whether the card's name or numbers differ from what is about to be saved — the only edits the screening reads.</summary>
    /// <remarks>A box nobody typed in is "" on a form and null on a card that never had one: not a change of who it is.</remarks>
    public static bool IdentityDiffers(Counterparty card, string fullName, string? nationalId, string? taxNumber) =>
        card.FullName != fullName.Trim()
        || NumberOf(card.NationalId) != NumberOf(nationalId)
        || NumberOf(card.TaxNumber) != NumberOf(taxNumber);

    private static string? NumberOf(string? raw) => string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();

    [LoggerMessage(LogLevel.Warning, "Screening card {CounterpartyId} on save failed; its next sale screens it")]
    private static partial void LogScreeningFailed(ILogger logger, Exception exception, int counterpartyId);
}
