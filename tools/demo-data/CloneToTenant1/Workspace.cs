using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>
/// Repo kokunu bulur ve baglanti dizelerini src/backend/Api/.env icinden cozer.
/// Elle baglanti dizesi kabul edilmiyor: yanlis veritabanina yazma yolu boylece kapali kaliyor.
/// </summary>
internal static partial class Workspace
{
    private const string SolutionFileName = "KuyumSmart.Saas.slnx";

    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, SolutionFileName)))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException($"Repo koku bulunamadi ({SolutionFileName} yok).");
    }

    public static string EnvPath(string repoRoot) => Path.Combine(repoRoot, "src", "backend", "Api", ".env");

    public static string StatePath(string repoRoot) =>
        Path.Combine(repoRoot, "tools", "demo-data", ".clone-tenant1-state.json");

    /// <summary>
    /// .env icindeki baglantiyi okur ve hedef veritabani adinin beklenen deger oldugunu dogrular.
    /// Bu, aracin tek gercek bariyeri: .env'de TestConnection prod'a cevrilmisse burada durur.
    /// </summary>
    public static string ResolveConnectionString(string envPath, string key, string expectedDatabase)
    {
        if (!File.Exists(envPath))
            throw new FileNotFoundException($"Bulunamadi: {envPath}");

        var envText = File.ReadAllText(envPath);
        var match = ConnectionLine(key).Match(envText);
        if (!match.Success)
            throw new InvalidOperationException($"ConnectionStrings__{key} {envPath} icinde yok.");

        var raw = match.Groups[1].Value.Trim().Trim('"');

        // SqlConnectionStringBuilder anahtarlari kulturden bagimsiz cozer — elle ToLower()
        // yapmak Turkce kulturde 'User Id' -> 'user ıd' verip sessizce Windows kimlik
        // dogrulamasina dusuruyordu.
        var builder = new SqlConnectionStringBuilder(raw);

        if (!string.Equals(builder.InitialCatalog, expectedDatabase, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"DURDURULDU: {key} '{builder.InitialCatalog}' veritabanini gosteriyor, "
                    + $"'{expectedDatabase}' bekleniyordu."
            );
        }

        return builder.ConnectionString;
    }

    private static Regex ConnectionLine(string key) =>
        new($@"^ConnectionStrings__{Regex.Escape(key)}\s*=\s*(.+?)\s*$", RegexOptions.Multiline);
}
