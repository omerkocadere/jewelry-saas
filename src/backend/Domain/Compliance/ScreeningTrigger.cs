namespace KuyumSmart.Domain.Compliance;

/// <summary>What made a card be screened. Stored as int; members only appended.</summary>
public enum ScreeningTrigger
{
    SaleCompletion = 1,
    CardSaved = 2,
    InvoiceIssue = 3,

    /// <summary>The list changed and the card has an open balance — no sale involved.</summary>
    ListChanged = 4,

    /// <summary>A collection or a payment posted to the card's current account by hand.</summary>
    CurrentAccountEntry = 5,

    /// <summary>Goods bought by weight from the card — a workshop or a wholesaler.</summary>
    StockPurchase = 6,
}
