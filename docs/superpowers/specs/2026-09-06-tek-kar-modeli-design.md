# Tek kâr modeli — Muhammet Bey'in kârlılık hesabına uyum

**Tarih:** 2026-09-06 · **Dal:** `feat/tek-kar-modeli` · **Dönüş noktası:** `checkpoint/kar-modeli-oncesi`

## Neden

Kuyumcu iki ekranda iki farklı "kâr" görüyor: Gün Sonu'nda fişlerin kârı, Kasa Pozisyonu'nda
kasanın kârı. İkisi de doğru hesaplanıyor, ikisi de aynı kelimeyle adlandırılıyor, ve hiçbiri
"bugün ne kazandım" sorusunun tamamını cevaplamıyor.

Hedef müşteri (Muhammet Bey) kendi eski sisteminden geliyor. Orada **tek kâr** var: her hareketin
kendi kârı, fişte toplanır. Sistem ona uyacak.

## Doğrulama — Muhammet Bey'in metni ↔ mevcut kod

Değişikliğe karar vermeden önce bütün metin madde madde koda karşı okundu.

| Muhammet Bey | Kod | Durum |
| --- | --- | --- |
| `585 + 100 = 685` → `2,00 × 0,685 = 1,370 HAS` maliyet | `ProductCost.PureGoldOf` — docblock'ta birebir aynı örnek | ✅ |
| `1,370 × 1,30 = 1,781` hedef satış, hedef kâr `0,411` | `ProductCost.TargetPureGoldOf` | ✅ |
| Hedef HAS × satış kuru = müşteriye söylenen TL | `PriceLines` / ürün fiyatlama | ✅ |
| `12.000 / 7.000 = 1,7143` gerçekleşen | `SaleDocumentItem.RealizedPureGoldGrams` | ✅ |
| `1,7143 − 1,3700 = 0,3443` ürün kârı | `SaleDocumentItem.ProfitPureGoldGrams` | ✅ |
| Hedef kâr ile gerçekleşen kâr **ayrı** saklansın | `TargetPureGoldGrams` + `SaleProfitTotals.TargetVariance` | ✅ |
| `AS` kâr üretir, `NG` üretmez (`0,0000`) | Par para tahsilatında `StandardAmount = LineAmount` → kâr 0 | ✅ |
| Nakit girişinde HAS karşılığı **mühürlenir** | `SaleDocumentTender.PureGoldValue` — docblock'un adı "The seal" | ✅ |
| `2,60 × 0,570 = 1,482 HAS = 10.374 ₺` standart alış | `ValuationSide.Buy` + `TenantScrapRate.BuyFineness` | ✅ |
| `10.374 − 10.000 = 374 ₺ = 0,0534 HAS` ek kazanç | `SaleDocumentTender.ProfitPureGoldGrams` — docblock'ta birebir aynı örnek | ✅ |
| Toplam işlem kârı `0,3443 + 0,0534 = 0,3977` | `SaleProfitTotals.TotalProfit` | ✅ |
| Tahsilat şekli satış kârını değiştirmemeli | `SaleDocumentTender.Cost` yalnız `LineAmount`'tan türer | ✅ |
| Rapor: ürün / personel / şube / günlük-haftalık-aylık | `GetProfitReport` | ✅ |
| **"her hareket kendi kâr/zararını ayrıca üretmelidir"** | Yalnız fiş satırları üretiyor; kasa hareketinin kârı yok | ❌ |
| *"İleride bu nakit kullanıldığında oluşabilecek ayrıca kâr veya zarar"* | Kasada var, fişte ve Gün Sonu'nda yok | ❌ |
| Rapor: **hurda alımlarından** oluşan HAS kârı | Yalnız toplam var, kırılım yok | ⚠️ |

**Model doğru, boşluklar yapısal.** Değiştirilecek olan kâr tanımı değil, kârın nerede yaşadığı.

## Doğrulama — eski sistemin ekranı

Ekran görüntüsündeki hurda alım fişi (fiş 19391, has kuru 7.103,59):

| Hareket | maliyet | satış | kâr |
| --- | --- | --- | --- |
| Hurda Alışı 10,1 gr 22K (milyem 912) | 9,21 | 7,04 | **+2,17** |
| Nakit Çıkışı 50.000 ₺ | 6,99 | 7,02 | **+0,03** |
| **Fiş başlığı** | | | **2,20** |

İki gözlem, ikisi de tasarımı belirliyor:

