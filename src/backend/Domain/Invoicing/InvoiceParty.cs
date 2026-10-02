namespace KuyumSmart.Domain.Invoicing;

/// <summary>
/// How an invoice reads a party — seller, buyer or carrier — from its tax number and name. One rule, so the e-invoice
/// and the demo's PDF never disagree on who is a person or what their name is.
/// </summary>
public static class InvoiceParty
{
    /// <summary>Eleven digits are a person's TCKN — a sole trader's too; ten are a company's VKN.</summary>
    public static bool IsPerson(string taxNumber) => taxNumber.Length == 11;

    /// <summary>The scheme the number goes under: TCKN or VKN.</summary>
    public static string SchemeOf(string taxNumber) => IsPerson(taxNumber) ? "TCKN" : "VKN";

    /// <summary>A person's full name split at its last space; "-" for a family name it does not have.</summary>
    public static (string First, string Family) SplitName(string fullName)
    {
        var split = fullName.LastIndexOf(' ');
        return split > 0 ? (fullName[..split], fullName[(split + 1)..]) : (fullName, "-");
    }
}
