# Fiyat ekranı — Faz 1 düzeltmeleri: kur gözcüsü, önbellek sürümleri, eşleştirme güvenliği

**Tarih:** 2026-09-29 · **Durum:** taslak, kullanıcı onayı bekliyor (15 madde sohbette tek tek onaylandı) ·
**Dal:** `feat/tv-price-display` · **Kaynak:** #242 ve 2026-09-29 sohbeti

## Sorun

- Yeni kur TV'ye en kötü ~8 sn'de ulaşıyor: kur kopyası 5 sn + TV hattının 3 sn'lik turu. Birden çok TV'li
  mağazada fiyat tablosunun 3 sn'lik önbelleği buna ekleniyor.
- Ekranı açık her mağaza her turda beş marj tablosunu önbelleksiz okuyor: mağaza başına dakikada ~100
  sorgu, mağaza sayısıyla doğrusal büyüyor.
- Eşleştirme sınırı saldırganı değil TV sayısını yakalıyor (aynı anda 3+ TV'de sorular geri çevriliyor ve
  10 sn kuralıyla çakışıp "kod geçersiz" üretiyor). Yönetim tarafında kod girme sınırı yok (kullanıcı başına
  300/dk ile kod tahmini). Eşleşmemiş TV sonsuza kadar 4 sn'de bir soruyor. Yolda kaybolan "eşleşti"
  cevabı sahipsiz ekran bırakıyor. İki `TryRemove` başka bir kaydı silebiliyor.
- TV'deki bütün saatler cihazın saat diliminde. Fiyat hareketi yalnız renkle gösteriliyor. Duraklatma
  ekranı müşteriye kuyumcunun aboneliğini söylüyor. TL dışında fiyat gösteren ekranda döviz alış = satış.
- Değerleme ayarlarında 10 TL sınırı tek hanelik yazım hatasını (0,50 → 5) geçiriyor; girilen farkın
  sonucu olan fiyat görünmüyor.
- Deploy dosya silerek yapılıyor; resmi, güvenli bir yol yok.
- Dokümanlar bu kararları ve prod ölçümlerini içermiyor.

## Prod'dan doğrulanan gerçekler

`ExchangeRates`, 2026-09-22 → 29, yalnız okuma sorgularıyla:

- Job her okumada **yeni satır ekliyor**, var olanı güncellemiyor. Hafta içi ~4 sn, hafta sonu ~30 sn arayla.
- Hafta içi altın ~4 sn'de bir değişiyor (günde ~16 bin kez); gümüş ~4 sn, euro ~7 sn, dolar ~15–40 sn.
  Pazar günü fiyat hiç değişmedi; Cumartesi son değişiklik 14:00–15:00 arası.
- Mağaza saatlerinde (08:00–22:00) 2 dk'yı aşan yazma boşluğu **hiç yok**. Uzun boşlukların hepsi
  23:55–00:05 ve 02:30–04:30 arasında; en uzunu ~17 dk.
- Tablo ~1 hafta tutuluyor (en eski satır 22.09 05:35). `Provider = 2` hiç yazılmıyor.
- EXCHANGE-RATE-SERVICE.md'deki "hafta sonu 15 dk'da bir" ölçümü (29–30.08) bugün geçerli değil. 20 dk'lık
  pencere ikinci gerekçesiyle (kısa kesintileri kasayı elle fiyata düşürmeden örtmek) doğru kalıyor.

## Karar

**Önbellek değişince silinmez; anahtarına sürüm numarası girer.** HybridCache'te silme mantıksal bir işlem
("bu andan önce oluşanı sayma") ve o anda sürmekte olan bir hesabın sonucunu nasıl saydığı belgelenmemiş.
Silmeye dayanan bir düzende, yarım kalmış eski bir hesap eski değeri geri yazabilir; marjlarda bu, kasanın
bir saate kadar eski marjla satış yapması demek. Sürümle eski hesap yalnız eski anahtara yazar, yeni okuma
yeni anahtara gider — yarış yapısal olarak yok. Üç önbellekte aynı kural: kur kopyası, marjlar, fiyat tablosu.

**Kur değişikliğini tek bir gözcü algılar, TV hatları haber bekler.** SQL'den uygulamaya bildirim kurulmaz
(kapsam dışına bak). Gözcü durursa sistem bugünkü haline döner: kur kopyası ve TV hattı 5 sn'de bir kendini
yeniler.

**Tek sunucu varsayımı sürüyor.** Sürümler süreç belleğinde tutulur, tıpkı eşleştirme kodları ve SSE bus'ları
gibi. İkinci bir sunucu sürüm ilerlemesini görmez; bu, dokümanlara tuzak olarak yazılır.

## Parçalar

