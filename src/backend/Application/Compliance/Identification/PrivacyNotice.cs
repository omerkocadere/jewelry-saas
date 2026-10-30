namespace KuyumSmart.Application.Compliance.Identification;

/// <summary>Who the tenant is, as the notice names it — from the invoicing seller block when it is filled in.</summary>
public sealed record TenantIdentity(string Name, string? Address, string? Phone, string? Email);

/// <summary>The privacy notice (aydınlatma metni, KVKK md. 10) shown when a customer is identified for MASAK.</summary>
/// <remarks>
/// <para>One standard text for every tenant in this first version; the tenant's own name and address are written into
/// it. Its <see cref="Version"/> is recorded on every verification, so the tenant can show which text a customer was
/// given.</para>
/// <para>No consent box: the processing rests on a legal obligation (KVKK md. 5/2-a and ç), and the Board's 2026/347
/// decision says a notice must then not be dressed up as a consent.</para>
/// <para>Turkish only — the text is a legal one and the customer is in Turkey. Change the text, change the version.</para>
/// </remarks>
public static class PrivacyNotice
{
    public const string Version = "2026-10-13";

    public static string Compose(TenantIdentity tenant)
    {
        var contact = string.Join(
            ", ",
            new[] { tenant.Address ?? "adres: mağazadan öğrenilebilir", tenant.Phone, tenant.Email }.Where(s =>
                !string.IsNullOrWhiteSpace(s)
            )
        );

        return $"""
            KİŞİSEL VERİLERİN İŞLENMESİNE İLİŞKİN AYDINLATMA METNİ

            Veri sorumlusu: {tenant.Name} ({contact}).

            İşlenen veriler: Ad, soyad veya unvan; T.C. kimlik numarası; doğum tarihi; uyruk; yabancılar için doğum yeri; kimlik belgesinin türü ve numarası; adres; iş ve meslek; varsa telefon ve e-posta; imza örneği; alınmışsa kimlik belgesinin ön ve arka yüz görüntüsü. Tüzel kişilerde ticaret sicil numarası, vergi kimlik numarası, faaliyet konusu ve temsile yetkili kişinin aynı bilgileri.

            Amaç ve hukuki sebep: Bu bilgiler, 5549 sayılı Suç Gelirlerinin Aklanmasının Önlenmesi Hakkında Kanun ve Suç Gelirlerinin Aklanmasının ve Terörün Finansmanının Önlenmesine Dair Tedbirler Hakkında Yönetmelik uyarınca, kimlik tespiti gerektiren işlemlerde zorunlu olarak alınır. Hukuki sebep, 6698 sayılı Kanun md. 5/2-(a) "kanunlarda açıkça öngörülmesi" ve (ç) "veri sorumlusunun hukuki yükümlülüğünü yerine getirebilmesi için zorunlu olması"dır. Bu nedenle açık rızanız alınmaz.

            Toplama yöntemi: Bilgiler işlem sırasında, kimlik belgenizin aslı görülerek, mağaza çalışanı tarafından elektronik ortamda kaydedilir; imzanız ekranda ya da basılı formda alınır; kimlik belgenizin görüntüsü de alınabilir.

            Aktarım: Bilgileriniz yalnız kanunen yetkili kurum ve kuruluşlara (Mali Suçları Araştırma Kurulu, denetim elemanları ve yargı mercileri) talep hâlinde aktarılır. Mağazanın kullandığı yazılımın sağlayıcısı (KuyumSmart) bilgileri veri işleyen olarak, yalnız saklama amacıyla ve yurt içinde tutar. Bilgileriniz yurt dışına aktarılmaz.

            Saklama süresi: Kanun gereği son işlem tarihinden itibaren 8 yıl saklanır, süre dolunca silinir ya da anonim hâle getirilir. Bu süre içinde silme talebi kanuni saklama yükümlülüğü nedeniyle karşılanamaz.

            Haklarınız: 6698 sayılı Kanun md. 11 uyarınca verilerinizin işlenip işlenmediğini öğrenme, bilgi talep etme, işlenme amacını öğrenme, aktarıldığı üçüncü kişileri bilme, eksik veya yanlış işlenmişse düzeltilmesini isteme, kanuni şartlar oluştuğunda silinmesini isteme, bu işlemlerin aktarılan kişilere bildirilmesini isteme, otomatik sistemlerle analiz sonucu aleyhinize bir sonuca itiraz etme ve kanuna aykırı işleme nedeniyle zarara uğramanız hâlinde zararın giderilmesini talep etme haklarına sahipsiniz. Başvurunuzu yazılı olarak veri sorumlusuna iletebilirsiniz.
            """;
    }
}