1. **Üç rakam hareketin üstünde durur**, fiş satırının değil. Elle girilmiş bir hareket de aynı üçünü
   taşır.
2. **`maliyet 6,99` kasanın nakit için tuttuğu taşıma değeridir** — bizim replay'imizin ürettiği
   ağırlıklı ortalamanın aynısı. Eski sistemde de kasa maliyet tabanı var; farkı, o rakamın **fişin
   içinde** durması ve fişin kârına girmesi.

**İşaret kuralı.** Etiketler sabit, çıkarma yöne göre döner:

```
giren  : kâr = maliyet − değer      (hurda: 9,21 − 7,04 = 2,17)
çıkan  : kâr = değer − maliyet      (nakit: 7,02 − 6,99 = 0,03)
```

**Sözcük seçimi.** Eski ekran `satış / maliyet / kar` diyor; Muhammet Bey'in **yazdığı** metin
`maliyet / hedef kâr / gerçekleşen / kâr` kullanıyor — bizim sözlüğümüzle aynı. Yazılı metin birinci
öncelik olduğu için mevcut sözlük korunur; eski ekranın üç rakamlı yapısı ve sırası alınır.

## Kök neden — sistem asimetrik

`VaultBalance` **miktarı** canlı bir satırda tutuyor ve replay ona karşı doğrulanıyor. **Maliyetin
böyle bir satırı yok.** O yüzden maliyet, ihtiyaç duyulan her yerde yeniden hesaplanıyor:

- `GetVaultPositionQuery` → `VaultPositionReader` replay eder
- `ResetVaultCostBasisCommand` → aynı replay'i tekrar eder
- Fiş → hiç sormaz, mağazanın satış listesini maliyet sanar

Kullanıcının gördüğü "iki ayrı kâr" bu boşluğun belirtisi. Ekranlardan birini susturmak belirtiyi
gizler, sebebi bırakır.

## Kural

> **Defterin canlı cevabı bir satırda durur. Kasanın tek yazıcısı onu her harekette günceller ve
> hareketin kârını damgalar. Rafta duranın kârını fiş hesaplar — kasadan hiç geçmez.**

Muhammet Bey'in `AS` (raf) / `NG`–`HG` (kasa) ayrımının aynısı.

### Bilgi tek yönde akar

Hiçbir gerçek iki farklı tabandan hesaplanmaz:

| Gerçek | Kimin bildiği | Nasıl akar |
| --- | --- | --- |
| Ürünün maliyeti | Ürün kartı | Fiş hesaplar, kasa görmez |
| Standart alış değeri (pazarlık kazancı) | Fiş — kotasyonu o alır | Fiş → `MovementBasis.AtStandard` → kasa mühürler |
| Kasanın taşıma değeri | Kasa — canlı pozisyon | Kasa → fiş satırının maliyeti |

## Karar — üç seçenek

| | Nasıl | Sonuç |
| --- | --- | --- |
| A · Fiş kasadan sorar | Fiş açılırken replay ile taşıma değeri okunur | İki hesap kalır · sıcak yolda replay · elle girilen hareketin kârı yok · "çıkan mal ortalamayı oynatmaz" varsayımına dayanır |
| B · Sadece harekete kâr mühürlenir | Kâr sütunu eklenir, taşıma değeri yine replay'den | Sıcak yoldaki replay kalır |
| **C · Kasa canlı pozisyon tutar** ⭐ | Pozisyon satırı + hareket kârı, tek yazıcı | Tek hesap · O(1) · her hareketin kârı var · varsayım yok |

**C seçildi.** A ilk planda seçilmişti ve gerekçesi "yeni tablo gerekmiyor"du — bu bir erdem değil,
diff'i küçük tutma içgüdüsüydü. Doğruluk ve kalıcılık ölçütlerinin dördünde de C kazanıyor; A yalnız
risk ve diff boyutunda öndeydi ve ikisi de kriter değil.

## Değişiklikler

### 1 · `VaultAssetPosition` — defterin canlı cevabı

