using System.Net;
using System.Text;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Services.Compliance;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Compliance;

public class MasakFreezeListSourceTests
{
    // Two rows exactly as MASAK's endpoint answered on 2026-10-12 (names replaced), with its envelope.
    private const string Answer = """
        {
          "statusCode" : 200, "statusDescription" : "OK", "message" : null,
          "columnNames" : [ "sira_no", "ad_soyad_unvan", "tckn_vkn" ],
          "numRows" : 2,
          "data" : [ {
            "yaptirim_turu" : "7262 Sayılı Kanun Kapsamında", "anne_adı" : "", "baba_adı" : "",
            "karar_sayisi" : "2021-02-24 / 31405", "tckn_vkn" : "", "dogum_yeri" : "",
            "uyrugu" : "KORE DEMOKRATİK HALK CUMHURİYETİ", "diger_adlari" : "a) Office #39b) Office No. 39",
            "orgutu" : "BİLİNMİYOR", "diger_uyruk" : "", "sira_no" : 1, "ad_soyad_unvan" : "ÖRNEK KURUM", "dogum_tarihi" : ""
          }, {
            "yaptirim_turu" : "İç Dondurma (6415 sayılı kanun 7. Maddesine istinaden)", "anne_adı" : "AYŞE", "baba_adı" : "ALİ",
            "karar_sayisi" : "2022-01-01 / 31700", "tckn_vkn" : "12345678901", "dogum_yeri" : "ANKARA",
            "uyrugu" : "TÜRKİYE", "diger_adlari" : "", "orgutu" : "X", "diger_uyruk" : "",
            "sira_no" : 2, "ad_soyad_unvan" : "AHMET ÖRNEK", "dogum_tarihi" : "1/1/1970"
          } ],
          "result" : null, "elapsedTime" : 0, "errors" : null
        }
        """;

    private sealed class Answering(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Sent { get; private set; }
        public string? SentBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Sent = request;
            SentBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }

    private static MasakFreezeListSource Source(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new FreezeListOptions()));

    [Fact]
    public async Task TheWholeList_IsAskedForWithAnEmptySearch_AndEveryColumnIsRead()
    {
        var handler = new Answering(HttpStatusCode.OK, Answer);

        var records = await Source(handler).FetchAsync(CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Sent!.Method);
        Assert.Equal(new FreezeListOptions().Endpoint, handler.Sent.RequestUri!.ToString());
        Assert.Contains("\"ad\":\"\"", handler.SentBody);
        Assert.Equal(2, records.Count);
        var person = records[1];
        Assert.Equal(2, person.SourceNumber);
        Assert.Equal("AHMET ÖRNEK", person.Name);
        Assert.Equal("12345678901", person.IdentityText);
        Assert.Equal("AYŞE", person.MotherName);
        Assert.Equal("ALİ", person.FatherName);
        Assert.Equal("1/1/1970", person.BirthDate);
        Assert.Equal("İç Dondurma (6415 sayılı kanun 7. Maddesine istinaden)", person.Sanction);
    }

    [Fact]
    public async Task AnErrorStatus_Throws() =>
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Source(new Answering(HttpStatusCode.BadGateway, "{}")).FetchAsync(CancellationToken.None)
        );

    [Fact]
    public async Task AnAnswerWithoutData_IsAFormatError() =>
        await Assert.ThrowsAsync<KuyumSmart.Application.Compliance.FreezeList.FreezeListFormatException>(() =>
            Source(new Answering(HttpStatusCode.OK, """{ "statusCode": 200, "data": null }"""))
                .FetchAsync(CancellationToken.None)
        );
}
