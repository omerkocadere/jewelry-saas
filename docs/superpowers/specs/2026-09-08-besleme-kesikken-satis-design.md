# Besleme kesikken satış durmaz

**Tarih:** 2026-09-08 · **Durum:** tasarım onaylandı, plan bekliyor

## Problem

Kasaya giren ve maliyeti bilinmeyen tek bir hareket, o kıymetin **bütün gelecek kâr hesabını**
kalıcı olarak susturuyor: `VaultPositionMath.CarryingUnitCost` bir tane mühürsüz giriş dururken
hiçbir şey döndürmüyor, ve mühürlenmiş bir hareketi sonradan düzelten hiçbir mekanizma yok.

Kasaya giren altı yol var. Beşi kapatıldı (nakit kendi fiyatını koyar, elle giriş değerini sorar,
fiş zaten fiyat taşır, transfer pozisyona girmez, iptal orijinalin mührünü taşır). Altıncı — sayım
fazlası — kur gerektirmeyecek şekilde yeniden yazıldı: kasanın kendi ortalamasından girer.

Geriye **altısına birden dokunan** tek sebep kaldı: kurun tazelik penceresi içinde alınamaması.

```
appsettings.json               MaxRateAgeMinutes: 15      ← prod
appsettings.Development.json   MaxRateAgeMinutes: 14400
```

`RateStore.LoadAsync` pencereyi gerçekten uyguluyor; dışındaki satır hiç okunmuyor. Prod'da besleme
15 dakika sussa, `GetMetalGramRateAsync` null döner ve `VaultMovement.Stamp` hiçbir şey mühürlemez.

`VaultPosting` artık maliyetsiz girişi reddediyor (`VaultErrors.ArrivalNotCosted`) — bu veriyi
koruyor ama **tezgâhı durduruyor**, çünkü fişin kasa hareketleri reddedilince fişin tamamı düşüyor.
`CompleteSaleDocumentCommand:165` bunun tersini söylüyordu: *"refusing the sale would close the
counter over a feed outage."* Kapı kondu, kaçış yolu konmadı.

## Şart

> **Alışveriş hiçbir koşulda durmaz.** Besleme susarsa kuyumcu o anki has gram fiyatını başka bir
> yerden bakıp elle girer, ve işlem tamamlanır.

Altın saniyede oynadığı için rakam **işlem bazındadır** — dükkân seviyesinde bir kez girilen kur
dakikalar içinde bayatlar ve reddedildi.

## Kapsam

Kasaya değer sokan **üç** yol da çalışmaya devam eder:

| Yol | Ekran |
| --- | --- |
| Satış / fiş | `Satış` |
| Cari tahsilat | Müşteri kartı → tahsilat |
| Elle kasa girişi | `Kasam` → `Hareket Ekle` |

Çıkışlar ve sayım kapsam dışı: kura ihtiyaçları yok ve bugün doğru çalışıyorlar.

## Seçilen yaklaşım

**Kur işlemin üstünde taşınır.** Üç komut da opsiyonel bir `PureGoldRate` alanı kazanır.

> **Besleme konuşabildiği sürece tek yetkili odur; insan rakamı yalnızca onun sessizliğinde
> geçerlidir ve damgalıdır.**

Elenen iki yaklaşım, ve nedenleri:

- **İstemci gördüğü kuru hep gönderir, sunucu tolerans bandıyla doğrular.** Bugün ekranın gösterdiği
  kur ile fişin mühürlendiği kurun ayrışabilmesini de kapatırdı. Ama tolerans bandı yeni bir ayar ve
  yeni bir yanlış olma yolu, ve istemciden gelen bir fiyata varsayılan olarak güvenmek `SalePolicy`'nin
  duruşuna ters.
- **Dükkân seviyesinde elle tazelenen kur.** Altın saniyede oynar; on dakika duran kur, bayat kurun
  ta kendisidir.

## Tasarım

### 1 · Kur sunucuda tek yerde karara bağlanır

Bugün iki ayrı sahibi var — `CompleteSaleDocumentCommand:170` kendi okumasını yapıyor,
`VaultPosting.RateForAsync` kendi okumasını. Pratikte aynı anlık görüntüye düşüyorlar ama garanti
yok, ve "bir soruya iki cevap" bu modülün tekrar tekrar ürettiği hata.

