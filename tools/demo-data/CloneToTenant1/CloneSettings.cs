using System.Text.Json;

namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>
/// Aracin degismez kaynagi. Ayri bir sinifta, cunku Program.cs'teki top-level
/// yerel sabitlere static yerel fonksiyonlar erisemiyor.
/// </summary>
internal static class CloneSettings
{
    /// <summary>Kaynak tenant — KuyumSmartTest uzerinde, anonimlestirilmis.</summary>
    public const int SourceTenantId = 2;

    public const string SourceDatabase = "KuyumSmartTest";
    public const string SourceConnectionKey = "TestConnection";

    /// <summary>Geri alma durum dosyasinin bicimi.</summary>
    public static readonly JsonSerializerOptions StateJson = new() { WriteIndented = true };
}

/// <summary>
/// Kopyanin yazilacagi yer. Iki hedef var ve ikisi de tenant 1 (Goldman): prod'daki demo
/// tenant'imiz ve test DB'deki gunluk calisma tenant'imiz.
/// </summary>
/// <param name="TenantName">
/// Ikinci bariyer. Veritabani adi dogru olsa bile tenant 1 beklenen tenant degilse durur —
/// test DB prod'dan yeniden alindiginda tenant 1'in kim oldugu degisebilir.
/// </param>
/// <param name="StateFileName">
/// Hedef basina ayri: iki hedefin kosulari bagimsiz geri alinabilsin, biri digerinin
/// durumunu ezmesin.
/// </param>
internal sealed record CloneTarget(
    string Label,
    string Database,
    string ConnectionKey,
    int TenantId,
    string TenantName,
    string StateFileName
)
{
    public static readonly CloneTarget Prod = new(
        "prod",
        "KuyumSmart",
        "ProdConnection",
        1,
        "Goldman",
        ".clone-tenant1-state.json"
    );

    public static readonly CloneTarget Test = new(
        "test",
        "KuyumSmartTest",
        "TestConnection",
        1,
        "Goldman",
        ".clone-tenant1-test-state.json"
    );

    /// <summary><c>--target test</c> / <c>--target prod</c>. Hedef acikca yazilmadan arac calismaz.</summary>
    public static CloneTarget FromArgs(string[] args)
    {
        var index = Array.IndexOf(args, "--target");
        var value = index >= 0 && index + 1 < args.Length ? args[index + 1] : null;

        return value switch
        {
            "prod" => Prod,
            "test" => Test,
            _ => throw new InvalidOperationException("Hedef belirtilmedi: --target test ya da --target prod."),
        };
    }
}
