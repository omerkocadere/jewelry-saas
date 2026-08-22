namespace KuyumSmart.Domain.Customers;

/// <summary>
/// Puts a typed-in phone number into the one form the shop stores it in.
/// </summary>
/// <remarks>
/// <para>The phone number is how a counter finds a returning customer, and the unique index on it is
/// what stops one person existing twice. That index compares stored text — so without a canonical
/// form, <c>0532 111 22 33</c>, <c>05321112233</c> and <c>+90 532 111 22 33</c> are three customers
/// with a third of the history each, and the shop finds out when someone denies a debt that is
/// sitting on another card.</para>
///
/// <para>Turkish numbers become the eleven-digit <c>0XXXXXXXXXX</c> form the counter dictates aloud.
/// Anything unrecognisable keeps its digits as typed: guessing a country code for a foreign customer
/// would merge two people who are not the same.</para>
/// </remarks>
public static class PhoneNumbers
{
    /// <summary>Country code, without any prefix.</summary>
    private const string TurkeyCode = "90";

    /// <summary>Subscriber digits after the trunk zero — <c>532 111 22 33</c>.</summary>
    private const int SubscriberLength = 10;

    /// <summary>The stored form: trunk zero plus the subscriber digits.</summary>
    private const int LocalLength = SubscriberLength + 1;

    /// <summary>
    /// The canonical form of <paramref name="value"/>, or <c>null</c> when it holds no digits.
    /// </summary>
    /// <remarks>
    /// Blank comes back as <c>null</c> rather than <c>""</c> on purpose: the unique index is filtered
    /// on <c>NOT NULL</c>, and an empty string would let exactly one customer have "no phone number".
    /// Idempotent — the value is written on create and re-read on every save.
    /// </remarks>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var international = value.AsSpan().TrimStart().StartsWith("+");
        var digits = string.Concat(value.Where(char.IsAsciiDigit));

        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            international = true;
            digits = digits[2..];
        }

        if (digits.Length == 0)
            return null;

        // +90 532 …, 90 532 …, 0090 532 … — all the same subscriber.
        if (digits.Length == TurkeyCode.Length + SubscriberLength && digits.StartsWith(TurkeyCode, StringComparison.Ordinal))
            return string.Concat("0", digits.AsSpan(TurkeyCode.Length));

        if (digits.Length == LocalLength && digits[0] == '0')
            return digits;

        // Dictated without the trunk zero, the way people say their own number.
        if (digits.Length == SubscriberLength && digits[0] != '0')
            return string.Concat("0", digits);

        return international ? string.Concat("+", digits) : digits;
    }
}
