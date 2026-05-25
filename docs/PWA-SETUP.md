# KuyumSmart PWA Referans Dokümanı

**Kapsam:** Angular 21 · Tablet + Web · SaaS Kuyumcu Yönetim Sistemi

---

## Genel Bakış

KuyumSmart, **manifest-only PWA** yaklaşımını kullanır. Service Worker (offline cache) kullanılmaz — yalnızca `manifest.webmanifest` ile uygulamaya PWA kimliği verilir.

```
manifest.webmanifest  →  PWA kimlik kartı (isim, ikon, renk, kurulum bilgisi)
Service Worker        →  offline motoru (kullanılmıyor)
```

### Neden Service Worker Yok?

KuyumSmart gerçek zamanlı veritabanı verisiyle çalışan bir yönetim sistemidir. Offline cache şu sorunları yaratır:

| Sorun                    | Açıklama                                                                |
| ------------------------ | ----------------------------------------------------------------------- |
| **Stale cache**          | Deploy ettin, kuyumcu hâlâ eski sürümü görür. "Neden güncellenmedi?"    |
| **Versiyon karmaşası**   | `ngsw.json` hash'leri değişince service worker eski bundle'ı serve eder |
| **Debug zorluğu**        | Chrome DevTools'da "neden bu sayfa açılmıyor" saatlerce araştırılır     |
| **Gereksiz karmaşıklık** | 3 ekstra config dosyası, production'da farklı davranış                  |
| **Offline çalışmaz**     | Veritabanı verisi gerçek zamanlı gereklidir                             |

> `ng add @angular/pwa` komutu Angular 21'de hâlâ aktif ve destekleniyor. Ama bizim kullanım senaryomuz için gereksiz.

---

## Dosya Yapısı

```
angular/
├── public/
│   ├── manifest.webmanifest          ← PWA kimlik kartı
│   ├── favicon/
│   │   ├── favicon.svg               ← Modern browser favicon (vektörel)
│   │   ├── favicon.ico               ← Eski browser fallback
│   │   ├── favicon-96x96.png         ← Üçüncü taraf araçlar, Android eski
│   │   ├── apple-touch-icon.png      ← iOS/iPadOS home screen ikonu
│   │   ├── web-app-manifest-192x192.png  ← Home screen ikon
│   │   ├── web-app-manifest-512x512.png  ← Splash screen ikon
│   │   └── site.webmanifest          ← realfavicongenerator artığı (kullanılmıyor)
│   └── screenshots/
│       └── screenshot.png            ← Kurulum dialog'u önizlemesi (1920x1080)
└── src/
    └── index.html                    ← PWA meta tag'leri + favicon link'leri
```

> `favicon/site.webmanifest` dosyası realfavicongenerator.net'ten kalan bir artıktır. Uygulama tarafından referans edilmez — `public/manifest.webmanifest` kullanılır.

---

## `index.html` Referansı

### Tam PWA Bölümü

```html
<title>KuyumSmart</title>
<meta name="description" content="Kuyumcu Mağaza Yönetim Sistemi" />
<meta name="theme-color" content="#af8c6d" />
<meta name="mobile-web-app-capable" content="yes" />
<meta name="apple-mobile-web-app-capable" content="yes" />
<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent" />
<meta name="apple-mobile-web-app-title" content="KuyumSmart" />
<link rel="manifest" href="manifest.webmanifest" />
<link rel="icon" type="image/svg+xml" href="favicon/favicon.svg" />
<link rel="icon" type="image/x-icon" href="favicon/favicon.ico" />
<link rel="icon" type="image/png" sizes="96x96" href="favicon/favicon-96x96.png" />
<link rel="apple-touch-icon" href="favicon/apple-touch-icon.png" />
```

### Her Satır Açıklaması

#### `<title>KuyumSmart</title>`

Browser sekme başlığı. "Add to Home Screen" dialog'unda ve tarayıcı geçmişinde de görünür.

#### `<meta name="description" content="Kuyumcu Mağaza Yönetim Sistemi" />`

