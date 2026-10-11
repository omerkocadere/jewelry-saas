# Demo veri

Gerçek kuyumcu verisini test DB'de anonimleştirir, prod'daki demo tenant'ına kopyalar, ve
her demo gününde "Bugün" kartlarını doldurur.

> **Satış panelleri artık fişten okur.** Satış raporu, "Bugün" sayfasının satış blokları, trend ve
> satıcı dökümü yalnızca **tamamlanmış fişlerin satırlarını** okur (`Application/Reports/Common/SoldLines.cs`).
> Buradaki araçlar satışı ürünün `Sold*` kolonlarına yazar, fiş üretmez — yani bu verinin satışları
> satış panellerinde **görünmez**; envanter, stok yaşı ve giriş blokları dolar. Aşağıda "panel
> `SoldAt`'tan okur" diyen her cümle bu değişiklikten öncesini anlatır. Satış panellerini demo için
> doldurmak, bu araçların ürünleri bir fişle satmasını gerektirir; o adım henüz yok.

| Ne yapmak istiyorsun | Araç | Hedef DB / tenant |
| --- | --- | --- |
| Prod'dan test'e yeni yedek aldım, ekran görüntüsü alacağım | `run-anonymize-tenant2.ps1` → `01-anonymize-tenant2.sql` | **KuyumSmartTest** / 2 |
| Anonim veriyi canlı demo tenant'ına taşıyacağım | `CloneToTenant1 --target prod` (.NET) | **KuyumSmart** / 1 |
| Test ortamında panel bomboş, grafik yok | `run-anonymize-tenant2.ps1` sonra `CloneToTenant1 --target test` | **KuyumSmartTest** / 1 |
| Bugün demo var, panelin "Bugün" kartları boş | `run-today-tenant1.ps1` → `02-today-tenant1.sql` | **KuyumSmart** / 1 |
| Test DB'yi sıfırdan kurdum, kurlar boş | `run-seed-exchange-rates.ps1` → `03-seed-exchange-rates.sql` | **KuyumSmartTest** / — |
| Test DB'de altın milyemi boş, alış ile satış aynı çıkıyor | `run-seed-valuation-rates.ps1` → `04-seed-valuation-rates.sql` (yalnız altın ayarları; her satırda alış / satış / has milyemi) | **KuyumSmartTest** / 1 |
| Kârlılığı elle doğrulayacağım, HAS tam 7.000 olsun | `05-has-7000.sql` (elle çalıştır, `sqlcmd -I`): HAS 7.000, 14 ayar altın alış 0,570 / satış 0,585 / has 0,570, eski ve yeni çeyrek alış 1,585 / has 1,605 / satış 1,625 | **KuyumSmartTest** / 1 |
| Tenant'ın alım-satım geçmişini sıfırlayacağım (fişler, faturalar, mal alışları, kasa işlemleri ve hareketleri, cari hareketler; cari hesaplar kalır). Fişle satılan parça rafa döner, fişsiz satılan (her satışın fişi olmadan önce satılmış işaretlenen) satılmış kalır | `run-reset-trading-history.ps1` → `06-reset-trading-history.sql` | **KuyumSmartTest** / 1 |

Ortak kurallar (elle çalıştırılan `05` hariç; o yalnızca SQL içindeki `DB_NAME()` kilidine dayanır):

- Bağlantıyı **`src/backend/Api/.env`'den** okur (`TestConnection` / `ProdConnection`). Elle
  bağlantı dizesi girilmez — yanlış veritabanına yazma yolu böyle kapanır.
- **Hedef DB adını iki ayrı yerde** doğrular: `.ps1`/C# bağlantı dizesine, SQL de `DB_NAME()`'e
  bakar. İkisi birden değişmedikçe yanlış hedefe gidilmez.
- **Tek transaction.** Sondaki değişmezlerden biri tutmazsa hiçbir şey yazılmaz.
- Rastgelelik yalnızca `Product.Id` hash'inden (`HASHBYTES`; `NEWID()` yok) — tekrar
  çalıştırılabilir.

```powershell
.\tools\demo-data\run-anonymize-tenant2.ps1               # onay sorar
.\tools\demo-data\run-anonymize-tenant2.ps1 -Force        # sormaz
.\tools\demo-data\run-anonymize-tenant2.ps1 -WhatIfOnly   # sadece hedefi ve mevcut durumu yazar
```

