namespace KuyumSmart.Domain.Counterparties;

/// <summary>The checks on the numbers a person or a company is known by: the TC Kimlik No (eleven digits, the first not
/// zero, the last two check digits) and the Vergi Kimlik No (ten digits, the last a check digit).</summary>
public static class TurkishIdNumber
{
    public static bool IsValid(string? number)
    {
        if (number is not { Length: 11 } || !number.All(char.IsAsciiDigit) || number[0] == '0')
            return false;

        var d = number.Select(c => c - '0').ToArray();
        var odd = d[0] + d[2] + d[4] + d[6] + d[8];
        var even = d[1] + d[3] + d[5] + d[7];
        var tenth = (((odd * 7) - even) % 10 + 10) % 10;
        var eleventh = d[..10].Sum() % 10;
        return d[9] == tenth && d[10] == eleventh;
    }

    /// <summary>The vergi kimlik no check, as the Revenue Administration publishes it. A leading zero is a digit here.</summary>
    public static bool IsValidVkn(string? number)
    {
        if (number is not { Length: 10 } || !number.All(char.IsAsciiDigit))
            return false;

        var d = number.Select(c => c - '0').ToArray();
        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            var tmp = (d[i] + (9 - i)) % 10;
            var p = tmp * (1 << (9 - i)) % 9;
            if (tmp != 0 && p == 0)
                p = 9;
            sum += p;
        }

        return (10 - (sum % 10)) % 10 == d[9];
    }

    /// <summary>What a card's tax number may be: a VKN, or the TCKN a sole proprietor is taxed under.</summary>
    public static bool IsValidTaxNumber(string? number) => IsValidVkn(number) || IsValid(number);
}
