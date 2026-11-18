namespace KuyumSmart.Domain.Compliance;

/// <summary>One row of MASAK's freeze list as it was published — the platform's one copy, shared by every tenant.</summary>
/// <remarks>
/// <para><b>Not a tenant's.</b> The list is the state's, and every tenant reads the same one; a tenant's own records
/// about it are <see cref="FreezeListMatch"/> and <see cref="FreezeListScreening"/>.</para>
/// <para><b>Kept as published.</b> MASAK's fields are free text — a passport paragraph in the identity column, three
/// date formats in the birth column — so nothing is parsed into a type here. Matching reads what it needs out of the
/// text (<c>IdentityNumbers</c>, <c>NameKeys</c>); the owner reads the rest as MASAK wrote it.</para>
/// <para><b>Replaced whole.</b> A refresh that finds a different list deletes every row and writes the new list, so a
/// person a removal decision took off the list is gone the moment the list is.</para>
/// </remarks>
public class FreezeListEntry : BaseEntity<int>
{
    /// <summary>MASAK's own row number (<c>sira_no</c>).</summary>
    public int SourceNumber { get; set; }

    public FreezeListSection Section { get; set; }

    /// <summary>Name, or a company's or organisation's title (<c>ad_soyad_unvan</c>).</summary>
    public string FullName { get; set; } = string.Empty;

    /// <summary>Other names it is known by (<c>diger_adlari</c>), as one published text.</summary>
    public string? OtherNames { get; set; }

    /// <summary>TCKN, VKN, passport or ID text (<c>tckn_vkn</c>) — sometimes a number, sometimes a paragraph.</summary>
    public string? IdentityText { get; set; }

    public string? Nationality { get; set; }

    public string? OtherNationality { get; set; }

    /// <summary>As published: <c>7/2/1966</c>, <c>1976</c>, <c>1957,1959</c>.</summary>
    public string? BirthDate { get; set; }

    public string? BirthPlace { get; set; }

    public string? MotherName { get; set; }

    public string? FatherName { get; set; }

    public string? Organization { get; set; }

    /// <summary>The first decision's date and Gazette number (<c>karar_sayisi</c>).</summary>
    public string? Decision { get; set; }

    /// <summary>
    /// Whether the entry carries anything besides a name that tells one person from another — a number or a birth date.
    /// </summary>
    /// <remarks>MASAK's Uygulama Rehberi: where the list holds no such information, a name match alone is a match.
    /// So a name is compared only with entries for which this is false.</remarks>
    public bool HasDistinguishingInfo =>
        !string.IsNullOrWhiteSpace(IdentityText) || !string.IsNullOrWhiteSpace(BirthDate);
}
