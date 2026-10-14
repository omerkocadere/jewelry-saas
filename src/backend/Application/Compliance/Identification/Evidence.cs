using System.Buffers.Text;

namespace KuyumSmart.Application.Compliance.Identification;

/// <summary>The signature image or the form's photo a verification keeps, as it travels: base64, perhaps behind a data-URL prefix.</summary>
internal static class Evidence
{
    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";
    public const string Pdf = "application/pdf";

    public static readonly IReadOnlyList<string> AllowedTypes = [Png, Jpeg, Pdf];

    /// <summary>The base64 itself: a <c>data:…;base64,</c> prefix is dropped.</summary>
    private static bool TryTextOf(string? evidence, out ReadOnlySpan<char> text)
    {
        text = default;
        if (string.IsNullOrWhiteSpace(evidence))
            return false;

        text = evidence.AsSpan();
        if (!text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return true;

        var comma = text.IndexOf(',');
        if (comma < 0)
            return false;

        text = text[(comma + 1)..];
        return true;
    }

    /// <summary>
    /// Whether this is base64 of the declared type and no larger than <paramref name="maxBytes"/> — answered from the text,
    /// without decoding it: the size is read off the base64 and only its first few bytes are decoded for the type. A string of
    /// tens of megabytes is refused before anything is allocated for it.
    /// </summary>
    public static bool IsAcceptable(string? evidence, string? contentType, int maxBytes)
    {
        if (!TryTextOf(evidence, out var text) || !Base64.IsValid(text, out var size) || size is 0 || size > maxBytes)
            return false;

        // Eight characters are six bytes: more than the longest magic number here.
        Span<byte> head = stackalloc byte[6];
        return text.Length >= 8
            && Convert.TryFromBase64Chars(text[..8], head, out var read)
            && MatchesType(head[..read], contentType);
    }

    /// <summary>The bytes, or <c>false</c> for something that is not base64. A <c>data:…;base64,</c> prefix is dropped.</summary>
    public static bool TryDecode(string? evidence, out byte[] bytes)
    {
        bytes = [];
        if (!TryTextOf(evidence, out var text) || !Base64.IsValid(text, out var size))
            return false;

        // The text says how long it decodes to, so the megabytes are allocated once and not copied.
        var buffer = new byte[size];
        if (!Convert.TryFromBase64Chars(text, buffer, out var written) || written != size)
            return false;

        bytes = buffer;
        return true;
    }

    /// <summary>The bytes of evidence the validator has already accepted.</summary>
    public static byte[] Decode(string evidence) =>
        TryDecode(evidence, out var bytes) ? bytes : throw new FormatException("The evidence is not base64.");

    /// <summary>The file extension of a kept type: what a download of the evidence is named.</summary>
    public static string ExtensionOf(string contentType) =>
        contentType switch
        {
            Png => "png",
            Jpeg => "jpg",
            Pdf => "pdf",
            _ => throw new ArgumentOutOfRangeException(nameof(contentType), "Evidence is kept as png, jpeg or pdf."),
        };

    /// <summary>Whether the first bytes say what the declared type says (the PNG, JPEG and PDF magic numbers).</summary>
    public static bool MatchesType(ReadOnlySpan<byte> bytes, string? contentType) =>
        contentType switch
        {
            Png => bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]),
            Jpeg => bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
            Pdf => bytes.StartsWith((ReadOnlySpan<byte>)[0x25, 0x50, 0x44, 0x46]),
            _ => false,
        };
}
