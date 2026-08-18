namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>
/// Aracin degismez hedefleri. Ayri bir sinifta, cunku Program.cs'teki top-level
/// yerel sabitlere static yerel fonksiyonlar erisemiyor.
/// </summary>
internal static class CloneSettings
{
    /// <summary>Kaynak tenant — KuyumSmartTest uzerinde, anonimlestirilmis.</summary>
    public const int SourceTenantId = 2;

    /// <summary>Hedef tenant — prod'daki kendi tenant'imiz.</summary>
    public const int TargetTenantId = 1;

    public const string ExpectedProdDatabase = "KuyumSmart";
    public const string ExpectedTestDatabase = "KuyumSmartTest";
}
