# KuyumSmart — Web Sitesi Yapı Notları

> **Kapsam:** Bu dosya YALNIZCA web sitesi **düzeni/yapısı** içindir. İçeriğin kendisi (özellikler, sloganlar, ses, SSS, hakkımızda, görsel kimlik) tek kaynaktan gelir: **`KUYUMSMART-CONTEXT.md`**. Web'e özel olduğu için bağlam dosyasından ayrılmıştır — böylece bağlam dosyası platformdan bağımsız kalır (Instagram, Facebook, vb. aynı bağlamı platform-yapısı olmadan kullanır).
>
> Aşağıdakiler rakip sitelerde işe yaradığı görülen, bize uyarlanmış **düzen** paternleridir.

---

## Ana Sayfa Paternleri

**"Nasıl Çalışır" akış diyagramı** — ürünün sistemdeki yolculuğunu tek satırda göster:

- Görsel akışı: _Fotoğraf çek → AI arka planı temizler → sahne + kanal seç → profesyonel görsel hazır._
- Fiyat/vitrin akışı: _Ürün ekle → canlı fiyat hesaplanır → QR etiket bas → müşteri vitrinde güncel fiyatı görür._

**"Eski Yöntem → KuyumSmart" karşılaştırması** — iki kolon, önce/sonra:

- ❌ Eski: dağınık Excel, elle fiyat güncelleme, günler süren sayım, kâğıt etiket, kayıp satış geçmişi.
- ✅ KuyumSmart: otomatik canlı fiyat, 30 dakikada RFID sayım, QR/dijital etiket, kalıcı satış kaydı, müşteriye açık vitrin.
- Malzeme hazır: **Problem** bölümü = eski yöntem tarafı; **Özellikler** = KuyumSmart tarafı. Mümkünse zaman kazancını sayısallaştır.

**Gerçek ekran görüntüleri (pazarlama değil):** Uygulamanın canlı ekranlarını göster (gizli veriler bulanıklaştırılmış). "Modern/kolay" yazmak yerine ekranı göster — bu, **"gösteriyoruz, anlatmıyoruz"** ilkesinin sitedeki somut uygulamasıdır.

**Dönüşüm modeli — self-serve önceliklidir:** Ana çağrı her yerde **"30 gün ücretsiz başla" (kayıt ol, hemen kullan)** — kredi kartı yok, satış görüşmesi beklemek yok. Rakiplerin çoğu erişimi "demo talep et, sizi arayalım" formuyla kapatır; bizim üstünlüğümüz kapıyı açık tutmaktır. İletişim sayfası olur ama **ikincildir** (soru/destek için), ana dönüşüm yolu değil.

**Özellik kartı "kicker"ı — 2-3 kelimelik üst başlık:** Her özellik kartının üstüne, özelliği bir çırpıda özetleyen kısa bir kicker koy; altına başlık + kısa açıklama + gerçek ekran görüntüsü gelir. Örnekler (kendi sloganlarımızdan): Canlı fiyat → _"Doğru fiyat, her an"_; RFID sayım → _"İki günlük iş, 30 dakika"_; AI Studio → _"Telefonla çek, profesyonel çıksın"_; Güvenlik → _"Abartısız, somut koruma"_.

---

## Güvenlik Sayfası — yalnızca kanıtlı içerik

Rakiplerin güvenlik sayfası bir boilerplate şablonudur (ISO 27001 / %99,9 SLA / "Türkiye'de veri") ve çoğu arkasını dolduramaz. Bizim üstünlüğümüz **"abartısız"ı gerçekten yaşamak**; bu sayfa denetime davetiyedir, yalnızca kanıtlı olanı koy. Başlık önerisi: _"Somut koruma, abartısız taahhüt."_ Kart yapısı:

- **Veri izolasyonu:** her işletmenin verisi tam izole; başka mağaza ürün/fiyat/satış verinizi göremez; erişim rol bazlı.
- **Şifreleme & aktarım:** TLS/HTTPS zorunlu — bağlantı aktarımda şifreli.
- **Erişim & oturum:** rol tabanlı erişim (3 mağaza rolü) + abonelik modülü bazlı erişim; tek aktif oturum; parola/yetki değişince açık oturumlar ~5 dk'da kapanır; kayıt formunda bot koruması (Cloudflare Turnstile).
- **Kayıt bütünlüğü:** her satış personel/şube/tarihle kalıcı kaydedilir, geçmiş silinmez. (Bu "audit log" değildir — _"satış kaydı değişmez/silinmez"_ diye çerçevele; "tam denetim izi" deme.)
- **Yedekleme:** düzenli otomatik yedekleme; yedekler şifreli saklanır.
- **Altyapı:** bulut tabanlı; güncellemeler otomatik (herkes en güncel sürümde); görseller CloudFront CDN üzerinden sunulur.

> _Guardrail: Bu sayfada ASLA yazma — ISO 27001, %99,9 uptime/SLA, "Türkiye'de veri / yurt dışına aktarılmaz / KVKK Md.9 / veri merkezi sertifikaları" (altyapı AWS'de), tam denetim izi veya N yıl log saklama (audit log sistemi yok), 2FA, alan bazlı şifreleme, geri yükleme testi. **Doğrulandığında eklenecekler:** depolamada at-rest şifreleme, sağlayıcı düzeyi DDoS koruması, KVKK (hukuki onay sonrası, aydınlatma metni linkiyle)._

---

_Web sitesi yapı notları. İçerik için: `KUYUMSMART-CONTEXT.md`._
