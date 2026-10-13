using System.Text.RegularExpressions;
using KuyumSmart.Domain.Counterparties;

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

    /// <summary>The official check digits live in one place, <see cref="TurkishIdNumber"/>.</summary>
    private static readonly (int Size, Func<string, bool> Valid)[] Sizes =
    [
        (11, digits => TurkishIdNumber.IsValid(digits)),
        (10, digits => TurkishIdNumber.IsValidVkn(digits)),
    ];

    [GeneratedRegex(@"\d{10,}")]
    private static partial Regex DigitRun();
}