### 1. Kur gözcüsü — `RateFeedWatcher` (Infrastructure) ve `IRateFeed` (Application)

- `BackgroundService`. Her 1 sn'de kendi DI kapsamında `SELECT MAX(Id) FROM ExchangeRates` okur
  (kümelenmiş anahtarın ucu, tek satır; tablo kiracıya bağlı değil).
- Okunan değer `RateFeed.Advance(maxId)`'e verilir. `RateFeed.Version` görülen en büyük `Id`'dir ve yalnız
  büyüdüğünde ilerler; her ilerlemede bekleyen herkes uyanır. Küçülen ya da aynı kalan değer hiçbir şey yapmaz.
- `RateFeed` (singleton): `long Version` ve `Task ChangedAsync(CancellationToken)`. Her ilerlemede tamamlanıp
  yenisiyle değiştirilen bir `TaskCompletionSource`.
- Sorgu hata verirse bir sonraki saniye yeniden dener; ilk hata Warning, sonrakiler Debug (akıştaki desen).
- `stoppingToken` ile biter (SSE-SCALING § Shutdown kuralı).
- Sözleşme şartı: fiyat değişince her zaman yeni satır (yeni `Id`). Job bir gün fiyatı yerinde güncellerse
  gözcü göremez, 5 sn'lik yedek yakalar (TV'ye ~10 sn).

### 2. Kur kopyası — `ExchangeRateService`

- Anahtar `exchange-rate-snapshot:{RateFeed.Version}`. 5 sn'lik süre yedek olarak kalır.
- Kopya yüklendiği anın damgasını taşır (süreç içinde artan bir sayaç). `IExchangeRateService` bu damgayı
  verir; fiyat tablosu kendini ona bağlar.
- Kasa için hesap aynı; tek fark, yeni satır geldiğinde kopyanın en geç ~1 sn'de yenilenmesi.

### 3. Marj önbelleği — `TenantRateSheet`

- Beş tablo (hurda, külçe, sikke, has fiyatı, döviz farkı) kiracı başına tek kayıt olarak önbellekte.
  Anahtar `t:{kiracı}:tenant-rates:{mağaza günü}:{marj sürümü}`, süre 1 saat (yedek).
- Marj sürümü: `TenantRatesVersion` (singleton, kiracı → sayaç). `SaveValuationSettingsCommand` işleyicisi
  `SaveChangesAsync` başarılı olduktan sonra ilerletir. Bu beş tabloyu yazan tek kod bu komut (doğrulandı:
  seed, tenant silme, toplu silme yok).
- Mağaza günü anahtarda: o güne girilen has fiyatı gece yarısı kendiliğinden düşer.
- Satırlar liste olarak saklanır, sözlükler her istekte kurulur (`(FineMetal, DisplayCurrency)` demeti JSON
  anahtarı olamaz). Kiracısı olmayan istek (SuperAdmin) önbelleğe girmez, bugünkü gibi boş satır alır.
- Kasa, değerleme ayarları ekranı ve TV aynı önbellekten okur; kayıttan sonraki ilk istek yeni marjı görür.

### 4. Fiyat tablosu — `PriceScreenQuotes`

- Anahtar `t:{kiracı}:price-screen-quotes:{para birimi}:{kur damgası}:{marj sürümü}`, süre 1 dk (yalnız temizlik).
- Tablo hesaplandığı kur kopyasına ve marj sürümüne bağlı; biri değişince anahtar değişir. Aynı mağazanın
  TV'leri aynı anahtarı paylaşır, hesap bir kez yapılır (HybridCache eşzamanlı çağrıları birleştirir).
- Besleme sustuğunda çağrılan önbelleksiz `GetLastKnownMetalGramRateAsync` da böylece mağaza başına kur
  kopyası başına bir kez çalışır.

### 5. TV akışı — `PriceScreenStream`

- 3 sn'lik tur kalkar. Hat `IRateFeed.ChangedAsync` **ya da** 5 sn dolunca uyanır. 5 sn'lik yedek, bir yazmayla
  gelmeyen her şeyi yakalar: gözcünün durması, ekran ayarı değişikliği, abonelik, gece yarısı, kurun eskimesi.
- Tablo değişmediyse bir şey yollamaz. 30 sn'lik ping ve "yalnız cevap veren tur ping yollar" kuralı aynen kalır.
- "Buradayım" kaydı: `TouchEvery` 1 dk, `OnlineWithin` 2 dk.

### 6. Eşleştirme

- **Sınır ikiye ayrılır.** Kod açma (`POST screen/pairing`): IP ağı başına dakikada 10. "Kodum girildi mi?"
  (`POST screen/pairing/complete`): özel politika yok, genel sınır (anonim istekte IP başına 300/dk).
  `appsettings.json`'daki `RateLimiting.PriceScreenPairing` bloğu da güncellenir, çünkü kod varsayılanını eziyor.
