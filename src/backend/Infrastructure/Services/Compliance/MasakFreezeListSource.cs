using System.Net.Http.Json;
using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.Compliance;

/// <summary>Reads the freeze list from MASAK's search endpoint: an empty search answers the whole list, one request.</summary>
/// <remarks>The endpoint is what MASAK's own page calls; verified 2026-09-26 and 2026-10-12 (2.302 rows, ~146 KB
/// compressed). No resilience handler: one failed ask is answered by the copy the platform already holds, and the
/// next sale or the half-hourly job asks again.</remarks>
internal sealed class MasakFreezeListSource(HttpClient http, IOptions<FreezeListOptions> options) : IFreezeListSource
{
    private static readonly object EmptySearch = new
    {
        ad = "",
        uyruk = "",
        orgut = "",
        yaptirim = "",
    };

    public async Task<IReadOnlyList<FreezeListRecord>> FetchAsync(CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(options.Value.Endpoint, EmptySearch, cancellationToken);
        response.EnsureSuccessStatusCode();

        var answer = await response.Content.ReadFromJsonAsync<Answer>(cancellationToken);
        if (answer?.Data is not { } rows)
            throw new FreezeListFormatException("MASAK's answer carries no data array.");

        return
        [
            .. rows.Select(row => new FreezeListRecord(
                row.SiraNo,
                row.AdSoyadUnvan,
                row.TcknVkn,
                row.Uyrugu,
                row.DigerUyruk,
                row.YaptirimTuru,
                row.AnneAdi,
                row.BabaAdi,
                row.DogumTarihi,
                row.DogumYeri,
                row.Orgutu,
                row.KararSayisi,
                row.DigerAdlari
            )),
        ];
    }

    private sealed record Answer([property: JsonPropertyName("data")] IReadOnlyList<Row>? Data);

    private sealed record Row(
        [property: JsonPropertyName("sira_no")] int SiraNo,
        [property: JsonPropertyName("ad_soyad_unvan")] string? AdSoyadUnvan,
        [property: JsonPropertyName("tckn_vkn")] string? TcknVkn,
        [property: JsonPropertyName("uyrugu")] string? Uyrugu,
        [property: JsonPropertyName("diger_uyruk")] string? DigerUyruk,
        [property: JsonPropertyName("yaptirim_turu")] string? YaptirimTuru,
        [property: JsonPropertyName("anne_adı")] string? AnneAdi,
        [property: JsonPropertyName("baba_adı")] string? BabaAdi,
        [property: JsonPropertyName("dogum_tarihi")] string? DogumTarihi,
        [property: JsonPropertyName("dogum_yeri")] string? DogumYeri,
        [property: JsonPropertyName("orgutu")] string? Orgutu,
        [property: JsonPropertyName("karar_sayisi")] string? KararSayisi,
        [property: JsonPropertyName("diger_adlari")] string? DigerAdlari
    );
}