Aşağısı: [anonimleştirme](#neden) · [tenant 1'e kopyalama](#tenant-1e-kopyalama--clonetotenant1) ·
[bugünü doldur](#bugünü-doldur--run-today-tenant1ps1) · [bilinen tuzaklar](#bilinen-tuzaklar)

---

## Neden

**Kimlik.** Gerçek bir kuyumcunun verisiyle çalışıyoruz ve kimlik dört ayrı yerde:

| Nerede | Neden yetmiyor |
| --- | --- |
| `AspNetUsers` ad/soyad/e-posta | tek başına yeterli sanılıyor — değil |
| `Products.SoldByUserFullName` | ürün kartındaki satıcı adı (satış raporları satıcıyı fişten okur); kullanıcıyı yeniden adlandırmak buraya dokunmaz |
| `Tenants.Name`, `Stores.Name` | panelin üst şeridinde ve mağaza filtresinde |
| `Products.ProductName` | *ne* oldukları kadar *nasıl yazıldıkları* da tanıtıcı — "KABURGA KELEPÇE" hepsi büyük, "14k sıfır yüzük zikzaklı" serbest yazım |

**Boş ve tekdüze ekranlar.** Ham veri 2,5 aya sıkışmıştı ve stok/satış dengesi tek yönlüydü:

| | önce | sonra |
| --- | --- | --- |
| Satış trendi | 9 ay sıfır çizgi | 20 ay dolu, mevsimsel |
| Takvim ısı haritası | dörtte üçü boş | tamamı |
| "Önceki yıla göre" rozetleri | hiç çıkmıyor | çıkıyor |
| Stok yaşı 181+ gün kovası | yapısal olarak erişilemez | dolu |
| Stok yeterliliği `Durum` | **10 kategorinin 10'u "Fazla"** | 2 Kritik / 5 Normal / 3 Fazla |

---

## Ne yapıyor

| # | Ne | Nasıl |
| --- | --- | --- |
| 1 | Kullanıcı ad/soyad, e-posta, kullanıcı adı, telefon | `@Names` havuzundan sırayla; `NormalizedEmail`/`NormalizedUserName` da yazılır, **şifreler değişmez**, kilit sayacı sıfırlanır |
| 2 | `Products.SoldByUserFullName` | `(SoldByUserId, SoldByUserFullName)` çiftine göre |
| 2b | Satıcı sayısı | En çok satan `@KeepSellers` kişi kalır, gerisinin **satışları** onlara devredilir (4/3/2/1 ağırlıkla). Hesaplar silinmez. Dokuz satıcının üçü sıfırda seyredince aylık kırılım grafiği okunmaz oluyordu. |
| 3 | Tenant adı → `KuyumSmart`, mağaza adları, açıklamalar, logo | sabit havuz |
| 4 | Ürünün kategorisi | %12'si, tenant'ın zaten kullandığı kategoriler arasında |
| 5 | `ProductName` | `<ayar> Ayar <metal> <model> <kategori>` — "14 Ayar Altın Burgu Bilezik" |
| 6 | Stok/satış dengesi | kategori başına hedef yeterlilik; fazla stok `Satıldı`ya çevrilir |
| 7 | `Created`, `SoldAt`, `LastModified`, `DeletedAt` | aşağıya bakın |

**Kategori ADLARI değiştirilmez.** `Category : BaseEntity<int>` — `ITenantEntity` değil, yani tablo
**global**. "Yüzük"ü yeniden adlandırmak test DB'deki her tenant'ı etkilerdi.

### Tarih ve denge modeli

- **Satışlar** 2025-01-01 → bugün. Aylık ağırlıklar mevsimsel (düğün sezonu ağır, ocak-şubat hafif),
  2026 hafif yukarı trendli ki yıla göre karşılaştırma dolsun. Cumartesi ×1.35, pazar ×0.15.
  Saat dağılımı 09–19, öğleden sonra tepe — ritim grafiği bunu okuyor.
- **Yeterlilik** = aktif stok ÷ (son 90 günün satışı ÷ 3). Üç bandın da ekranda görünmesi için iki
  kaldıraç birlikte kullanılıyor: her kategorinin satışlarından **tam olarak** hedef kadarı son 90
  güne yerleştiriliyor, ve hedefin üstündeki aktif stok `Satıldı`ya çevriliyor. Hedef, kategorinin
  **büyüklük sırasına** göre veriliyor (en büyük hat en çok stok tutar) — adına göre değil, ki
  restore sonrası kategoriler değişse de kural işlesin.
- **Raf süresi** sağa çarpık, üst sınırı kategoriye göre 55–205 gün.
- **Eldeki en eski parça tam olarak `@MaxStockAge` gün** (şu an 383). Bir güç dağılımının en büyük
  örneği sınıra hiç değmediği için en eski satır ayrıca sabitleniyor.
- **Günün henüz gelmemiş saatleri geriye çekilir.** Gün listesi bugünü de kapsıyor ve saatler
  09–19 arasına yayılıyor; script gün içinde koşunca bugüne düşen birkaç satır henüz gelmemiş bir
  saate denk gelip `50011 — geleceğe tarihli satır var` ile bütün koşuyu geri alıyordu. Yani script
  pratikte yalnızca 19:00'dan sonra çalışabiliyordu. Adım **8f** bunları bugünün geçmiş bölümüne
  yeniden yerleştirir — **artık günün her saatinde koşabilir.** Yerleşim yine `Product.Id`
  hash'inden türediği için determinizm bozulmuyor.
- **Satır silinmez, eklenmez.** Yalnızca `State` 1 → 4 olur. `InventoryStocks` ürüne FK ile bağlı
  değil (sayım özeti tutuyor), o yüzden bir yeri kırmaz. Çevrilen ürüne satıcı, para birimi ve
  mevcut satışların gram başı ortalamasından türetilmiş bir fiyat yazılır.

Ayarlamak istersen hepsi dosyanın başında: `@MaxStockAge`, `@MoveShare`, `@KeepSellers`,
`@TodaySales`, `@TodayLeadEvery`, `@SalesFrom`, `@StockFrom`, ve `@Cov` / `@MonthW` tabloları.

---

## Güvenlik

- **`KuyumSmartTest` dışında çalışmaz.** İki ayrı yerde kontrol var: `.ps1` bağlantı dizesindeki
  veritabanı adına bakar, SQL de ilk satırda `DB_NAME()`'e. Prod aynı sunucuda (`KuyumSmart`).
- **Tek transaction.** Commit öncesi **14 değişmez** (`50010`–`50025`): `SoldAt >= Created`,
  geleceğe tarih yok, pencere öncesine düşen `Created` yok, ürün sayısı değişmemiş, `State` ile
  `SoldAt` tutarlı (iki yön ayrı ayrı), en uzun bekleme istenen gün sayısında, kalan satıcı sayısı
  `@KeepSellers`'ı aşmıyor, bugüne satış düşmüş, bugünün birincisi tek adetle birinci değil,
  birincinin sepeti tek kategoriden değil, eski e-posta/kullanıcı adı kalmamış, aynı e-posta iki
  kullanıcıya verilmemiş, yeni e-posta başka tenant'la çakışmıyor. Biri bile tutmazsa hiçbir
  değişiklik kalmaz. Bu bir kez gerçekten işe yaradı: `QUOTED_IDENTIFIER` hatasında veri el
  değmeden kaldı.
- **Yedek almaz.** Bilinçli: test DB istenildiğinde prod'dan yeniden alınıyor.
- **Tekrar çalıştırılabilir.** Rastgelelik yalnızca `Product.Id`'den ve dosyadaki sabitlerden
  türetilir (`HASHBYTES`; `NEWID()` yok).

  İki istisna var:

  - `@Today` — başka bir gün koşarsan tüm dağılım o güne kadar yeniden ölçeklenir. İstenen
    davranış, ama aynı ekran görüntüsünü bekleme.
  - **Satıcı konsolidasyonu (3b) mevcut duruma bakar.** Elenecek satıcıları o anki satış
    sayılarına göre seçtiği için ilk koşudan sonra girdi değişir. Yine de **tek koşuda
    yakınsar**: ikinci koşuda kalan satıcıların hepsi zaten listede olduğu için hiçbir satır
    devredilmez. Aynı şey stok/satış dengesi (7) için de geçerli — taze restore'da ~530 ürün
    çevrilir, ikinci koşuda 0.

---

## Bilinen tuzaklar

**"Bugün" UTC günüdür, yerel gün değil.** `SalesCalendar.cs` → `Today =
DateOnly.FromDateTime(now.UtcDateTime)`, `DayStartUtc` o günün UTC gece yarısı. **+03:00'da bu yerel
saat 03:00 demek:** 01:00'e yazılan bir satış panelde *düne* düşer. `01`'de bu hiç görünmüyor çünkü
saatler zaten 09–19 arasında; `02` yazılırken tam bu sınıra çarpıldı ve koşu `50112` ile geri
alındı. Buraya yeni bir tarih adımı eklersen tabanı yerel gece yarısı değil **UTC gece yarısı** al.

**Panel eski veriyi gösteriyor.** Rapor sorguları önbellekli (`CacheTags`) ve doğrudan SQL yazmak
önbelleği düşürmez. Üç seçenek var, en ucuzu beklemek:

| Seçenek | Süre / maliyet |
| --- | --- |
| Bekle | **En fazla 10 dk.** Redis kayıtlı değil, yani sadece L1 (in-process) var ve `HybridCacheService` L1'i `min(ttl, 10 dk)` ile sınırlıyor. Panel istatistikleri 5 dk |
| SuperAdmin > Önbellek ekranı, etiketi temizle | Anında, yalnızca o tenant |
| Backend'i yeniden başlat | Anında, ama tüm tenantların önbelleğini düşürür — prod'da gereksiz |

Sorgu başına `Expiration`: satış raporu 15 dk, panel istatistikleri 5 dk, tenant raporu belirtilmemiş
(varsayılan). **Ama üçünde de fiilî bayatlık L1 sınırı yüzünden 10 dk'yı geçmiyor** — 15 dk yazan
değeri L2 (Redis) TTL'i olarak okumak lazım ve L2 kurulu değil.

**Giriş adresleri değişir** (şifreler aynı kalır); script sonunda listeyi basar.
`.claude/settings.local.json` içindeki `KUYUMSMART_TEST_EMAIL` tenant 2'ye işaret ediyorsa
güncelle. Eski adresle birkaç kez denemek hesabı kilitler — script kilidi her koşuda sıfırlar.

**sqlcmd bayrakları zorunlu** (`.ps1` bunları zaten veriyor):

| Bayrak | Neden |
| --- | --- |
| `-I` | `QUOTED_IDENTIFIER ON`. sqlcmd bunu varsayılan **kapalı** açar ve `Products` üzerinde filtreli index'ler var — kapalıyken her `UPDATE` `Msg 1934` ile düşer. Dosyanın içine `SET` yazmak çözmez: bu ayar batch ayrıştırılırken okunur ve dosya tek batch. |
| `-f 65001` | Dosya UTF-8; Türkçe karakterler bozulmasın. **Yalnızca klasik ODBC sqlcmd için** — Go tabanlı sqlcmd bu bayrağı tanımıyor ve `'f': Unknown Option` ile düşüyor, girdiyi zaten UTF-8 okuduğu için ihtiyacı da yok. `.ps1` `--version` ile hangisi olduğunu anlayıp bayrağı ona göre veriyor. |
| `-b` | Hata olursa sqlcmd sıfırdan farklı dönsün. |

**Konsolda Türkçe bozuk görünebilir** (`Çarşı` → `Çarsi`) — kod sayfası sorunu, veritabanına doğru
yazılıyor. Doğrulamak için harflere değil kod noktalarına bak:

```sql
SELECT Name, UNICODE(SUBSTRING(Name, 4, 1)) FROM Stores WHERE TenantId = 2;  -- ş = 351
```

**Windows'ta `ToLower()` kullanma.** Makine Türkçe kültüründe `'User Id'.ToLower()` → `user ıd`
(noktasız ı). `.ps1` bağlantı dizesini bu yüzden `ToLowerInvariant()` ile ayrıştırıyor; olmazsa
sessizce Windows kimlik doğrulamasına düşüp "Cannot generate SSPI context" veriyor.
(SQL tarafı etkilenmiyor: veritabanı `Turkish_CI_AS` olduğu hâlde `UPPER('i')` = `'I'` üretiyor,
yani `NormalizedEmail` Identity'nin `ToUpperInvariant`'ıyla uyuşuyor. Ölçüldü.)

---

## Tenant 1'e kopyalama — `CloneToTenant1`

Bu anonimleştirilmiş veriyi **prod'daki tenant 1'e** ekler. Müşteri adayına canlı demo için.

```powershell
dotnet run --project tools/demo-data/CloneToTenant1 -- --target prod             # planı basar, YAZMAZ
dotnet run --project tools/demo-data/CloneToTenant1 -- --target prod --commit    # yazar (EVET onayı sorar)
dotnet run --project tools/demo-data/CloneToTenant1 -- --target prod --undo      # son koşuyu geri alır
```

`--target` zorunlu. `test` aynı kopyayı test DB'deki tenant 1'e (Goldman, tarayıcı testi
hesapları) yazar — test ortamında panel boş kaldığında bunu çalıştır. İki hedefin geri alma durumu
ayrı dosyada (`.clone-tenant1-state.json` / `.clone-tenant1-test-state.json`), biri ötekini ezmez;
geri alınmamış bir koşunun üstüne ikinci kopya reddedilir. Hedef tenant'ın adı da doğrulanır
(`Goldman`), veritabanı adı tek başına yetmez.

**Satışların has mührü kopyalanırken basılır.** Anonimleştirme satışları `SoldFineValue` kolonundan
önce yazıldı, yani kaynakta hiçbirinde has yok; öyle kopyalansa panel adetleri doğru, has
toplamlarını sıfır gösterirdi. Eksik mühür `ProductCost` ile — `Product.MarkSold`'un kendi
çağrısıyla — basılıyor; araç bunun için `Domain` projesine referans veriyor.

Önce bu klasördeki `run-anonymize-tenant2.ps1`'i çalıştır: kopyalanan tarihler kaynaktaki ne ise odur, o
gün "Bugün" kartlarının dolu gelmesi buna bağlı. **Ertesi gün ve sonrası için klonu yenilemeye
gerek yok** — aşağıdaki `run-today-tenant1.ps1` yeter.

**Neden ayrı bir .NET aracı, neden tek bir SQL script değil.** İki bağımsız sebep:

- Prod login'i (`KuyumSmartAdmin`) `KuyumSmartTest`'i göremiyor, yani üç parçalı adla
  `INSERT … SELECT` mümkün değil. Bu doğru bir sınır; açmak yerine kopyalamayı istemci tarafına
  aldık.
- `ShortCode` Sqids ile `(TenantId, ProductId)` çiftinden üretiliyor — T-SQL'de yeniden
  üretilemez, ve hedefte Id'ler yeni.

### Ne değişir, ne değişmez

| Kolon | Ne olur |
| --- | --- |
| `TenantId` | 2 → 1 |
| `Id` | Yeniden atanır. Aralık, `DBCC CHECKIDENT` ile **önceden rezerve edilir** — `ShortCode` Id'yi yazmadan önce bilmek zorunda ve prod canlı |
| `Code` | **Yeniden üretilir.** `{Kategori.Code}-{sıra:D5}`, tenant 1'in mevcut sırasından devam. `UNIQUE(TenantId, Code)` filtresiz ve iki tenant da `YZK-00001` taşıyor — bu adım atlanamaz |
| `ShortCode` | Sqids ile `(1, yeniId)` |
| `StoreId` | Sırayla eşlenir; kaynakta fazla mağaza varsa başa dönerek mevcutlara katlanır. **Mağaza açılmaz:** her mağazanın kasası `CreateStoreCommand` ile açılır, ham SQL'le açılan mağaza kasasız kalır. Üçüncü mağaza gerekiyorsa önce uygulamadan aç |
| `SoldByUserId` + `SoldByUserFullName` | Kaynak satıcılar **satış sayısına göre** hedef kullanıcılara. Düz Id sırası en çok satan kişiyi bir cihaz hesabına bağlıyordu |
| `CreatedBy` / `LastModifiedBy` / `DeletedBy` | Aynı eşleme — kaynak tenant'ın user id'leri prod'a sızmasın |
| `CustomBarcode` | `null`'lanır |
| `SoldFineValue` | Kaynakta varsa aynen, yoksa `ProductCost` ile mühürlenir |
| Kalan 23 kolon | Birebir. İki şema 35/35 kolon, fark yok — üstteki satırlar dışındaki her şey aynen taşınır |

`Categories` **global** ve iki veritabanında Id/Code/Name birebir aynı — kategori eşlemesi yok.

### Güvenlik

- Bağlantılar `.env`'den; hedef DB adı `KuyumSmart` değilse durur. Kaynak bağlantıya tek bir yazma
  ifadesi gitmez.
- **Salt ekleme.** Mevcut hiçbir satır `UPDATE`/`DELETE` edilmez.
- Tek transaction + commit öncesi **12 değişmez** (`CloneWriter.cs`): eklenen satır sayısı, aralıkta
  başka tenant yok, **diğer tenantların ürün sayısı değişmemiş**, hedef tenant toplam ürün sayısı,
  tenant içi kod tekrarı yok, `ShortCode` tekrarı yok, her ürün hedef tenant'ın mağazasında, her
  satıcı hedef tenant'ın kullanıcısı, `SoldAt >= Created`, geleceğe tarih yok, `State` ile `SoldAt`
  tutarlı, tam kartlı her satışta has mührü var. Biri tutmazsa hiçbir değişiklik kalmaz.
- `SqlBulkCopy` `CheckConstraints` ile koşar — varsayılan olarak FK kontrollerini **atlar**, açık
  bırakmak yanlış bir `StoreId`/`CategoryId`'nin sessizce yazılmasını önler.
- **Geri alınabilir.** Yazılan Id aralığı hedefin durum dosyasına (git-ignored) kaydedilir;
  `--undo` tam olarak onları siler ve sayaçları eski değerine döndürür (eski bir koşu mağaza
  açmışsa onu da kaldırır).

### Koşudan sonra

Önbellek. **Backend'i yeniden başlatmaya gerek yok** — beklersen 10 dk içinde kendiliğinden
tazelenir (bkz. [bilinen tuzaklar](#bilinen-tuzaklar)). Hemen görmek gerekiyorsa SuperAdmin'in
etiket bazlı temizliği yeter ve diğer tenantlara dokunmaz:

```
DELETE /api/CacheManagement/tags/t:1:tenant-report
DELETE /api/CacheManagement/tags/t:1:sales-report
```

SuperAdmin yetkisi gerekiyor (`SuperAdminPolicy`). Panelin SuperAdmin > önbellek ekranından da
aynı iki etiket temizlenebilir.

### Kapsam dışı

Ürün görselleri (`ProductImages` satırları + S3 nesneleri) ve `InventoryStocks`. S3 anahtarı
`product-images/{tenantId}/{productId}/{imageId}` biçiminde, yani satırları kopyalamak tenant 1
ürünlerini tenant 2'nin nesnelerine bağlardı — gerçek bir S3 kopyası gerekiyor.

---

## Bugünü doldur — `run-today-tenant1.ps1`

Klon tarihleri kaynaktan birebir kopyalar, yani tenant 1'in **"Bugün" kartları yalnızca klonun
atıldığı gün** dolu gelir. Ertesi gün panelin nabız şeridi sıfırlanır. Bu script klonu yeniden
atmadan bugünü doldurur — canlı demodan hemen önce çalıştır.

**İki ayrı seri, iki ayrı adım.** Fiş öncesi panel "Satılan has altın"ı `SoldAt`'tan, "Eklenen has
altın"ı `Created`'dan okuyordu; bugün satış tarafı fişten okunduğu için yalnızca giriş serisi bu
araçla dolar (bkz. üstteki not). Satışı bugüne taşımak eklenen kartını **doldurmuyor** — ölçüldü, giriş
serisi klon gününde duruyor ve ertesi gün kart bomboş.

```powershell
.\tools\demo-data\run-today-tenant1.ps1              # onay sorar
.\tools\demo-data\run-today-tenant1.ps1 -Force       # sormaz
.\tools\demo-data\run-today-tenant1.ps1 -WhatIfOnly  # sadece mevcut durumu yazar
```

Bağlantıyı `.env` → `ConnectionStrings__ProdConnection`'dan okur; hedef DB adı `KuyumSmart` değilse
durur (SQL içinde ikinci kilit var).

**Satır eklemez, üretmez.** İkisi de mevcut satırların tarihini kaydırır:

| Adım | Ne taşır | Nereden | Hedef |
| --- | --- | --- | --- |
| 2–4 | `SoldAt` + satıcı | önce son **90** günün satışları | `@TodaySales` = 10 adet |
| 5 | `Created` (+ `LastModified`) | önce son **30** günün **satılmamış** stoğu | `@TodayIntake` = 20 adet **ve** ≥ `@TodayIntakeGramsMin` = 70 gr |

Bu iki sayı keyfî değil, **panelin kendi sabitlerinden türetildi** —
`GetTenantReportQuery.cs`'e bakıp seçildiler, ve o dosya değişirse bunlar da değişmeli:

| Sayı | Nereden | Neden tam orası |
| --- | --- | --- |
| Satış **90** gün | `MaxRecentSalesDays = 90` | Yeterlilik = aktif stok ÷ (son 90 günün satışı ÷ 3). Pencerenin **içindeki** bir satışı bugüne taşımak yine pencerenin içi — pay da payda da değişmiyor. 90'ın dışından çekmek pencereye satış **ekler** ve tablo kayar |
| Giriş **30** gün | `AgeBuckets` = (0,30) (31,90) (91,180) (181,–) | En genç kova 30 gün. 30 günden taze bir parçayı bugüne çekmek onu **aynı kovada** bırakıyor, yani kova sayıları birebir aynı kalıyor. "En uzun bekleyen ürünler" en **eski** stoğu gösterdiği için bu aralıktan zaten etkilenmiyor |

Ölçüldü: koşudan sonra kovalar (340/258/270/402) ve en uzun bekleme (385 gün) birebir aynı kaldı.

### Havuz neden pencere değil, tercih sırası

İlk sürümde iki havuz da sabit genişlikte bir pencereydi — "son 14 gün" — ve bu sessizce **kendini
yiyen** bir tasarımdı. O pencereye giren satırlar yalnızca önceki koşunun oraya damgaladığı
satırlar: script bir kohortu her gün yeniden "bugün" diye mühürlüyor. 14 gün koşulmazsa kohort
pencereden düşüyor, havuz boşalıyor ve koşu `50105`/`50106`/`50107` ile **tamamen** geri alınıyor.

Yakalandığında bir gün kalmıştı: 2026-09-03'te iki havuz da tek güne (08-21) yığılmıştı, ertesi
gün demo sabahı script patlayacaktı.

Asıl hata sayının küçüklüğü değil, **tek sayının iki iş birden yapmasıydı**: bir kalite tercihi
("taze stoktan çek ki kovalar kaymasın") ve bir canlılık şartı ("bu script 14 günde bir koşmazsa
ölür"). İkincisi birincinin istenmeyen yan etkisiydi — kimse öyle bir kural yazmamıştı.

Artık pencere yok, **sıralama** var. Aday kümesi tüm uygun satırlar; seçim üç anahtarla sıralanıp
tepeden alınıyor:

| # | Anahtar | Ne yapar |
| --- | --- | --- |
| 1 | **kuşak** | güvenli aralıkta mı (üstteki tablo). Güvenli olanlar önce |
| 2 | **yaş** | yalnızca güvenli aralık **bittiğinde** devreye girer; orada en tazeden başlar ki mecbur kalınan bozulma en küçük olsun |
| 3 | **hash** | güvenli aralık içinde belirleyici ama değişken seçim; aynı bilezik her gün "bugün geldi" diye çıkmasın |

Güvenli aralıkta yeterli satır varsa 1 ve 2 sabit kalır ve seçimi yalnızca 3 yapar — yani **normal
kullanımda davranış eski sürümle birebir aynı**. Fark yalnızca havuz tükendiğinde görünür: koşu
patlamak yerine uzanıyor ve ne kadar uzandığını `UYARI:` satırıyla basıyor. Cliff yerine eğim.

Prod verisiyle ölçüldü — "script N gündür koşulmamış" senaryoları:

| Boşluk | Satış havuzu | Giriş havuzu | 5a'nın gram kapasitesi (taban 70 gr) |
| --- | --- | --- | --- |
| 0 gün | 10/10, tamamı güvenli | 20/20, tamamı güvenli | 299 gr |
| 14 gün | 10/10, tamamı güvenli | 20/20, tamamı güvenli | 299 gr |
| 30 gün | 10/10, tamamı güvenli | 20/20, güvenli dışı | 753 gr |
| 60 gün | 10/10, tamamı güvenli | 20/20, güvenli dışı | 683 gr |
| 120 gün | 10/10, güvenli dışı | 20/20, güvenli dışı | 566 gr |
| 365 gün | 10/10, güvenli dışı | 20/20, güvenli dışı | 163 gr |

Eski sürüm 14 günden sonrasının hepsinde `0` bulup düşüyordu. `50105`/`50106`/`50107` hâlâ duruyor
ama anlamı değişti: artık "son N gün boş" değil, **"tenant'ın tüm geçmişinde yeterli satır yok"**
demek — pratikte yalnızca bomboş bir tenant'ta tetiklenir.

**Girişte neden iki hedef birden.** Kart gram basıyor ama seri adet de çizdiriyor, ve havuzun
dağılımı çarpık: 159 adet 14 ayar ortalama 1,96 gr, 26 adet 22 ayar ortalama 14,5 gr. Sadece adet
hedeflenince hash sırası hafifleri öne çekip 22 parçayı 29 gr'da bıraktı — haftanın en zayıfı.
Sadece gram hedeflenince 5 parça 70 gr ediyor ve gün adet serisinde bomboş görünüyor. Bu yüzden
adım 5 iki kotalı: önce gram tabanını taşıyan ağır parçalar, sonra adet tamamlama.

Ağır parçalar "en ağırı al" ile değil, **en ağır 12 içinden hash ile** seçiliyor: düz sıralama aynı
bileziği her gün yeniden "bugün geldi" diye gösterirdi, çünkü parça satılmadığı için ertesi gün
havuza geri düşüyor.

**Tekrar çalıştırılabilir.** Sayılar yine hedefte kalır: üstüne eklemez, eksiği tamamlar. İkinci
koşuda yalnızca saatler o ana kadarki pencereye yeniden yayılır.

### "Bugün" UTC günüdür

Ayrıntısı [bilinen tuzaklar](#bilinen-tuzaklar)da. Kısası: panelin günü UTC gününde başlıyor, yani
+03:00'da yerel 03:00'te. Script pencerenin tabanını buna göre alıyor — yerel gece yarısı değil.

| Ne zaman koşarsan | Saatler nereye düşer |
| --- | --- |
| 09:00 – 19:00 arası | iş saatleri, 09:00'dan o ana kadar — istenen görünüm |
| 19:00'dan sonra | 09:00 – 19:00, tam iş günü |
| 03:00 – 09:00 arası | 03:00'ten o ana kadar; sayılar doğru, saatler erken. Demo saatinde tekrar koş |
| 00:00 – 03:00 arası (03:00'ün kendisi hariç) | UTC günü henüz dönmedi — script hâlâ ÖNCEKİ UTC gününün (yerel takvimde "dün") 09:00–19:00'ına yazar, tam iş günü. Panelin "Bugün"ü de o UTC günü olduğu için bu doğru davranış, ama yerel saatle bakan biri tarihi "dün" sanır |
| Tam 03:00 – 03:01 arası (~1 dakika) | UTC günü yeni döndü ve henüz pencere yok — `50103` ile durur (yazmadan). Bir dakika sonra tekrar dene |

### Değişmezler

Tek transaction, sonda **12 kontrol** (`50110`–`50122`): ürün sayısı, satılmış ürün sayısı, bugünkü
satış sayısı hedefi tutuyor, bugün eklenen has altın gram tabanının üstünde, giriş adedi hedef
aralığında, giriş yapan satırda `LastModified >= Created`, geleceğe tarih yok, `SoldAt >= Created`,
`State` ile `SoldAt` tutarlı, bugünün her satıcısı tenant 1'in kullanıcısı, bugünün her gram bazlı
altın satışında has mührü (`SoldFineValue`) var — adım 4b eksik olanı `Product.MarkSold`'un
formülüyle tamamlıyor — ve **bugünün en çok satan kişisi berabere değil** (düz dağıtım "en çok
satan kişi: 1 adet" gösteriyordu). Biri tutmazsa hiçbir değişiklik kalmaz.

Gram kontrolü kartın kendi hesabıyla yapılıyor — `PureGrams` yalnızca `GramBased` + `Gold` + `Purity`
dolu satırları topluyor, ayar katsayıları `Karat.cs`'teki tabloyla aynı. Adet tutup gramın sıfır
çıkması mümkün; kart "20 parça eklendi, 0 gr" diye okunurdu.

`Created`'ı ileri taşımak satırın eski `LastModified`'ını kendisinden önce bırakıyor — üründe
"oluşturulmadan önce güncellenmiş" bir damga. Adım 5b damgayı `Created`'a eşitliyor; ilk koşuda tam
olarak taşınan 22 satır bu duruma düşmüştü.

`State` kontrolü bilerek dar: `State = 4 → tarih var` ve `State = 1 → tarih yok`. "`State <> 4` ise
`SoldAt` boş olmalı" **yanlış** olurdu — satılmış bir ürün çöpe atılınca `State` 4'ten 3'e geçiyor
ama satış bilgisi duruyor; ürün kartı ve stok raporu bunu okur. Tenant 1'de bu şekilde 352
meşru satır var.

### Koşudan sonra

Beklemek yeterli: **en fazla 10 dk** (panel istatistikleri 5 dk) sonra kendiliğinden tazeleniyor —
nedeni [bilinen tuzaklar](#bilinen-tuzaklar)da. Backend'i yeniden başlatma. Hemen görmek
gerekiyorsa SuperAdmin > Önbellek ekranından `t:1:tenant-report`, `t:1:sales-report`,
`t:1:stores`.
