using PhoneNumbers;

namespace KuyumSmart.Domain.Counterparties;

/// <summary>
/// Stores a phone number as E.164 — <c>+905321112233</c>.
/// </summary>
/// <remarks>
/// The unique index compares stored text, so the tenant needs one canonical form or <c>0532 111 22 33</c>
/// and <c>+90 532 111 22 33</c> are two customers with half the history each. E.164 is the only form
/// that is canonical across countries, which is also what makes a London number an ordinary row.
/// Parsing is Google's libphonenumber: every country's rules differ and change, and a local copy goes
/// stale silently.
/// </remarks>
public static class CounterpartyPhoneNumber
{
    /// <summary>Where a number typed without a country code belongs. A foreign one carries its own <c>+</c>.</summary>
    private const string DefaultRegion = "TR";

    private static readonly PhoneNumberUtil Util = PhoneNumberUtil.GetInstance();

    /// <summary>
    /// The E.164 form of <paramref name="value"/>, or <c>null</c> when nothing was typed. Returns
    /// <c>false</c> when what was typed is a real number nowhere — the validator turns that into a
    /// field error rather than storing a number nobody can dial.
    /// </summary>
    /// <remarks>
    /// Blank yields <c>null</c>, never <c>""</c>: the unique index is filtered on <c>NOT NULL</c>.
    /// </remarks>
    public static bool TryNormalize(string? value, out string? e164)
    {
        e164 = null;

        if (string.IsNullOrWhiteSpace(value))
            return true;

        try
        {
            var parsed = Util.Parse(value, DefaultRegion);

            // Parse accepts anything merely shaped like a number; IsValidNumber knows the real ranges.
            if (!Util.IsValidNumber(parsed))
                return false;

            e164 = Util.Format(parsed, PhoneNumberFormat.E164);
            return true;
        }
        catch (NumberParseException)
        {
            return false;
        }
    }

    /// <summary>The digits a stored number is searched by.</summary>
    /// <remarks>
    /// Half a number cannot be parsed, so search works on digits. The trunk zero is dropped because
    /// the stored form has none — left in, a counter typing <c>0532</c> would match nothing.
    /// </remarks>
    public static string? ToSearchDigits(string? term)
    {
        var digits = string.Concat((term ?? "").Where(char.IsAsciiDigit));

        if (digits.Length == 0)
            return null;

        return digits[0] == '0' ? digits[1..] : digits;
    }
}
