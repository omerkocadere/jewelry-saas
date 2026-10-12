using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;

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

    [LoggerMessage(LogLevel.Warning, "Screening card {CounterpartyId} on save failed; its next sale screens it")]
    private static partial void LogScreeningFailed(ILogger logger, Exception exception, int counterpartyId);
}