```csharp
internal sealed class PureGoldRates(IExchangeRateService exchangeRates)
{
    /// Bir insanın yazdığı rakam. İşlemin sahibi handler bir kez bildirir, para birimi başına.
    public void Declare(DisplayCurrency currency, decimal rate);

    /// Bu yazının mühürleneceği kur: besleme konuşabiliyorsa onunki, susmuşsa bildirilen.
    /// İkisi de yoksa null — ve o zaman kasaya hiçbir şey giremez.
    public Task<decimal?> ForAsync(DisplayCurrency currency, CancellationToken ct);
}
```

İstek başına yaşar (scoped), `IExchangeRateService` gibi. Fiş ile kasa hareketleri **yapı gereği**
aynı rakamı taşır: iki okuma ayrışamaz, çünkü tek okuma vardır.

**Para birimi başına**, çünkü kur para birimine bağlıdır: ₺ fiş içinde dolar tahsilatı varsa doların
has kuru ayrı bir rakamdır. Fişin kullandığı her para birimi için bir bildirim.

### 1b · Ekran kuru ve tazeliğini okuyabilmeli

Tasarımın geri kalanı, ekranın iki şeyi bilmesine dayanıyor: **beslemenin susup susmadığı**, ve
**son bilinen rakamın ne olduğu** (giriş alanının açılacağı öneri). Bugün ikisi de istemciye
ulaşmıyor — `GetMetalGramRateAsync` pencere dışındaki satırı hiç döndürmüyor, yani "kur yok" ile
"kur var ama bayat" istemciden ayırt edilemiyor.

Okuma tarafı bunu söyleyebilmeli:

```csharp
/// <param name="AsOf">Rakamın ait olduğu an. Tazelik penceresinin dışında da doldurulur.</param>
/// <param name="IsFresh">Pencere içinde mi — yazma yolunun kullanacağı kur bu mu.</param>
public sealed record PureGoldRateDto(decimal? Rate, DateTimeOffset? AsOf, bool IsFresh);
```

**Bayat bir rakamı istemciye vermek, onu fiyatlandırmada kullanmak değildir.** Yazma yolu bu
değere hiç bakmaz; ekran onu yalnızca öneri olarak gösterir ve yanına yaşını yazar. Kuyumcunun
gördüğü rakamı onaylaması — ya da değiştirmesi — sessizce bayat kurla mühürlemekten farkı olan
tek şeydir.

Aynı okuma iki soruyu birden cevapladığı için `IsFresh` ayrı bir alan: `Rate`'in dolu olması
"kullanılabilir" demek değil, ve bu ikisini karıştırmak bu tasarımın var olma sebebi.

### 2 · Kaynak kaydedilir

Kullanılan kur zaten saklanıyor; kim ve ne zaman da (`SellerFullName`, `ActorFullName`,
`OccurredAt`). Eksik olan tek şey **bu rakamın nereden geldiği**, ve bu sonradan hesaplanamaz:
besleme geri gelir, satırlar birikir, "o an taze var mıydı" sorusu geriye dönük cevapsızdır.

```csharp
public enum PureGoldRateSource { Feed = 1, Entered = 2 }
```

Nullable kolon olarak `SaleDocument` ve `VaultMovement` üzerine. Tek migration.

- `null` → kur yok (eski kayıtlar)
- `Feed` → besleme verdi
- `Entered` → insan yazdı

`bool` değil enum: iptal kaydı orijinalin mührünü taşır, kaynağını da taşımalı — ve üçüncü bir kaynak
çıktığı gün `bool` yalan söylemeye başlar.

Kazanç: fiş ekranı "kur elle girildi" yazabilir, `Gün Sonu` elle kur içeren dönemi işaretleyebilir,
ve elle girilmiş bir kur beslemeden gelenle **karıştırılamaz**.

### 3 · Üç ekran, tek bileşen

`shared/valuables/pure-gold-rate/` — `app-pure-gold-rate`. Üç tüketici olduğu için `shared/`
(frontend kuralı: iki veya daha fazla feature → `shared/`). Angular 22 signal forms, PrimeNG 22,
375 px önce.

Aynı bileşen iki hâl alır. **Normalde gösterge:**

```
Verdiklerin             ₺18.000,00
Aldıkların              ₺18.000,00
Kalan                        ₺0,00
İşlem kuru   has gram ₺7.000,00
```

Bu tek başına bir kazanç: bugün POS kuru **hiç göstermiyor** — `İşlem kuru` yalnızca fiş kesildikten
sonra `sale-detail`'de görünüyor. Kuyumcu fişinin hangi kurla mühürleneceğini önceden göremiyor.

**Besleme susunca giriş alanı:**

```
⚠  Kur beslemesi yok
İşlem kuru (has gram)
[ ₺ 7.000,00                    ]
Son bilinen: ₺7.000,00 · 31.08 23:55
```