SEO (Google arama snippet'i) ve bazı tarayıcıların kurulum dialog'unda gösterdiği açıklama.

#### `<meta name="theme-color" content="#af8c6d" />`

Android Chrome'da adres çubuğunun ve üst bar'ın rengini boyar. `#af8c6d` projenin muted gold tonuyla uyumludur.

#### `<meta name="mobile-web-app-capable" content="yes" />`

Legacy meta tag — Android Chrome'un manifest öncesi döneminden kalma. Modern Chromium tabanlı browser'lar `manifest.webmanifest`'teki `"display": "standalone"` ayarını kullanır ve bu tag'e bakmaz. Geriye dönük uyumluluk için tutulmaktadır (bazı eski veya Chromium-dışı browser'lar hâlâ kontrol edebilir).

#### `<meta name="apple-mobile-web-app-capable" content="yes" />`

**Sadece iOS/iPadOS Safari.** Manifest'in `display: standalone` ayarının Apple karşılığı. Safari 15.4+'dan itibaren manifest `display` alanını da okur, ancak eski iOS sürümleri (15.3 ve altı) için bu meta tag gereklidir. Geriye dönük uyumluluk için tutulmaktadır.

#### `<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent" />`

**Sadece iOS/iPadOS.** Status bar'ın (saat, pil, sinyal) görünümünü ayarlar. `black-translucent` → koyu şeffaf, içerik status bar'ın altına uzanır — native app görünümü verir.

#### `<meta name="apple-mobile-web-app-title" content="KuyumSmart" />`

**Sadece iOS/iPadOS.** Safari 15.4+ manifest'teki `name`/`short_name`'i de okur, ancak eski iOS sürümleri için bu meta tag fallback olarak gereklidir. Home screen ikonunun altına yazılan ismi belirler.

#### `<link rel="manifest" href="manifest.webmanifest" />`

Browser'a "bu uygulamanın PWA kimlik kartı şurada" der. Bu olmadan manifest dosyası var olsa da browser hiç okumaz.

#### Favicon Link'leri

| Tag                                                                                   | Amaç                                                                                                                                       |
| ------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| `<link rel="icon" type="image/svg+xml" href="favicon/favicon.svg" />`                 | Modern browser'lar (Chrome 80+, Firefox 41+, Edge 80+). Vektörel, tüm boyutlara ölçeklenir.                                                |
| `<link rel="icon" type="image/x-icon" href="favicon/favicon.ico" />`                  | Eski browser fallback (IE11, eski Edge).                                                                                                   |
| `<link rel="icon" type="image/png" sizes="96x96" href="favicon/favicon-96x96.png" />` | Android eski browser'lar, site önizleme araçları, thumbnail oluşturucular.                                                                 |
| `<link rel="apple-touch-icon" href="favicon/apple-touch-icon.png" />`                 | iOS/iPadOS home screen ikonu. Safari 16.4+ manifest `icons`'ı da okur, ancak bu tag eski sürümler ve non-PWA bookmark'lar için gereklidir. |

```
Android ekosistemi → manifest.webmanifest icons[] → ikon alır           ✅
Apple ekosistemi   → manifest icons (16.4+) + apple-touch-icon fallback  ✅
```

### Tipografi

```html
<link rel="preconnect" href="https://fonts.googleapis.com" />
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin />
<link
  href="https://fonts.googleapis.com/css2?family=Outfit:wght@300;400;500;600&family=Playfair+Display:ital,wght@0,400;0,500;0,600;1,400;1,500&display=swap"
  rel="stylesheet"
/>
```

| Font                 | Kullanım                             | CSS Variable   |
| -------------------- | ------------------------------------ | -------------- |
| **Outfit**           | Sans-serif, UI metin                 | `--font-sans`  |
| **Playfair Display** | Serif, başlıklar ve premium vurgular | `--font-serif` |

`preconnect` ile DNS + TLS handshake önceden tamamlanır, font yüklemesi hızlanır.

---

## `manifest.webmanifest` Referansı

### Tam İçerik

```json
{
  "name": "KuyumSmart",
  "short_name": "KuyumSmart",
  "description": "Kuyumcu Mağaza Yönetim Sistemi",
  "id": "/",
  "start_url": "/",
  "scope": "/",
  "display": "standalone",
  "orientation": "any",
  "background_color": "black",
  "theme_color": "#e2ba6b",
  "lang": "tr",
  "icons": [
    {
      "src": "favicon/favicon.svg",
      "sizes": "any",
      "type": "image/svg+xml",
      "purpose": "any"
    },
    {
      "src": "favicon/web-app-manifest-192x192.png",
      "sizes": "192x192",
      "type": "image/png",
      "purpose": "any"
    },
    {
      "src": "favicon/web-app-manifest-512x512.png",
      "sizes": "512x512",
      "type": "image/png",
      "purpose": "any"
    }
  ],
  "screenshots": [
    {
      "src": "screenshots/screenshot.png",
      "sizes": "1920x1080",
      "type": "image/png",
      "form_factor": "wide",
      "label": "KuyumSmart Dashboard"
    }
  ]
}
```

### Her Alanın Açıklaması

#### `name` ve `short_name`

`name` → Kurulum dialog'unda ve uygulama yöneticisinde görünen tam isim.  
`short_name` → Home screen ikon altı yazısı (alan kısıtlıysa kullanılır, ~12 karakter önerilir).

#### `description`

Kurulum dialog'unda ve uygulama mağazalarında gösterilen kısa açıklama. `index.html`'deki `<meta name="description">` ile aynı tutulmalıdır.

#### `id`

```
Efektif ID = origin + id = "https://kuyumsmart.com/"
```

Browser `id`'yi tam URL olarak değerlendirir. Domain benzersiz olduğu için `"/"` yeterlidir. `id`'nin önemi: `start_url` ileride `/dashboard`'a taşınsa bile `id: "/"` sabit kalırsa uygulama aynı PWA olarak tanınır — kullanıcı yeniden kurulumdan kurtulur.

#### `start_url` ve `scope`

`start_url` → Home screen ikonuna tıklayınca açılacak URL.  
`scope` → Uygulamanın kapsam sınırı. Bu scope dışına çıkılırsa browser normal sekmeye geçer. `"/"` = tüm site kapsam içinde.

#### `display`

| Değer        | Açıklama                            |
| ------------ | ----------------------------------- |
| `browser`    | Normal browser, URL bar görünür     |
| `minimal-ui` | Küçük back/reload butonu kalır      |
| `standalone` | URL bar yok, native app görünümü ✅ |
| `fullscreen` | Status bar da yok, oyunlar için     |

#### `orientation`

`"any"` → Tablet döndürülünce otomatik yön değiştirir. Tablet kullanımı için doğru seçim.

#### `background_color`

Splash screen arka planı (uygulama ilk açılırken ikon yüklenene kadar görünen renk). `"black"` ile koyu tema tutarlılığı sağlanır.

#### `theme_color`

Android için adres çubuğu rengi. `#e2ba6b` — altın/champagne tonu, markayla uyumlu.

> **Not:** `index.html`'deki `<meta name="theme-color">` (`#af8c6d`) ve manifest'teki `theme_color` (`#e2ba6b`) farklıdır. Normal browser sekmesinde meta tag geçerlidir; uygulama kurulup standalone modda açıldığında manifest'teki `theme_color` kullanılır.

#### `lang`

Erişilebilirlik (screen reader'lar) ve SEO için. `"tr"` → Türkçe.

#### `icons`

Tüm ikonlar `"purpose": "any"` — şeffaf arka planla, kendi şeklinde gösterilir.

| Dosya                          | Boyut              | Kullanım                                     |
| ------------------------------ | ------------------ | -------------------------------------------- |
| `favicon.svg`                  | Vektörel (`"any"`) | Modern browser'lar, tüm boyutlara ölçeklenir |
| `web-app-manifest-192x192.png` | 192×192            | Home screen ikonu (minimum gereksinim)       |
| `web-app-manifest-512x512.png` | 512×512            | Splash screen, yüksek DPI ekranlar           |

#### `screenshots`

Chrome 109+'da kurulum dialog'unda önizleme gösterir.

| Alan          | Değer       | Açıklama                           |
| ------------- | ----------- | ---------------------------------- |
| `form_factor` | `"wide"`    | Yatay (landscape) — tablet/desktop |
| `sizes`       | `1920x1080` | Full HD önizleme                   |

---

## Favicon Dosyaları

Kaynak: [realfavicongenerator.net](https://realfavicongenerator.net)

| Dosya                                  | Kullanım                                                |
| -------------------------------------- | ------------------------------------------------------- |
| `favicon/favicon.svg`                  | Modern browser'lar (vektörel, tüm boyutlara ölçeklenir) |
| `favicon/favicon.ico`                  | Eski browser'lar, geriye dönük uyumluluk                |
| `favicon/favicon-96x96.png`            | Android eski browser'lar, site önizleme araçları        |
| `favicon/apple-touch-icon.png`         | iOS/iPadOS home screen ikonu                            |
| `favicon/web-app-manifest-192x192.png` | PWA home screen ikonu                                   |
| `favicon/web-app-manifest-512x512.png` | PWA splash screen ikonu                                 |
| `favicon/site.webmanifest`             | ⚠️ realfavicongenerator artığı — kullanılmıyor          |

---

## Donanım Entegrasyonu

### Zebra Termal Yazıcı

**Zebra BrowserPrint SDK**: Kullanıcı bilgisayarına bir kez kurulan ücretsiz agent. Web uygulaması `http://localhost:9100`'e HTTP isteği gönderir.

```
Angular App → POST http://localhost:9100/write → BrowserPrint Agent → Zebra (USB/Wi-Fi)
```

Backend tarafta QuestPDF + ZPL altyapısı mevcut.

### Bluetooth Barkod Okuyucu

Kuyumculardaki Bluetooth barkod okuyucuların büyük çoğunluğu **HID profili** kullanır — kendini Bluetooth klavye olarak tanıtır. Taranan barkod doğrudan input alanına yazılır. Özel API gerekmez, tüm browser'larda çalışır.

---

## Future Considerations

### Maskable İkonlar

Şu anda tüm ikonlar `"purpose": "any"` olarak tanımlı. Android'in adaptif ikon sistemi (daire, kare, teardrop kırpma) için ek `"purpose": "maskable"` ikonlar eklenebilir. Maskable ikonlarda içerik **safe zone** (%80 merkez alan) içinde tutulmalıdır. Ayrı ikon dosyaları oluşturmak gerekir — aynı ikonu hem `any` hem `maskable` olarak kullanmak önerilmez, çünkü `maskable` ikonlar %10 padding ile kırpılır.

### Narrow Screenshot

Manifest'te yalnızca `"form_factor": "wide"` screenshot var. Telefon kullanıcıları için `"form_factor": "narrow"` (dikey/portrait) bir screenshot eklenebilir — Chrome kurulum dialog'unda mobil önizleme olarak gösterilir.

### `theme-color` Tutarlılığı

`index.html` meta tag'i (`#af8c6d`), manifest'teki `theme_color` (`#e2ba6b`) ve KuyumPreset brand rengi (`#F2B749`) üç farklı değere sahip. Tutarlılık için hepsi aynı renge hizalanabilir.

### `lang` Uyumsuzluğu

`<html lang="en">` İngilizce olarak tanımlı, ancak `manifest.webmanifest`'teki `lang` Türkçe (`"tr"`). Bu uyumsuzluk ekran okuyucuları (screen reader) yanlış telaffuz motoruna yönlendirebilir ve SEO sinyallerini karıştırabilir. `index.html`'deki `lang` değeri uygulamanın varsayılan diline göre ayarlanmalıdır.

### `site.webmanifest` Temizliği

`favicon/site.webmanifest` dosyası realfavicongenerator'dan kalan artıktır ve uygulama tarafından referans edilmez. Temizlik amacıyla silinebilir.

### Push Notifications

İleride kampanya/fiyat bildirimleri için Service Worker + Push API kullanılabilir. Bu durumda `ng add @angular/pwa` ile gelen `provideServiceWorker()` altyapısı değerlendirilebilir — ancak yalnızca push için, asset caching için değil.
