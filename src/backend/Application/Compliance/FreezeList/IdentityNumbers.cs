using System.Text.RegularExpressions;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>The Turkish identity and tax numbers in a text: whole runs of ten (VKN) or eleven (TCKN) digits.</summary>
/// <remarks>
/// <para>MASAK's identity column is free text — <c>76501031676/0471903308</c>, a passport paragraph, a Chinese ID of
/// eighteen digits. A run of exactly ten or eleven digits is taken as it stands.</para>
/// <para><b>A longer run is taken only if it is whole Turkish numbers written together.</b> Twelve domestic freezes publish
/// a T.C. number and a tax number as one 21-digit run (<c>113396573080680564895</c>). Such a run is cut into ten- and
/// eleven-digit pieces, and it counts only if <i>every</i> piece passes its official check digits — which is what keeps an
/// eighteen-digit Chinese ID, a thirteen-digit passport or a run that merely has the right length out of the index.</para>
/// </remarks>
public static partial class IdentityNumbers
{
    /// <summary>Longer than any two numbers written together: a run this long is a paragraph's worth of something else.</summary>
    private const int LongestRunRead = 33;

    public static IReadOnlySet<string> In(string? text)
    {
        var numbers = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text))
            return numbers;

        foreach (var digits in DigitRun().Matches(text).Select(run => run.Value))
        {
            if (digits.Length is 10 or 11)
                numbers.Add(digits);
            else if (digits.Length <= LongestRunRead)
                foreach (var piece in WholeNumbersIn(digits))
                    numbers.Add(piece);
        }

        return numbers;
    }

    /// <summary>The numbers a card carries, digits only — the TCKN of a person, the VKN of a company.</summary>
    public static IReadOnlySet<string> OfCard(string? nationalId, string? taxNumber)
    {
        var numbers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in new[] { nationalId, taxNumber })
        {
            var digits = new string((raw ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
            if (digits.Length is 10 or 11)
                numbers.Add(digits);
        }

        return numbers;
    }

    /// <summary>The pieces of every way <paramref name="digits"/> cuts into valid TCKNs and VKNs with nothing left over.</summary>
    private static IEnumerable<string> WholeNumbersIn(string digits)
    {
        var pieces = new HashSet<string>(StringComparer.Ordinal);
        Cut(digits, []);
        return pieces;

        void Cut(string rest, List<string> taken)
        {
            if (rest.Length == 0)
            {
                pieces.UnionWith(taken);
                return;
            }

            foreach (var (size, valid) in Sizes)
            {
                if (rest.Length < size || !valid(rest[..size]))
                    continue;

                taken.Add(rest[..size]);
                Cut(rest[size..], taken);
                taken.RemoveAt(taken.Count - 1);
            }
        }
    }

    private static readonly (int Size, Func<string, bool> Valid)[] Sizes = [(11, IsTckn), (10, IsVkn)];

    /// <summary>The T.C. kimlik no check: the tenth digit from the odd and even positions, the eleventh from the sum.</summary>
    private static bool IsTckn(string digits)
    {
        if (digits[0] == '0')
            return false;

        var d = digits.Select(c => c - '0').ToArray();
        var tenth = (((d[0] + d[2] + d[4] + d[6] + d[8]) * 7) - (d[1] + d[3] + d[5] + d[7])) % 10;
        return d[9] == (tenth + 10) % 10 && d[10] == d[..10].Sum() % 10;
    }

    /// <summary>The vergi kimlik no check, as the Revenue Administration publishes it.</summary>
    private static bool IsVkn(string digits)
    {
        var d = digits.Select(c => c - '0').ToArray();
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

    [GeneratedRegex(@"\d{10,}")]
    private static partial Regex DigitRun();
}
