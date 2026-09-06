# Tek kâr modeli — Muhammet Bey'in kârlılık hesabına uyum

**Tarih:** 2026-09-06 · **Dal:** `feat/tek-kar-modeli` · **Dönüş noktası:** `checkpoint/kar-modeli-oncesi`

## Neden

Kuyumcu iki ekranda iki farklı "kâr" görüyor: Gün Sonu'nda fişlerin kârı, Kasa Pozisyonu'nda
kasanın kârı. İkisi de doğru hesaplanıyor, ikisi de aynı kelimeyle adlandırılıyor, ve hiçbiri
"bugün ne kazandım" sorusunun tamamını cevaplamıyor.

Hedef müşteri (Muhammet Bey) kendi eski sisteminden geliyor. Orada **tek kâr** var: her hareketin
kendi kârı, fişte toplanır. Sistem ona uyacak — biz onu kendi modelimize ikna etmeye
çalışmayacağız.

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
| Toplam işlem kârı `0,3443 + 0,0534 = 0,3977` | `SaleProfitTotals.TotalProfit = ItemProfit + TenderProfit` | ✅ |
| Tahsilat şekli satış kârını değiştirmemeli | `SaleDocumentTender.Cost` yalnız `LineAmount`'tan türer; komisyon ayrı | ✅ |
| Her hareket ayrı satır, kendi HAS karşılığı ve kârıyla | `movement-rows.ts` → `MovementCode` (`AS`/`NG`/`HG`) | ✅ |
| Rapor: ürün / personel / şube / günlük-haftalık-aylık | `GetProfitReport` — `ByProduct`, `BySeller`, `ByStore`, `Daily` | ✅ |
| Rapor: **hurda alımlarından** oluşan HAS kârı | Yalnız toplam var, varlık kırılımı yok | ⚠️ eksik |
| *"İleride bu nakit kullanıldığında oluşabilecek ayrıca kâr veya zarar"* | Kasada var, fişte ve Gün Sonu'nda **yok** | ❌ eksik |

**Sonuç: model doğru, iki boşluk var.** Muhammet Bey'in istediği hesabın tamamı zaten kurulu.
Değiştirilecek olan kâr tanımı değil, kasadan çıkan bir satırın maliyetini nereden aldığı.

## Doğrulama — eski sistemin ekranı ↔ mevcut kod

Ekran görüntüsündeki hurda alım fişi (fiş 19391, has kuru 7.103,59):

| Hareket | Eski sistem | Bugün bizde | Yeni kuralla |
| --- | --- | --- | --- |
| Hurda Alışı 10,1 gr 22K | maliyet `9,21` · satış `7,04` · **kâr `2,17`** | aynı kural (`0,890` vs `0,912` milyem farkı ayarlardan) | değişmez |
| Nakit Çıkışı 50.000 ₺ | maliyet `6,99` · satış `7,02` · **kâr `0,03`** | **`0,000`** | **`0,03`** |
| Fiş başlığı | **`2,20 gr`** | eksik | tam |

Eski sistemin `maliyet 6,99 has` satırı, kasanın nakit için tuttuğu **taşıma değeridir** — bizim
`VaultPositionMath.Replay`'in ürettiği ağırlıklı ortalamanın aynısı. Yani eski sistemde de kasa
maliyet tabanı var; farkı, o rakamın **fişin içinde** durması ve fişin kârına girmesi.

**İşaret kuralı.** Etiketler sabit, çıkarma yöne göre dönüyor:

```
giren hareket : kâr = maliyet − değer      (hurda: 9,21 − 7,04 = 2,17)
çıkan hareket : kâr = değer − maliyet      (nakit: 7,02 − 6,99 = 0,03)
```