```csharp
/// <summary>
/// Where one valuable stands for this tenant right now: how much the ledger holds, and what it cost.
/// </summary>
/// <remarks>
/// <para><b>The cost's answer to <see cref="VaultBalance"/>.</b> Quantity has had a live row since the
/// beginning and the replay is checked against it; cost had none, so it was recomputed wherever it was
/// needed — by the position screen, by the cost reset, and not at all by the fiş, which used the
/// shop's price list instead. Three answers to one question is what a missing row looks like.</para>
///
/// <para><b>Distinct from <see cref="VaultCostBasis"/>, and the pair is the point.</b> The anchor is
/// what a human declared and is append-only audit; this is what the ledger says now and is overwritten
/// on every movement. Neither can stand in for the other.</para>
///
/// <para><b>Per tenant, never per drawer.</b> Moving metal from the depo to the çekmece is not a
/// purchase; see <see cref="VaultCostBasis"/>.</para>
/// </remarks>
public sealed class VaultAssetPosition : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    // Kind · Currency · Purity · GoldCoinId — benzersiz index (TenantId + dördü)
    public decimal Quantity { get; private set; }        // (18,2), VaultBalance ile aynı hassasiyet
    public decimal PureGoldCost { get; private set; }    // (12,3)
    public int UnsealedMovementCount { get; private set; }
}
```

### 2 · `VaultPositionMath` — tek adım fonksiyonu

```csharp
public static VaultPosition Apply(VaultPosition position, PositionEntry entry)   // yeni, saf
public static VaultPosition Replay(VaultPosition opening, IEnumerable<PositionEntry> entries)
```

`Replay`, `Apply`'ın sıralı katlaması olur. **Canlı güncelleme ve replay aynı fonksiyonu çağırır**, o
yüzden "yeniden kurarsan canlıyı birebir bulursun" bir umut değil, yapısal zorunluluk olur.

`Apply` çıkan hareket için düşülen maliyeti de döndürür — mühür ona ihtiyaç duyuyor:

```csharp
public readonly record struct PositionStep(VaultPosition Position, decimal? RelievedPureGold);
```

### 3 · `VaultMovement` — hareketin kendi kârı

Bir sütun eklenir:

```csharp
/// <summary>What this movement earned, in grams of fine gold. Signed by direction.</summary>
public decimal? RealizedProfitPureGold { get; private set; }
```

`CostBasisPureGold` her iki yönde de **aynı anlama** kavuşur: kasanın verdiği.

- **giren:** ne mal oldu (bugünkü anlam, değişmiyor) · kâr = `CostBasis − Value`
- **çıkan:** ne düşüldü (yeni; bugün `?? PureGoldValue` ile dolduruluyor) · kâr = `Value − CostBasis`

**Geçmiş veri yeni yorumda kendiliğinden tutarlı.** Eski çıkan satırlarda `CostBasis == PureGoldValue`,
yani "düşülen = getirdiği → kâr 0" — uygulamanın bugüne kadar söylediğinin aynısı. Hareket tablosuna
veri migration'ı **gerekmiyor**; kapalı belgeler yeniden yazılmaz.

### 4 · `VaultPosting` — tek yazıcı, artık maliyetin de

`ApplyAsync` şunu yapar: mührü basar → pozisyon satırını bulur/açar → **transfer ise pozisyona hiç
dokunmaz** → `VaultPositionMath.Apply` ile ilerletir → çıkanın düşülen maliyetini ve kârını harekete
damgalar → `VaultBalance`'ı bugünkü gibi günceller.

Fişin sorabilmesi için bir okuma yüzü kazanır:

```csharp
/// <returns>Null when the drawer cannot account for the whole holding — the line stays uncosted.</returns>
public Task<decimal?> CarryingUnitCostAsync(ValuableRef asset, CancellationToken cancellationToken);
```

**Verdiği cevabı iş birimi boyunca saklar** (`_rates` ile aynı kalıp), o yüzden fişin okuduğu rakam ile
hareketin uygulandığı rakam ayrı iki hesap değil, **aynı okumadır**.

### 5 · İptal — numara kalkıyor

`VaultPositionMath.CancelledSources` silinir. Bugün var olma sebebi docblock'ta yazılı: ters kayıt
malı geri koyarken **hangi ortalamadan düşüldüğünü bilmiyordu**. Artık biliyor — orijinal hareket
düşülen maliyeti taşıyor ve `MovementBasis.CarriedFrom` onu aynen geri koyuyor. Miktar sıfır, maliyet
sıfır, kâr sıfır; ortalama hiç kaymıyor. Mühür kârı da taşır, ters kayıt onun negatifini damgalar.

### 6 · Kuru olmayan çıkan hareket — bugünden daha doğru

Çıkan bir hareket **ne düşüldüğünü kur olmadan da bilir** — ortalama zaten has cinsinden. Kur yoksa
yalnız `PureGoldValue` bilinmez, dolayısıyla kâr boş kalır; pozisyon **sağlam kalır**.

