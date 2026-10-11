namespace KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;

/// <summary>What an invoice prefix numbers, as PayFlex types it.</summary>
internal enum PayFlexPrefixKind
{
    /// <summary>Nothing an invoice from here is numbered from — a despatch note's prefix, one PayFlex gave no type for, or an e-Arşiv one whose sub-type says neither kind.</summary>
    Other = 0,

    /// <summary>e-Fatura invoices.</summary>
    EInvoice = 1,

    /// <summary>e-Arşiv invoices of internet sales — an online order's.</summary>
    InternetEArchive = 2,

    /// <summary>e-Arşiv invoices of normal sales — a sale rung up at the counter.</summary>
    CounterEArchive = 3,
}

/// <summary>Reads a prefix's kind off PayFlex's own labels for it (<c>GetPrefix</c>).</summary>
/// <remarks>
/// PayFlex types its prefixes in Turkish: "E-Arşiv Ön Eki" with a sub-type "Normal Satış" or "Internet Satış", or
/// "E-Fatura Ön Eki" (live service, 2026-10-01). It keeps the two e-Arşiv kinds apart for good: an invoice numbered from
/// the other kind is refused when it is sent ("Belge ön eki bulunamadı").
/// </remarks>
internal static class PayFlexPrefixKinds
{
    public static PayFlexPrefixKind Of(string? prefixType, string? subPrefixType)
    {
        var type = Folded(prefixType);

        // The archive first: its label may carry the word "fatura" as well.
        if (type.Contains("arsiv"))
        {
            // Each e-Arşiv kind by its own word, never one as whatever the other is not: a sub-type missing or unheard of
            // numbers neither until PayFlex says which, and the account is refused before it is saved rather than every
            // fiş invoice at send.
            return Folded(subPrefixType) switch
            {
                var subType when subType.Contains("internet") => PayFlexPrefixKind.InternetEArchive,
                var subType when subType.Contains("normal") => PayFlexPrefixKind.CounterEArchive,
                _ => PayFlexPrefixKind.Other,
            };
        }

        return type.Contains("fatura") ? PayFlexPrefixKind.EInvoice : PayFlexPrefixKind.Other;
    }

    /// <summary>PayFlex's Turkish label folded for matching: lower case, Turkish letters to their plain ones.</summary>
    private static string Folded(string? label) => (label ?? string.Empty).FoldDiacritics();
}