**Sözcük seçimi.** Eski ekran `satış / maliyet / kar` diyor; bizim sözlüğümüz
`getirdiği / maliyet / kâr`. Muhammet Bey'in **yazdığı** metin `maliyet / hedef kâr / gerçekleşen /
kâr` kullanıyor — bizim sözlüğümüzle aynı. Yazılı metin birinci öncelik olduğu için mevcut sözlük
korunur; eski ekranın üç rakamlı yapısı ve sırası (değer, maliyet, kâr) alınır.

## Bulunan iki boşluk

**1 · Kasadan çıkan malın maliyeti yanlış yerden geliyor.**
[`CompleteSaleDocumentCommand.cs:629`](../../../src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs)
kasadan çıkan bir satırı `LineCosting.FromStandard` ile, yani **dükkânın kendi satış listesiyle**
maliyetliyor. Bu bir kâr değil, listeye göre sapmadır.

Bu tenant'ın gerçek ayarlarıyla (DB'den doğrulandı):

| Ayar | Alış milyemi | Satış milyemi |
| --- | --- | --- |
| 22K | 0,8900 | 0,9160 |
| 24K | 0,9850 | 0,9950 |

Kasadaki 20 gr 22K hurda `17,800 has`'a girmiş, içinde `18,320 has` var. Listeden satarsan:

```
bugün  : maliyet = 20 × 0,916 = 18,320  →  kâr 0,000
doğrusu: maliyet = kasanın ortalaması   →  kâr 0,520
```

**2 · Nakdin kur farkı fişte yok.** Aynı kusurun para tarafındaki hâli: par para satırının maliyeti
nominal değeri sayılıyor, kasanın taşıma değeri değil. Eski sistemin `0,03`'ü buradan geliyor.

**Tek değişiklik ikisini birden kapatıyor**, çünkü ikisi de aynı satır: kasadan çıkan bir kıymet.

## Kural

> **Rafta duranın kârını fiş hesaplar — ürünün kendi maliyetinden.
> Kasada duranın kârını kasa hesaplar — taşıma değerinden.
> "Kâr" kelimesi uygulamada tek yerde geçer: fişte.**

Muhammet Bey'in `AS` (raf) / `NG`–`HG` (kasa) ayrımının aynısı.

## Karar — taşıma değeri nereden gelir

| | Nasıl | Bedeli |
| --- | --- | --- |
| **A · Fiş kasadan sorar** ⭐ | Fiş açılırken kasanın o anki taşıma değeri bir kez okunur; fişin bütün satırları o değere göre maliyetlenir | Fiş başına 2 ek sorgu · taşıma değeri için tablo/sütun yok |
| B · Harekete kâr mühürlenir | `VaultPosting` çıkan harekete kârı yazar | Yeni sütun + migration + iptalde ters kayıt taşıma değerini taşımalı |
| C · Kasa canlı pozisyon tablosu tutar | `VaultCostBasis` çıpadan canlı satıra döner | Yeni tablo + migration + sessizce bozulabilen yeni değişmez |

**A seçildi.** Gerekçe tek ve teknik: **çıkan mal ortalamayı oynatmaz** —
`VaultPositionMath.Replay`'in kendi cümlesi, *"selling half your gold does not change what the rest
cost."* Ortalamayı sadece **giren** mal oynatır. O yüzden bir fişin bütün çıkan satırlarını, fiş
açıldığı andaki ortalamaya göre maliyetlemek matematiksel olarak tam doğrudur; satır sırası
sonucu değiştirmez. B ve C aynı sonucu daha çok makineyle veriyor.

**Kayda geçsin:** bir fiş aynı kıymeti hem alıp hem verirse (nakit girip para üstü çıkması),
çıkan satır **fişin açıldığı andaki** ortalamaya göre maliyetlenir — giren satırın oynattığı yeni
ortalamaya göre değil. Bir fiş tek andır; bütün satırları tek has kuruyla mühürlendiği gibi tek
ortalamayla da maliyetlenir.

## Değişiklikler

### Backend

**`Application/Vaults/Common/VaultCarryingValues.cs` — yeni**

Verilen kıymet kümesi için birim taşıma değerini has cinsinden döndürür. Mevcut
`VaultPositionReader`'ın replay'ini daraltır; yeni aritmetik yok.

```csharp
internal sealed class VaultCarryingValues(IApplicationDbContext context)
{
    /// <summary>Her kıymetin bir biriminin has cinsinden taşıma değeri.</summary>
    /// <remarks>Mührü eksik hareketi olan kıymet listeye hiç girmez — bkz. Kenar durumlar.</remarks>
    public Task<IReadOnlyDictionary<ValuableRef, decimal>> ReadAsync(
        IReadOnlySet<ValuableRef> assets, CancellationToken cancellationToken);
}
```

**`Domain/Sales/SaleProfit.cs`**

`LineCosting.FromStandard` yerine `LineCosting.FromVault(pureGoldRate, unitCarryingValue, quantity)`.
`FromStandard` silinir — kasadan çıkan satırın maliyeti artık satış listesi değil.

**`Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs`**

`BuildItemsAsync` fişin kasadan çıkan kıymetleri için taşıma değerlerini bir kez okur, her satırı
ondan maliyetler. `StandardValueAsync(..., ValuationSide.Sell, ...)` **kalır** — satır altında
"standart satış değeri" olarak gösterilir ve `PriceLines`'ın sarı çizgisi olmaya devam eder; artık
maliyet olarak kullanılmaz.

**`Domain/Sales/SaleDocument.cs` + `SaleProfit.cs` — hedef sapmasını dürüst tutmak**

Maliyet değişince `TargetVariance` bozuluyor. Bugün `ItemProfit − (Target − Cost)`; `Cost`
kasadan çıkan satır için o satırın kendi kotasyonu olduğundan `Target − Cost` katkısı sıfırdı ve
denge tutuyordu. Yeni maliyet kotasyon değil, o yüzden **etiketi olmayan bir satırın kârı hedef
sapmasına sızar**: kasadan satılan hurdanın `0,520`'si "etiketlerini 0,520 has geçtin" diye okunur.
Etiket yoktu.

Ayrımı taşıyan tek bir sütun eklenir:

```csharp
/// <summary>Kasadan çıkan satırların kârı — ItemProfit'in içindeki, etiketi olmayan pay.</summary>
public decimal DrawerProfitPureGold { get; private set; }
```

```
TargetVariance = (ItemProfit − DrawerProfit) − (Target − Cost)
```

`ItemProfit`, `Cost`, `Target` anlamlarını korur; `Cost` kasadan çıkan satırın taşıma değerini
kapsamaya devam eder, dolayısıyla `Target − Cost` katkısı yine sıfırdır ve `Realized − Cost =
ItemProfit` özdeşliği bozulmaz.

**Bedava gelen kazanç:** Gün Sonu artık kârı Muhammet Bey'in üç harfine ayırabiliyor —
`AS` ürün kârı (`ItemProfit − DrawerProfit`), `HG` hurda alım kârı (`TenderProfit`), kasadan
çıkanın kârı (`DrawerProfit`, eski ekranın `Nakit Çıkışı · 0,03`'ü).

Bir migration gerektirir: `AddDrawerProfitToSaleDocument`. Mekanik, varsayılan `0` — geçmiş
fişlerde kasadan çıkan satırın kârı zaten sıfırdı.

**`Application/Vaults/Common/VaultPositionDtos.cs`**

`RealizedPureGold` satır ve toplam DTO'larından çıkar. `UnrealizedPureGold` kalır — adı ve
açıklaması kâr değil **bugünkü değer farkı** olur.

**`Application/Reports/GetProfitReport/GetProfitReportQuery.cs`**

`ByTenderAsync` eklenir: `ProfitPureGoldGrams != null` olan `SaleDocumentTender` satırlarını
`(Kind, Currency, Purity, GoldCoinId)` dörtlüsüne göre gruplar, kâra göre azalan sıralar.
Muhammet Bey'in listesindeki *"Hurda alımlarından oluşan HAS kârı"* maddesinin karşılığı.

Kendi DTO'su olur, `ProfitRankRowDto` zorlanmaz — o şeklin `Id`'si `int` ve bir kıymetin `int`
kimliği yok:

```csharp
public sealed record ProfitTenderRowDto(ValuableRefDto Asset, int Count, decimal Profit);
```

Etiket sunucuda çözülmez: istemcide `ValuableNamer` zaten var ve orada çözülen ad ekranın geri
kalanıyla aynı olur — `ByStore`'un adı istemciye bırakmasıyla aynı gerekçe.

### Frontend

| Dosya | İş |
| --- | --- |
| `features/vaults/vault-position/` | Baştan yazılır. Kâr satırları çıkar; ekran üç şey söyler: kasada ne var, kasaya kaça girdi, bugün ne eder. Angular 22 signals + PrimeNG 22, 375 px önce. |
| `features/pos/shared/movement-rows.ts` | **Veren taraftaki** par para koruması kaldırılır — kasadan çıkan nakdin has cinsinden taşıma değeri vardır ve eski ekranın `maliyet 6,99`'u odur. Alan taraf (tahsilat) dokunulmaz: par para tahsilatı kâr üretmez, bu Muhammet Bey'in `NG = 0,0000` kuralıdır. Merdiven eski ekranın üç rakamlı yapısını alır: değer, maliyet, kâr. |
| `features/pos/day-summary/earnings-panel/` | Hurda alım kârı sıralaması eklenir (`profit-rank-list` yeniden kullanılır). |
| `public/assets/i18n/{tr-TR,en-US,de-DE}.json` | Üç dosya. `vaultPosition.realized*` anahtarları silinir, `vaultPosition.unrealized*` yeniden yazılır, `reports.profit.byTender` eklenir. |

**Orval** backend sözleşmesi değiştiği için yeniden üretilir (iki terminal).

### Kaldırılan sözcükler

`vaultPosition.realized`, `vaultPosition.help.realized.*`, `vaultPosition.guide.realizedBody`,
`vaultPosition.warn.*` içinde kâra atıf yapanlar. Üç dilde de silinir — geride kalan anahtar,
ekranda görünmeyen bir kavramı canlı tutar.

## Kenar durumlar

| Durum | Davranış |
| --- | --- |
| Kıymetin mührü eksik hareketi var (`UnsealedMovementCount > 0`) | Taşıma değeri **eksik** sayılır, satır maliyetsiz kalır, `UncostedLineCount`'a girer. Ekran zaten "şu kadar satır bu rakama dahil değil" diyor. Sıfır yazılmaz — sıfır "bedavaya geldi" demektir. |
| Kıymet kasada hiç bulunmamış | Olamaz: `VaultBalance.TryApply` yetersiz miktarda hareketi reddeder. Kasadan bir şey çıkıyorsa kasa onu almıştır. |
| Kur beslemesi yok | Fiş yine kesilir, kâr rakamı üretilmez — bugünkü davranış. |
| Fiş iptali | Değişmiyor: `MovementBasis.CarriedFrom` ters kaydı orijinalin mührüyle yazar, `Replay` iptal edilmiş belgeyi bütün olarak düşürür. |
| Elle girilen kasa hareketi (masraf, sayım farkı) | Kâr üretmez — bugünkü davranış. Muhammet Bey'in kârı işlem/fiş bazında. |
| Maliyet tabanı sıfırlama | Yazdığı fark güne kâr yazmaz; sıfırlama geçmişinde durur. Elle yazılan bir rakam kâr üretmemeli. |

## Testler

**`Tests/Vaults/VaultCarryingValueTests.cs` — yeni**

- `CashLeavingAtAHigherRate_EarnsTheDifference` — eski ekranın `0,03`'ü
- `CashLeavingAtALowerRate_BooksALoss` — aynı kural, ters yön
- `ScrapBoughtUnderItsHallmark_EarnsTheGapWhenItLeaves` — `20 × (0,916 − 0,890) = 0,520`
- `AnAssetWithAnUnsealedMovement_HasNoCarryingValue` — sıfır değil, yok
- `OutgoingMovementsDoNotMoveTheAverage` — A kararının dayanağı

**`Tests/Sales/SaleProfitTests.cs` — mevcut, güncellenir**

Muhammet Bey'in iki senaryosu **zaten burada pinli** (`AllCashFis_EarnsExactlyWhatTheRingEarned`,
`HowItWasPaidDoesNotMoveWhatTheSaleEarned`, `ScrapTakenBelowTheShopsOwnMilyem_EarnsItsOwnProfit`).
Bu testler değişmez ve değişmemeli — yeşil kalmaları, değişikliğin onun modelini bozmadığının
kanıtı.

Eski davranışı pinleyen üç test **kasten** değişir:

| Test | Bugün pinlediği | Yeni pinleyeceği |
| --- | --- | --- |
| `CashPaidOutForScrap_IsMeantToFetchExactlyWhatItCost` | ödenen nakit kâr üretmez | taşıma değerine göre kur farkı üretir → **adı da değişir** |
| `ADrawerLineSoldAboveTheShopsOwnQuote_EarnsTheDifference` | maliyet = dükkânın kotasyonu | maliyet = kasanın taşıma değeri |
| `ADrawerLineSoldAboveItsQuote_IsThatMuchAheadOfTheLabels` | kasadan çıkanın kârı hedef sapmasına girer | `DrawerProfit` ayrıldığı için girmez |

**Eklenecek:**

- `DrawerProfitIsExcludedFromTheTargetVariance` — etiketi olmayan satır hedefi kirletmez
- `TheThreeSourcesAddUpToTheTotal` — `(ItemProfit − DrawerProfit) + DrawerProfit + TenderProfit`

## Kapsam dışı — bilerek

- **Dönemsel otomatik çıpa.** Hiç açılış bakiyesi girilmemiş bir dükkânda replay her fişte bütün
  geçmişi okur. Bugün sorun değil (pozisyon ekranı zaten böyle çalışıyor), büyüdükçe olur. Ayrı ve
  küçük bir iş.
- **Kasa Pozisyonu'nun maliyet tabanı sıfırlama akışı.** Çalışıyor, dokunulmuyor.
- **Elle girilen hareketlerin kâra dahil edilmesi.** Muhammet Bey'in modelinde yok.

## Doğrulama

```powershell
dotnet build src/backend/Api            # sıfır hata
dotnet test  src/backend/Tests          # yeni senaryolar dahil yeşil
cd src/angular; npm run lint            # yeni uyarı yok
cd src/angular; npm test                # yeşil
cd src/angular; npm run build           # prod build
```

375×667, karanlık tema, gerçek tarayıcı:

1. Hurda alım fişi kes (nakit çıkışı olan) → nakit satırında **kâr sıfır değil**, kasanın taşıma
   değerine göre hesaplanmış
2. Fiş başlığındaki toplam kâr = satırların kârlarının toplamı, elle doğrula
3. Kasadaki 22K hurdayı listeden sat → Gün Sonu **`+0,520`** diyor (bugün `0,000` diyor)
4. Kasa Pozisyonu'nda **"kâr" kelimesi hiç geçmiyor**; "Kesinleşen kâr" satırı yok
5. Gün Sonu'nda hurda alım kârı sıralaması dolu ve toplamı `tenderProfit` kutusuna eşit
6. Her adımda `scrollWidth === clientWidth`
7. Üç dilde ham anahtar yok