Bugün böyle değil: replay onu mühürsüz sayıyor, kıymet "eksik" işaretleniyor. C'de bu düzeliyor, ve
bu önemli — aksi hâlde bir sayım farkı o kıymetin **bütün gelecek fiş satırlarını** maliyetsiz
bırakırdı. Yalnız **giren** bir hareketin mührü eksikse pozisyon eksik olur, çünkü orada gerçekten ne
ödendiği bilinmiyor.

### 7 · Fiş tarafı

`LineCosting.FromStandard` gider, `FromVault(pureGoldRate, unitCarryingCost, quantity)` gelir.
`StandardValueAsync(..., Sell, ...)` **kalır** — `PriceLines`'ın sarı çizgisi ve satır altındaki
"standart satış değeri" ondan gelir; artık maliyet değildir.

**Hedef sapması ayrışır.** `Cost` kotasyon olmaktan çıkınca etiketi olmayan bir satırın kârı
`TargetVariance`'a sızıyor: kasadan satılan hurdanın `0,520`'si "etiketlerini geçtin" diye okunur.
Etiket yoktu. Ayrımı taşıyan tek sütun:

```csharp
/// <summary>Kasadan çıkan satırların kârı — ItemProfit'in içindeki, etiketi olmayan pay.</summary>
public decimal DrawerProfitPureGold { get; private set; }
```

```
TargetVariance = (ItemProfit − DrawerProfit) − (Target − Cost)
```

**Bedava gelen kazanç:** Gün Sonu kârı Muhammet Bey'in üç harfine ayrılabiliyor — `AS` ürün kârı
(`ItemProfit − DrawerProfit`), kasadan çıkanın kârı (`DrawerProfit`), `HG` hurda alım kârı
(`TenderProfit`).

### 8 · Okuyanlar

| Yer | Bugün | Sonra |
| --- | --- | --- |
| `GetVaultPositionQuery` | Bütün defteri replay eder | Pozisyon satırlarını okur, `VaultBalance` toplamına karşı doğrular |
| `ResetVaultCostBasisCommand` | Aynı replay'i tekrar eder | Tek satır okur, çıpayı yazar, satırı yeni değere çeker |
| `VaultPositionReader` | Sıcak yolda | **Yeniden kurma ve mutabakat aracı** — seed migration'ı ve doğrulama testi kullanır |
| Kasa Hareketleri | Kâr göstermiyor | Her satırda maliyet / değer / kâr |

### 9 · Kasa Pozisyonu ekranı

`RealizedPureGold` satır ve toplam DTO'larından çıkar; ekranda **"kâr" kelimesi geçmez**. Üç şey
söyler: kasada ne var, kasaya kaça girdi, bugün ne eder. `UnrealizedPureGold` kalır — kâr değil,
bugünkü değer farkı.

### 10 · Raporlama

`GetProfitReport` `ByTenderAsync` kazanır: `SaleDocumentTender` satırlarını kıymete göre gruplar.
Muhammet Bey'in listesindeki *"Hurda alımlarından oluşan HAS kârı"* maddesi.

Kendi DTO'su olur — `ProfitRankRowDto`'nun `Id`'si `int` ve bir kıymetin `int` kimliği yok:

```csharp
public sealed record ProfitTenderRowDto(ValuableRefDto Asset, int Count, decimal Profit);
```

Etiket sunucuda çözülmez; istemcide `ValuableNamer` var — `ByStore`'un adı istemciye bırakmasıyla
aynı gerekçe.

### 11 · Migration

İki tanesi tek migration'da: `VaultAssetPositions` tablosu + `VaultMovements.RealizedProfitPureGold`.
Ardından **bir kereye mahsus seed**: mevcut çıpa ve hareketlerden `VaultPositionReader` ile her kıymetin
pozisyonu hesaplanır ve satır olarak yazılır. Idempotent bir komut olarak yazılır (`SeedVaultPositions`),
migration içine gömülmez — bir veri işini şema migration'ına gömmek onu geri alınamaz yapar.

## Kenar durumlar