- **Kod girme** (`POST /api/PriceScreens`): kullanıcı başına dakikada 10, yeni `PriceScreenClaim` politikası.
- **Kaybolan "eşleşti" cevabı:** toplanan kod `Collect` süresi (1 dk) boyunca durur. Aynı gizli anahtarla
  gelen soru yine "eşleşti" alır (aynı ekran için yeni çerez). Kod ikinci kez talep edilemez.
- **Yarış:** `TryRemove(KeyValuePair.Create(code, entry))`; yalnız görülen kayıt silinir.
- **TV susması:** eşleştirme ekranı 30 dk (3 kod) sonra soru sormayı ve kod açmayı bırakır; ekranda "Bu ekran
  bir mağazaya bağlı değil. Yeni kod almak için ekrana dokunun veya sayfayı yenileyin." yazar. Tuş, dokunma
  ya da tıklama eşleştirmeyi baştan başlatır. Yönetimden silinen TV de aynı yoldan susar.

### 7. TV ekranı

- **Türkiye saati:** bütün tarih ve saatler +03:00'te gösterilir (Türkiye'de yaz saati yok). Kapsam: ekran saati
  ve tarihi, "son güncelleme", "ne zamandan beri" metni ve onun "bugün mü" karşılaştırması
  (`sinceFormat`), gece 04:00'teki sayfa yenilemesi. Uygulama "mağaza günü"nü de Türkiye saatiyle hesaplıyor.
- **Fiyat hareketi:** renge ek olarak ▲/▼. Sütun genişliği oynamaz; yatay ve dikey ekranda kontrol edilir.
- **Duraklatma ekranı:** başlık "Fiyat ekranı şu an kullanılamıyor", açıklama "Güncel fiyatlar için lütfen
  sorunuz." Kuyumcu abonelik durumunu zaten yönetim tarafında (ödeme sayfası) görüyor.
- **TL dışı ekran:** fiyat birimi TL değilse döviz satırları gösterilmez (`PriceScreenBoard.Compose`). Kuyumcunun
  döviz farkı yalnız TL karşısında tanımlı.

### 8. Değerleme ayarları — döviz farkı önizlemesi