- **Alan boş açılır, son bilinen rakam onun altında okunaklı olarak durur.** İlk yazdığım şey bunun tersiydi — kutuya doldurulsun, kuyumcu onaylasın demiştim. Yanlıştı, ve gerekçesi bu
  belgenin kendi cümlesinde: *"onaylanmış bayat rakam ile sessizce kullanılmış bayat rakam arasındaki fark"*. Dolu bir kutuyu geçmek onaylamak değil, arasına bir dokunuş girmiş sessizce kullanmaktır.
  Kesici gerekçe ise şu: rakam kutuda gelirse sapma **yapı gereği** hep %0 olur ve aşağıdaki uyarı ölü koda döner — yani ön doldurma, tek gerçek emniyet ağını kapatırdı. Amaç (körlemesine yazılmasın) rakamı **okunaklı** yaparak karşılanır, kutuya koyarak değil.
- Girilen rakam son bilinenden çok saparsa **uyarır, engellemez** — kapatmamak şart
- Fişte birden çok para birimi varsa her biri için bir satır
- Alan dolana kadar `Fişi tamamla` pasif. Bu alışverişi kapatmak değil, gereken tek rakamı istemek

| Ekran | Yer |
| --- | --- |
| Satış | Alt şerit, `Kalan`'ın altında — her zaman görünür |
| Cari tahsilat | Tahsilat penceresinde, tutarın altında |
| Kasam → Hareket Ekle | `Gram giriş değeri`nin altında, yalnızca giriş hareketlerinde |

## Uç durumlar

**Besleme, ekran çizildikten sonra geri döndü.** Kuyumcu 7.100 yazdı, tamamlarken besleme 7.050
veriyor → **besleme kazanır**, kaynak `Feed`. Canlı beslemeyi elle girilen bir sayının ezmesi,
kapatmayı reddettiğimiz kapıdır; fark da tanım gereği küçüktür.

**Besleme, ekran çizildikten sonra sustu.** Komut kur taşımıyor, sunucuda da yok → reddedilir, ekran
uyarır, tek tekrar. *"Ekran gördüğü kuru her zaman göndersin"* bu yarışı tamamen kapatırdı ve
**bilerek yapılmadı**: o zaman kimsenin yazmadığı bir rakam `Entered` diye kaydedilirdi. Kayıt yalan
söylemesin diye saniyelik bir yarışta tek tekrar kabul edildi.

**Sıfır veya eksi kur** → validator reddeder.

**Çok yanlış kur (7.000 yerine 70.000)** → ekran uyarır, geçirir. Kalıcı çaresi ayrı bir iş olan
"kesilmiş fişin düzeltilmesi".

**İptal** → orijinalin mührünü ve kaynağını taşır.

**Çıkışlar ve sayım** → kura ihtiyaçları yok, etkilenmezler.

**Kuru yazan `StoreStaff` olabilir.** Satış durmayacaksa bu kaçınılmaz. Önlem yasak değil denetim:
rakam `Entered` damgalı ve satırda kimin yazdığı zaten duruyor.

## Testler

```
PureGoldRates       besleme taze → bildirilen yok sayılır
                    besleme sessiz → bildirilen kullanılır
                    ikisi de yok → null
                    para birimi başına ayrı bildirim
Okuma               pencere dışındaki rakam Rate + AsOf ile döner, IsFresh false
Validator           kur ≤ 0 reddedilir · kur yokluğu geçerli
Mühür               iptal kaynağı taşır
Bileşen (vitest)    taze → gösterge · yok → giriş · sapma uyarısı
Tarayıcı 375×667    iki hâl, MaxRateAgeMinutes daraltılarak
```

**Kapsanmayan, ve iddia edilmiyor:** üç ekrandan üç komuta giden uçtan uca bağlantı.
`src/backend/Tests` içinde handler test altyapısı yok. Azaltıcı önlem, kuru **tek bir sınıfın**
çözmesi — üç yerde doğru yapmak yerine bir yerde — ve tarayıcı adımı.

## Kapsam dışı, bilerek

- **Kesilmiş fişin düzeltilmesi.** Bağımsız bir iş, kendi spec'i olacak.
- **`MaxRateAgeMinutes`'ın prod değeri.** Bu tasarımdan sonra 15 dakika bir kayıp değil, yalnızca
  "ne kadar eski kuru kabul ederim" sorusu — ve rakam işletmenin kararı.
- **Kur besleyicisinin kendisi.** Sağlayıcı, tablo ve yazıcı bu tasarımın dışında; buradan yalnızca
  okunuyor.
