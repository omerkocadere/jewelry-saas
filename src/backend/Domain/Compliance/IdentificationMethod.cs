namespace KuyumSmart.Domain.Compliance;

/// <summary>How the identity was recorded and the signature (md. 6/1 "imza örneği") taken. Stored as int; only appended.</summary>
public enum IdentificationMethod
{
    /// <summary>The seller typed the fields from the document; the customer signed on the screen. Evidence: the drawn signature.</summary>
    SignedOnScreen = 1,

    /// <summary>The seller typed the fields; the customer wet-signed the form printed with them. Evidence: a photo of that form.</summary>
    PrefilledFormSigned = 2,

    /// <summary>The customer filled in and signed a blank form by hand; only the name and the TCKN/VKN were typed.
    /// Evidence: a photo of that form — md. 6/2 accepts an image of the information in place of recording it.</summary>
    HandwrittenForm = 3,
}