- Yeni `GET /api/ExchangeRates/cash-rate?currency=USD|EUR` → `CashRateDto(Currency, Bid, Ask, AsOf)`,
  `AnyTenantRolePolicy` (`gram-rate`'in eşi). Kaynak kasanın kullandığıyla aynı:
  `GetPairSnapshotAsync(...).ChosenRate`. Bugün hiçbir adres kuyumcuya dövizin piyasa satış fiyatını vermiyor
  (durum ekranı yalnız alışı veriyor, satış yalnız SuperAdmin'e açık).
- Döviz kartında her satırın altında, yazılan farkla canlı: "Alış {alış − alış farkı} · Satış {satış + satış farkı}".
  Kur yoksa "Kur yok".
- 10 TL sınırı kaba koruma olarak kalır. Doğrulayıcıdaki eskimiş "dolar kırk civarı" notu güncellenir.

### 9. Deploy betiği — `tools/deploy/Deploy-KuyumSmart.ps1`

- Parametreler: `-Source` (publish klasörü), `-Site` (IIS site klasörü).
- Adımlar:
  1. `app_offline.htm` konur.
  2. `KuyumSmart.Api.dll` yazılabilir olana kadar beklenir (en çok 60 sn).
  3. Kaynak site klasörüne kopyalanır. **Hiçbir dosya silinmez**: `.env`, `logs` ve sunucuya özel dosyalar yerinde kalır.
  4. `app_offline.htm` kaldırılır.
  5. `/readyz` 200 dönene kadar beklenir ve sonuç yazılır.
- Kullanım adımları betiğin başında; CLAUDE.md "Prod" paragrafına betiği gösteren tek cümle.

### 10. Temizlikler

- `valuation-settings.ts`: yanlış yere düşmüş has fiyatı yorumu `gramPriceRules`'un üstüne taşınır.
- `price-screen-list.html`: `<app-empty-state>` `<ul>`'nin dışına alınır.
- TV kimliğinden kullanılmayan `store_id` çıkarılır (doğrulandı: hiçbir TV kodu okumuyor, hiçbir filtre kullanmıyor).
- Akış uç noktasından `.Produces<PriceScreenDto>` kaldırılır; Orval yeniden üretilir.
- `RateLimitPolicies`'deki yeni ve değişen sabitlere açıklama yazılır.

### 11. Dokümanlar

| Doküman | Değişiklik |
| --- | --- |
| `docs/price-screens/PRICE-SCREENS.md` | Gözcü, sürümlü önbellekler, eşleştirme sınırları, susma, Türkiye saati, 1 dk'lık touch |
| `docs/platform/SSE-SCALING.md` | "Fiyat ekranı akışı — bus yok" bölümü gözcüye göre yeniden yazılır; tek sunucu tuzağı |
| `docs/platform/CACHE-SYSTEM.md` | Sürüm anahtarı kuralı ve neden; üç önbellek |
| `…/ExchangeRates/EXCHANGE-RATE-SERVICE.md` | "Hafta sonu 15 dk" yerine yeni ölçüm; kopya anahtarı ve gözcü |
| `docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md` | "Fiyat değişince her zaman yeni satır" kuralı |
| `.claude/CLAUDE.md` | Deploy betiğine tek cümle |

## Kapsam dışı (bilerek)

- **SQL'den uygulamaya bildirim** (SqlDependency, `sp_invoke_external_rest_endpoint`, job'a HTTP adımı): job
  hafta içi zaten 4 sn'de bir yazıyor, kazanç en fazla 1 sn; saate bağlı işler için döngü yine gerekiyor.
- **"Gecikmeli" etiketi ve `RateDate`:** mağaza saatlerinde hiç tetiklenmiyor. Tek kural kalıyor: 20 dk, `QueryDate`.
- **20 dk'lık pencere** değişmiyor.
- **Askıdaki mağazanın TV'si** açık kalıyor, 38. günde (Pasif) duruyor.
- **Eski sekmeden kaydedilen ayarda 400:** asıl çözüm "yeni sürüm var, yenileyin" uyarısı, ayrı issue.
- **Çok sunucu:** sürümler süreç içi.

## Doğrulama

**Önkoşul: Docker Desktop açık.** Gerçek SQL Server testleri (Testcontainers) Docker yokken atlanıyor; atlanan
test doğrulama sayılmaz.

**Testler** (TDD, her biri önce kırmızı):

- `RateFeed`: ilerleme bekleyenleri uyandırır; aynı değer uyandırmaz.
- `RateFeedWatcher`: gerçek SQL'e satır eklenince (sahte saatle) 1 sn içinde ilerler; hatadan sonra devam eder; kapanışta biter.
- Kur kopyası: yeni sürümde yeni satırı görür; eski sürümle başlamış bir yükleme yeni anahtara yazamaz.
- Marj önbelleği:
  - ikinci istek veritabanına gitmez;
  - kayıttan sonra yeni marj okunur;
  - gün değişince has fiyatı düşer;
  - başka kiracı göremez;
  - kayıtla yarışan bir okuma eski marjı geri yazamaz.
- Fiyat tablosu: kur damgası ya da marj sürümü değişince yeniden hesaplanır; aynı mağazanın iki TV'si tek hesap paylaşır.
- Akış:
  - sinyal gelince hemen yollar;
  - sinyal yokken 5 sn'de bakar;
  - ping kuralı aynı kalır;
  - touch 1 dk'da bir.
- Eşleştirme:
  - 1 dk içinde tekrar "eşleşti";
  - kod ikinci kez talep edilemez;
  - `TryRemove` yarışı;
  - kod açma 10/dk, `complete` bu sınıra takılmaz;
  - kod girme kullanıcı başına 10/dk.
- `Compose`: TL dışı ekranda nakit satırı yok.
- Ön yüz:
  - 30 dk susma ve dokununca yeniden başlama;
  - Türkiye saati (cihaz saat diliminden bağımsız test);
  - ▲/▼;
  - duraklatma metni;
  - döviz önizlemesi.

**Uçtan uca** (yerel, KuyumSmartTest): TV tarayıcıda eşleşir; `ExchangeRates`'e yeni satır yazılır ve fiyatın
ekrana düşme süresi 20 kez ölçülür. Hedef: p95 ≤ 1,5 sn.

**Yük:** 300 akış × 10 dk; DB komutları EF log'undan sayılır. Karşılaştırma için önceki ölçüm 148/dk.

| Kalem | Beklenen |
| --- | --- |
| Gözcü | ~60/dk |
| Kur kopyası | ≤ ~15/dk |
| Touch | TV başına 1/dk |
| Marj okuması | ~0 |

**Tarayıcı:**

- TV 1920×1080 ve 1080×1920: ▲/▼, bekleme ekranı, duraklatma metni.
- Yönetim 375×667 ve 1280: döviz önizlemesi.

**Tamamı:** `dotnet build`, `dotnet test`, `npm run lint`, `npm run build`, `ng test`; Orval yeniden
üretiminde sapma yok.