| Durum | Davranış |
| --- | --- |
| Giren hareketin mührü yok | Pozisyon eksik sayılır (`UnsealedMovementCount++`), taşıma değeri **null**, fiş satırı maliyetsiz kalır ve `UncostedLineCount`'a girer. Sıfır yazılmaz. |
| Çıkan hareketin kuru yok | Düşülen maliyet bilinir ve damgalanır; kâr **null**. Pozisyon sağlam kalır. |
| Kıymet kasada hiç bulunmamış | Olamaz: `VaultBalance.TryApply` yetersiz miktarı reddeder. |
| Transfer (drawer → drawer) | Pozisyona hiç dokunulmaz. Alım satım değil. |
| Fiş iptali | Ters kayıt orijinalin mührünü aynen taşır — miktar, maliyet ve kâr sıfırlanır, ortalama kaymaz. |
| Elle girilen hareket (masraf, sayım) | Kendi kâr/zararını taşır ve Kasa Hareketleri'nde görünür. **Gün Sonu'na girmez** — Gün Sonu fişleri toplar, Muhammet Bey'in kârı da işlem bazında. |
| Maliyet tabanı sıfırlama | Farkı çıpaya yazar, güne kâr yazmaz. Elle yazılan bir rakam kâr üretmemeli. |
| Pozisyon defterle tutmuyor | `GetVaultPositionQuery` bugünkü gibi uyarır; replay ile yeniden kurulabilir. |

## Testler

**`Tests/Vaults/VaultCarryingValueTests.cs`** — mevcut, 6 test, ayakta kalıyor. Seed ve mutabakatın
kuralı.

**`Tests/Vaults/VaultPositionApplyTests.cs` — yeni**
- `ReplayIsTheFoldOfApply` — aynı hareket dizisi, iki yol, aynı sonuç. **C'nin ana garantisi.**
- `AnOutgoingMovementRelievesAtTheAverageAndReportsIt`
- `AReversalPutsBackExactlyWhatWasRelieved` — ortalama kaymaz
- `ATransferMovesNothing`
- `AnOutgoingMovementWithNoRate_KeepsThePositionWhole` — kâr null, pozisyon sağlam
- `AnIncomingMovementWithNoSeal_MarksThePositionIncomplete`

**`Tests/Sales/SaleProfitTests.cs`** — mevcut. Muhammet Bey'in iki senaryosunu pinleyen testler
**değişmez ve yeşil kalır**; değişikliğin onun modelini bozmadığının kanıtı. Eski davranışı
pinleyen üçü kasten değişir, ve eklenir:
- `CashPaidOutEarnsWhatTheRateDidWhileTheShopHeldIt` — eski ekranın `0,03`'ü
- `CashPaidOutAfterGoldRose_BooksALoss`
- `ADrawerLineIsMeasuredAgainstWhatTheDrawerPaid`
- `ADrawerLineWithNoCarryingValue_IsCountedRatherThanZeroed`
- `DrawerProfitIsExcludedFromTheTargetVariance`
- `TheThreeSourcesAddUpToTheTotal`

## Kapsam dışı — bilerek

- **Geçmiş hareketlere kâr damgalamak.** Kapalı belgeler yeniden yazılmaz; geçmiş satırlar yeni
  yorumda zaten sıfır kâr diyor ve bu uygulamanın bugüne kadar söylediği.
- **Elle girilen hareketleri Gün Sonu'na katmak.** Muhammet Bey'in modelinde yok.
- **Maliyet tabanını şube seviyesine indirmek.** Transfer kuralını yeniden düşünmeyi gerektirir.

## Doğrulama

```powershell
dotnet build src/backend/Api
dotnet test  src/backend/Tests
cd src/angular; npm run lint; npm test; npm run build
```

375×667, karanlık tema, gerçek tarayıcı:

1. Hurda alım fişi kes → **nakit satırında kâr sıfır değil**, kasanın taşıma değerine göre
2. Fiş başlığındaki toplam kâr = satırların kârlarının toplamı, elle doğrula
3. Kasa Hareketleri'nde her satırda maliyet / değer / kâr — eski ekranın üçlüsü
4. Kasadaki 22K hurdayı listeden sat → Gün Sonu `+0,520` diyor (bugün `0,000`)
5. Kasa Pozisyonu'nda **"kâr" kelimesi hiç geçmiyor**
6. Gün Sonu'nda beş kutu; ürün + kasa + hurda = toplam
7. Bir fişi iptal et → kasa pozisyonu **iptalden önceki rakama birebir** dönüyor
8. `StoreStaff` ile maliyet/kâr hiçbir yerde yok — **API'den de gelmiyor**
9. Her adımda `scrollWidth === clientWidth`, üç dilde ham anahtar yok
