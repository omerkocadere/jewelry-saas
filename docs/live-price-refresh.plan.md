# Plan: Ürün detay sayfasında canlı fiyat tazeleme + "fiyat saati"

> Durum: **YAPILACAK** (henüz uygulanmadı). Karar verildi, sadece kodlanması kaldı.
> İlgili tartışma: WhatsApp'tan paylaşılan ürün linkini müşteri sabah açıp akşama kadar açık
> bırakırsa hâlâ sabahki fiyatı görüyor. Sayfa kendini tazelemeli + fiyatın hangi saate ait
> olduğu yazmalı.

## Problem

`product-detail` fiyatı `rxResource` ile bir kez çekiyor; fiyat backend'de her istekte canlı
kurdan yeniden hesaplanıyor (`ExchangeRateService`, ~5 sn cache). Yani **taze her yükleme günceldir**;
tek açık: **açık kalan sekme** kendini yenilemiyor. `visibilitychange` tek başına yetmez — kullanıcı
hiç sekme değiştirmeden sayfayı açık/görünür bırakırsa hiç tetiklenmez.

## Kararlar (onaylandı)

1. **Akıllı polling:** Sayfa görünürken **60 sn**'de bir sessiz `refetch()`; sekme gizliyken **dur**
   (boşuna sorgu yok); geri görünür olunca **anında bir kez** tazele + interval'i yeniden başlat.
   - Bu, "hiç sekme değiştirmese bile" senaryosunu da kapatır (interval tazeler) ve
     "başka sekmeye geçip dönme" senaryosunu da (visibilitychange anında tazeler).
2. **Fiyat saati = istemci çekim anı (Seçenek A).** Frontend fiyatı en son ne zaman çektiyse onu
   gösterir: "Fiyat 14:32 itibarıyla". Backend/DTO/migration/NSwag değişikliği YOK. Fiyat zaten her
   çekimde canlı kurdan hesaplandığı için çekim anı ≈ kur anı (saniyeler farkı) — dürüst.
   - (Reddedilen Seçenek B: DTO'ya kurun `QueryDate`'ini eklemek. Daha kesin ama bu iş için fazla;
     ancak "kur tam şu saatte geldi" diye kesin ibare şart olursa yapılır.)
3. **Kapsam:** Sadece müşteriye dönük görüntüleme bağlamı — **standalone müşteri sayfası + kiosk**.
   Admin drawer'da (product-list) gerekmez; admin zaten elle yeniliyor ve polling gallery/scroll
   state'ini gereksiz resetler. Gating için kararı uygulama anında ver:
   `!drawerMode()` yeterli mi, yoksa kiosk `drawerMode=true` mu kullanıyor kontrol et
   (`features/products/kiosk/kiosk.ts`). Gerekirse açık bir `livePriceRefresh` input'u ekle.

## Uygulama adımları — `product-detail.ts`

1. **Çekim anı damgası:**
   ```ts
   readonly lastFetchedAt = signal<Date | null>(null);
   // Kaynak taze değer verdiğinde damgala. (Not: seed yolunda fetch yok; müşteri standalone'da
   // seed olmadığı için sorun değil. Gerekirse seed'i hariç tut.)
   effect(() => {
     if (this.productResource.hasValue()) this.lastFetchedAt.set(new Date());
   });
   ```
2. **Polling + görünürlük** (yalnızca kapsamdaki modda kur):
   - `interval(60_000)` (rxjs) → `takeUntilDestroyed()` → her tick'te, `!document.hidden` ise `refetch()`.
   - `@HostListener('document:visibilitychange')`: `document.hidden` false olunca hemen `refetch()`.
   - Gizliyken tick'i atla (yukarıdaki `!document.hidden` guard'ı bunu sağlar; ayrıca istenirse
     interval'i durdur/başlat için bir `Subscription` yönet).
   - `refetch()` zaten var (private) — polling için `reloadProduct()` public metodunu ya da
     doğrudan `refetch()`'i kullan. Seed'i temizlediği için müşteri standalone'da sorunsuz.
3. **Şablon — `product-detail.html`:** Fiyatın yakınında küçük, sessiz bir ibare:
   ```html
   @if (lastFetchedAt(); as t) {
     <span class="text-xs text-muted-color">
       {{ t('productDetail.priceAsOf') }} {{ t | date: 'HH:mm' }}
     </span>
   }
   ```
   (DatePipe zaten import edili.)

## i18n — 6 dosya (yeni anahtar `productDetail.priceAsOf`)

- Frontend: `public/assets/i18n/{tr-TR,en-US,de-DE}.json`
  - tr: "Fiyat" + ... → ör. `"priceAsOf": "Fiyat"`, gösterim "Fiyat 14:32 itibarıyla" olacaksa
    metni ona göre kur (ör. `"priceAsOf": "Fiyat {{time}} itibarıyla"` yerine basitçe
    "Güncel · {{time}}" da olur — son metne birlikte karar ver).
  - en: "Price as of" / de: uygun çeviri.
- Backend `AppTranslations.*` gerekmez (bu tamamen istemci metni).

## Doğrulama

```powershell
cd src/angular; npm run lint
cd src/angular; npm run build
```
- Elle: bir ürün detayını aç, sekmeyi 1+ dk beklet → fiyat saatinin ilerlediğini gör; başka sekmeye
  geçip dön → saatin anında güncellendiğini gör; gizliyken ağ sekmesinde gereksiz istek olmadığını gör.

## Notlar

- **Canlı tik DEĞİL:** 60 sn'de bir sessiz tazeleme; gözünün önünde zıplayan sayı değil. Altın
  60 sn'de neredeyse oynamaz, o yüzden rahatsız etmez.
- Bağlayıcı fiyat zaten **satış anında** yeniden hesaplanıyor; vitrin fiyatı göstergedir.
- WhatsApp paylaşımıyla uyumlu: müşteri linke dokununca taze fiyat gelir; açık bırakırsa polling tazeler.
