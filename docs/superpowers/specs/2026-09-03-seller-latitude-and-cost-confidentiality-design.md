# Satıcının pazarlık payı, ve maliyetin gizlenmesi

**Tarih:** 2026-09-03 · **Durum:** onaylandı, uygulanacak

## Sorun

Mağaza personeli bir ürünü açtığında maliyeti, hedef kârı ve marjı görüyor.

```
StoreStaff  GET /api/Products/scan/YZK-00007
  costPureGoldGrams 1,370   targetPureGoldGrams 1,781
  workmanship 0,1           profitMargin 30
```

Sebep tek satır — `ScanProductQuery.cs:84`:

```csharp
var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == dto.TenantId;
if (!isOwner && !isSuperAdmin) NullConfidentialFields(dto);
```

`isOwner` **aynı tenant** demek, **yönetici** demek değil. Satıcı da tenant'ın üyesi olduğu için gizleme
hiç çalışmıyor. Aynı dosyada 12 satır yukarıda doğrusu yazılı ve `SaleOutcome`'a uygulanmış:
`isOwner && currentUser.IsAnyAdmin`.

İkinci, daha sessiz sızıntı: `GetProducts` ve `GetProductById` maliyeti null'lıyor ama **işçiliği ve
marjı bırakıyor**, ve maliyet onlardan iki çarpma uzakta — `(0,100 + 0,585) × 2 = 1,370`. Ürün
ekranının kendi alt satırı bu hesabı zaten yazıyor: *"1,170 altın + 0,200 işçilik"*.

## Neden yalnızca gizlemek yetmiyor

Satıcı maliyeti bugün **pazarlık sınırını kendi hesaplamak için** kullanıyor. Kimse ona sınırını
söylememiş. Maliyeti kaldırıp yerine bir şey koymazsak tezgahta kör kalır ve her pazarlıkta patronu
arar.

**Bu yüzden iki iş aynı sürümde çıkar.** Kural, maliyetin yerine geçen şeydir; kontrol değil, ikame.

## Kararlar ve gerekçeleri

| Karar | Gerekçe |
| --- | --- |
| Dükkân geneli **tek yüzde** | Satıcı ezberleyecek. Kategori başına ayrı yüzde ezberlenemez, ekrandan bakmak gerekir, ekrana yazılınca müşteri görür. |
| Ürün ekranında satıcıya **hiçbir rakam yok**, sadece etiket | Müşterinin görebildiği tek ekran orası. "En az ₺11.220" yazmak maliyeti göstermekten beterdir: pazarlığın cevabını müşteriye verir. |
| Satış ekranında **"En az" görünür** | Müşteri POS'u görmüyor. Satıcının ezberlemesine gerek kalmaz. |
| Yöneticiye maliyet **basılı tutunca** | Aynı ürün ekranı müşteriye dönük. Bırakınca kaybolur, ekranda unutulamaz. |
| Kırmızı çizgide satıcı **engellenir**, yönetici **onay verir** | Kod tabanının iki yerde yazılı duruşu: dükkânın ticari kararına yazılım karışmaz. Eski malı zararına elden çıkarmak gerçek bir karardır; satıcının böyle bir yetkisi yoktur. |
| Ayar **mevcut Ayarlar ekranına** girer | `VaultTransferApprovalMode` zaten orada duran bir işletme kuralı. Tek ayar için yeni rota açmak fazlalık. |

## Tasarım

### Tek sayı, iki yön

`TenantSettings.SellerLatitudePercent` — varsayılan `0`.

```
Ürün satışında   taban  = etiket   × (1 − pay/100)
Kıymet alımında  tavan  = standart × (1 + pay/100)
```

`0`'da standart sert limittir. Dükkân sahibi pazarlık payı vermek isterse yükseltir.

**Simetrik ve tek sayı** olması, satıcının aklında tutabildiği tek şeklidir: *"%10'a kadar
kırabilirim, %10'a kadar fazla verebilirim."*

### Kırmızı çizgi — gerçek zarar

Paydan bağımsız, her zaman hesaplanır:

| İşlem | Kırmızı çizgi |
| --- | --- |
| Ürün satışı | maliyetin altı |
| Hurda alımı | malın içindeki hastan fazlası |
| Sarrafiye / döviz alımı | piyasa kurundan fazlası |

Satıcı zaten paya takılır ve buraya ulaşamaz. Yönetici **onay sorusu** görür, geçebilir.

