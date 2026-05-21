namespace KuyumSmart.Domain.Products;

/// <summary>
/// Defines the physical measurement dimension that applies to a jewelry category.
/// Used to show the correct input field label and apply range validation per category.
/// </summary>
public enum CategoryMeasurementType
{
    /// <summary>No measurement applies to this category (e.g. earring sets).</summary>
    None = 0,

    /// <summary>Ring size number (yüzük ölçüsü), e.g. 14, 17, 21.</summary>
    Size = 1,

    /// <summary>Chain/necklace length in centimeters (zincir/kolye uzunluğu).</summary>
    Length = 2,

    /// <summary>Bracelet width in centimeters (bilezik ölçüsü / çevresi).</summary>
    Width = 3,

    /// <summary>Pendant/charm diameter in centimeters (kolye ucu / küpe çapı).</summary>
    Diameter = 4,
}
