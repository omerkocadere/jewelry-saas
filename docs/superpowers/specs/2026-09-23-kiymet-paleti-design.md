# Kıymet paleti — POS ve kasa girişini modalsız, dokunarak yapmak

**Tarih:** 2026-09-23 · **Durum:** onaylandı ("önerileni yap") · **Yol:** A — yerinde açılan raf

## Sorun

- POS'ta her barkodsuz kalem bir tur: tür düğmesi → modal → açılır liste → miktar → "Satırı ekle" →
  modal kapanır. "2 Yeni Çeyrek + 1 Yeni Yarım + 5 gr 22K" ≈ 18 dokunuş, 3 modal, sepet hep arkada.
- Sikkeler 14 satırlık listede, çoğu "kasada yok" diye gri. Ayar bir listenin içinde; varsayılan 24K
  (bilinçli — yanlış varsayılan fark edilmeden fişe gider).
- Kasa "Hareket ekle", transfer ve sayım aynı soruyu ("hangi kıymet, ne kadar") üçüncü bir biçimde,
  düz bir form olarak soruyor.
- 375 px'te alt bar ekranın ~1/3'ünü kaplıyor.

## Karar

**Paylaşılan şey modal değil, seçici.** POS modalsız kalır (sepet görünür); kasa hareketi modal
kalır (tip, tarih, açıklama var). İkisinin içine de aynı **kıymet paleti** girer.

**Fiyat hızlı yolda sorulmaz.** Dokunuş satırı panonun kur fiyatıyla ekler; pazarlık sepetteki
satıra dokunup bugünkü düzenleme diyaloğunda yapılır. Kurun olmadığı yerde (besleme kesik, fiyatsız
kıymet) dokunuş diyaloğu o kıymet seçili açar — satıcı fiyatı yazar.

## Parçalar

### Backend — fiyat panosu

`GET /api/Valuations/board?Side=&QuoteIn=` → `BoardPriceDto[]` (`Valuable`, `UnitPrice?`,
`RateUsed?`). Tezgâhın fiyatlayabildiği her kıymet, 1 birim için: TRY/USD/EUR nakit, etkin sikkeler,
`GoldBarKarats`, `GoldKarats` (hurda), `SilverBarKarats`. Her biri `IValuationService.ValueAsync` —
tekil sorgunun aynı kapısı; `TenantRateSheet` istek başına bir kez okur, kur servisi kendi 5 sn
önbelleğinde. Önbelleklenmez (canlı kur). Kotasız değil, `AnyTenantRolePolicy`.

### Shared (`shared/valuables/`)

- **`KindButtons`** (POS'tan taşınır — artık iki özellik kullanıyor). `active` girdisi: açık tür
  vurgulanır ve ızgara, raf açıkken tek satırlık kaydırılabilir şeride iner (375 px'te raf ekranda
  kalsın diye).
- **`ValuablePalette`** — bir türün kıymetleri kutucuk olarak. Kutucuk: ad, alt satırda fiyat ya da
  "kasada N", sağ üstte eklenen miktar rozeti. `stock` verilirse kasada olmayanlar gri ve
  "Kasada olmayanlar (N)" altında katlı. `selected` (sayım için) tek kutucuğu vurgular. Çıktı: `picked`.
- **`ValuableQuickAdd`** — palet + satır içi miktar girişi. Adetli kıymet (sikke): dokunuş = +1.
  Gram/para: dokunuş miktar kutusunu açar (varsa mevcut miktarla, par nakitte kalan tutarla dolu),
  Enter/Ekle ile "satırın miktarı bu olsun". Kasa üst sınırı kutunun altında. Çıktı:
  `entered {ref, quantity, replace}`. Eklemede kutucuk kısa bir nabız atar, Android'de 8 ms titreşim.

### POS

- Tür düğmesi rafı açar/kapatır (Kart, Havale yine diyalog). Raf her iki sepette.
- `SaleDraft.itemLineOf/tenderLineOf` + `setItemQuantity/setTenderQuantity`: bir kıymetin satırı
  varsa dokunuş o satıra işler (fiyatı korunur), yoksa panonun fiyatıyla yeni satır.
- Sepet satırında sikke için −/+ (verilen tarafta + kasa stokuyla sınırlı).
- `ItemDialog` / `TenderDialog`: düzenleme, Kart/Havale ve fiyatsız geri dönüş için kalır;
  `preset` girdisi ile seçili kıymet ve miktarla açılabilir.
- Panolar ekran açılınca bir kez yüklenir; raf açıkken 15 sn'de bir, rafın açıldığı anda da yenilenir.

### Kasa

- Hareket ekle ve Transfer: seçim + miktar + "Ekle" kutusu yerine `KindButtons` + `ValuableQuickAdd`;
  eklenenler listesinde sikke için −/+. Çıkış/Masraf tipinde palet kasa stoğunu gösterir. Gönderim
  listenin kendisidir (yarım kalmış seçim diye bir şey yok).
- Sayım satırı: `KindButtons` + `ValuablePalette` (`selected`), "Ekle" gönderir.
- `ValuableSelect` tüketicisiz kalır → silinir.

### Alt bar (telefon)

`lg` altında varsayılan kapalı: "Kalan ₺X ˄" + engel varsa tek satır kırmızı ipucu (dokununca açar) +
"Fişi tamamla". Açıkken bugünkü içerik. Masaüstünde hep açık.

## Kapsam dışı

Fiş toplamında pazarlık/yuvarlama; ürün (barkodlu) akışı; kart/havale diyaloğu.

## Doğrulama

`dotnet build` + `dotnet test` (pano sorgusu testi), `npm run lint` + `npm run build`, POS ve kasa
akışları 375×667'de Playwright ile: 2 Yeni Çeyrek + 1 Yeni Yarım + 5 gr 22K modalsız eklenir.
