using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The column a variant type the catalogue sync meets for the first time is filed under — a first guess from its name,
/// which the owner sees on the settings screen and changes in a click.
/// </summary>
/// <remarks>
/// Without a guess, every web order taken in before the owner sat down to map would carry its chain length and figure
/// only as extra options. The words are the ones jewellery stores use (checked against Elistar's twelve types,
/// 2026-10-15); a name none of them fits stays <see cref="LineField.Ignored"/> — kept on the line, in no column.
/// </remarks>
public static class VariantFieldGuess
{
    public static LineField For(string variantTypeName)
    {
        var name = OrderSearchText.Compact(variantTypeName);

        // Order matters: "Tasarım Şablonu" is a template before its "tas" could read as a stone; "HARF TÜRÜ" (taşlı /
        // taşsız) is a stone style before "Harf" alone is the letter itself; "Zincir Uzunluğu" is a size before "Zincir" is
        // a chain type.
        if (name.Contains("sablon") || name.Contains("tasarim") || name.Contains("model"))
            return LineField.DesignTemplate;
        if (
            name.Contains("harfturu")
            || name is "tas" or "taslar"
            || name.Contains("tasli")
            || name.Contains("tastipi")
        )
            return LineField.StoneStyle;
        if (name.Contains("uzunlug") || name.Contains("olcu") || name.Contains("boy") || name.Contains("beden"))
            return LineField.Size;
        if (name.Contains("zincir"))
            return LineField.ChainType;
        if (name.Contains("figur") || name.Contains("charm") || name.Contains("sembol") || name.Contains("motif"))
            return LineField.Figure;
        if (name.Contains("kaplama") || name.Contains("renk") || name.Contains("ayar"))
            return LineField.Plating;
        if (name is "harf" or "harfler" or "isim" or "yazi")
            return LineField.Personalization;
        return LineField.Ignored;
    }
}