### Katmanlar

**Domain — `SalePolicy` (saf aritmetik, DB'siz test edilir)**

Bir satırın fiyatını, dükkânın figürünü ve rolü alır; `Allowed` / `NeedsConfirmation` / `Refused`
döner. `SaleProfit` ve `VaultPositionMath` ile aynı kalıp: kural burada yaşar, burada test edilir,
handler yalnızca satır besler.

**Application**

- `ProductConfidentiality.Redact(dto, showsCost)` — `Application/Products/Common/`. Gizli alanların
  **tek** listesi: `CostPureGoldGrams`, `TargetPureGoldGrams`, `Workmanship`, `ProfitMargin`,
  `FixedCost`, `FixedCostCurrency`. Üç okuma yolu da bunu çağırır; kapı `currentUser.IsAnyAdmin`.
  `ScanProductQuery`'deki `isOwner` sahiplik alanları (mağaza adı, durum, uyarılar) için kalır.
- `UpdateSellerLatitudeCommand` + endpoint — mevcut `UpdateVaultTransferApproval` kalıbı, ayar başına
  bir komut.
- `CompleteSaleDocumentCommand` — `SalePolicy`'yi uygular, `Result.Failure` döner. Validator'a değil
  handler'a konur: standardı ve maliyeti handler zaten hesaplıyor, validator'a taşımak aynı
  fiyatlamayı ikinci kez yapmak olurdu.

**Hata kodları** — `SaleDocumentErrors`:
`Sale.Price.BelowSellerFloor` · `Sale.Price.AboveSellerCeiling` · `Sale.Price.BelowCost` ·
`Sale.Price.AboveMetalContent`

Satıcıya giden mesajlarda **rakam yok**: *"Bu fiyat yetkin dışında."* Bir rakam maliyeti geri verirdi.

### Ekranlar

**Ayarlar** — yeni satır, `?` rehberli:

```
Satıcının pazarlık payı   [ %0 ]
```

Rehber: payın ne işe yaradığı, `0`'ın ne demek olduğu, ve satıcının maliyeti görmediği.

**Ürün detay** — müşterinin görebildiği tek ekran:

- Satıcı: yalnızca etiket. Maliyet bloğu sunucudan gelmiyor, bileşen kendini gizliyor.
- Yönetici: fiyata **basılı tutunca** maliyet belirir, **bıraktığında kaybolur**.
  - Tek jest, Pointer olaylarıyla: parmak, fare ve kalem aynı kod.
  - 250 ms'de solgun belirmeye başlar (bastığını anlarsın), 600 ms'de tam görünür.
  - Masaüstünde ayrıca `Alt` basılı tutmak.
  - Hiçbir görsel iz yok: ikon, çerçeve, imleç değişikliği yok. `cursor` ok olarak kalır.

**POS** — müşteri görmüyor:

- Satıcıya taban/tavan rakamla yazılır.
- Sınır aşılırken `Tamamla`'dan **önce** uyarı; veresiye uyarısının kalıbı.
- Yönetici kırmızı çizgiyi aşarsa `ConfirmDialogHelper` ile onay sorulur.

## Test

**`SalePolicyTests`** — saf, DB'siz:
- `AtZeroLatitude_TheStandardIsTheSellerLimit` — payın `0` hali, bu işin var olma sebebi
- `Latitude_WidensBothDirectionsEqually`
- `ASellerNeverReachesTheRedLine_BecauseTheLatitudeBindsFirst`
- `AnAdminBelowCost_NeedsConfirmationRatherThanRefusal`
- `BuyingAboveTheMetalContent_IsRefusedForEveryone`

**`ProductConfidentialityTests`** — gizli alanları **tek tek sayar**, böylece DTO'ya yarın eklenen bir
para alanı unutulursa test düşer.

**Rol denetimi** — `roles.mjs` üç hesabı da API'den yoklar; ekrandan değil.

## Kapsam dışı (bilerek)

- **Gün Sonu, Kasa Pozisyonu, fiş detayı.** Müşteri görmüyor; maliyet orada açık kalır.
- **Kategori bazlı pay.** Tek sayı ezberlenebilir olduğu için seçildi; ihtiyaç doğarsa eklenir.
- **Onay akışı** (satıcı ister, yönetici onaylar). Tezgahta müşteri beklerken ağır kalır.
