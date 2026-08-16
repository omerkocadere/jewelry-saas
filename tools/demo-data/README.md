# Demo veri — dokümantasyon ekran görüntüleri için

**KuyumSmartTest** üzerindeki **tenant 2**'yi ekran görüntüsü alınabilir hâle getirir: gerçek
kimliği siler ve rapor ekranlarının hepsini anlamlı veriyle doldurur.

Prod'dan test'e her yeni yedek aldığında bunu çalıştır.

```powershell
.\tools\demo-data\run-anonymize.ps1          # onay sorar
.\tools\demo-data\run-anonymize.ps1 -Force   # sormaz
.\tools\demo-data\run-anonymize.ps1 -WhatIfOnly   # sadece hedefi ve mevcut durumu yazar
```

`.ps1`, bağlantıyı `src/backend/Api/.env` → `ConnectionStrings__TestConnection`'dan okur ve
sqlcmd'yi doğru bayraklarla çağırır. Elle bağlantı dizesi girilmez.

---

## Neden

**Kimlik.** Gerçek bir kuyumcunun verisiyle çalışıyoruz ve kimlik dört ayrı yerde:

| Nerede | Neden yetmiyor |
| --- | --- |
| `AspNetUsers` ad/soyad/e-posta | tek başına yeterli sanılıyor — değil |
| `Products.SoldByUserFullName` | **rapor ekranlarındaki satıcı isimlerinin asıl kaynağı**; kullanıcıyı yeniden adlandırmak buraya dokunmaz |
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
- **Satır silinmez, eklenmez.** Yalnızca `State` 1 → 4 olur. `InventoryStocks` ürüne FK ile bağlı
  değil (sayım özeti tutuyor), o yüzden bir yeri kırmaz. Çevrilen ürüne satıcı, para birimi ve
  mevcut satışların gram başı ortalamasından türetilmiş bir fiyat yazılır.

Ayarlamak istersen dosyanın başındaki `@MaxStockAge`, `@MoveShare`, `@KeepSellers`,
`@TodaySales`, `@SalesFrom` ve
`@Cov` / `@MonthW` tabloları.

---

## Güvenlik

- **`KuyumSmartTest` dışında çalışmaz.** İki ayrı yerde kontrol var: `.ps1` bağlantı dizesindeki
  veritabanı adına bakar, SQL de ilk satırda `DB_NAME()`'e. Prod aynı sunucuda (`KuyumSmart`).
- **Tek transaction.** Sonda dokuz değişmez kontrolü var — `SoldAt >= Created`, geleceğe tarih yok,
  ürün sayısı değişmemiş, `State` ile `SoldAt` tutarlı, en uzun bekleme istenen gün sayısında,
  e-posta çakışması yok. Biri bile tutmazsa hiçbir değişiklik kalmaz. Bu bir kez gerçekten işe
  yaradı: `QUOTED_IDENTIFIER` hatasında veri el değmeden kaldı.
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

**Panel eski veriyi gösteriyor.** Backend rapor sorgularını önbelleğe alıyor (`CacheTags`) ve
doğrudan SQL yazmak önbelleği düşürmez. **Koşudan sonra backend'i yeniden başlat.**

**Giriş adresleri değişir** (şifreler aynı kalır); script sonunda listeyi basar.
`.claude/settings.local.json` içindeki `KUYUMSMART_TEST_EMAIL` tenant 2'ye işaret ediyorsa
güncelle. Eski adresle birkaç kez denemek hesabı kilitler — script kilidi her koşuda sıfırlar.

**sqlcmd bayrakları zorunlu** (`.ps1` bunları zaten veriyor):

| Bayrak | Neden |
| --- | --- |
| `-I` | `QUOTED_IDENTIFIER ON`. sqlcmd bunu varsayılan **kapalı** açar ve `Products` üzerinde filtreli index'ler var — kapalıyken her `UPDATE` `Msg 1934` ile düşer. Dosyanın içine `SET` yazmak çözmez: bu ayar batch ayrıştırılırken okunur ve dosya tek batch. |
| `-f 65001` | Dosya UTF-8; Türkçe karakterler bozulmasın. |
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
