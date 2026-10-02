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

### Önbellek başlıkları

Service worker olmayınca sürümü sunucunun `Cache-Control` başlığı taşır (`Api/Extensions/SpaHostingExtensions.cs`):
adında içerik hash'i olan paketler (`main-*`, `chunk-*`, `styles-*`, `media/`) bir yıl `immutable`; `index.html`,
Angular rotaları ve `assets/i18n/*.json` dahil **geri kalan her dosya `no-cache`** — her açılışta ETag ile sorulur,
değişmediyse 304. Başlıksız bir dosyayı tarayıcı yaşının onda biri kadar kendiliğinden saklar: deploy'dan sonra
saatlerce eski uygulama, yeni ekranlarda ham çeviri anahtarları. Elle yazılan bir HTML yanıtı da aynı başlığı alır.

---

## Dosya Yapısı

```
angular/
├── public/
│   ├── manifest.webmanifest          ← PWA kimlik kartı
│   ├── favicon/
│   │   ├── favicon.ico               ← Eski browser fallback
│   │   ├── favicon-96x96.png         ← Üçüncü taraf araçlar, Android eski
│   │   ├── apple-touch-icon.png      ← iOS/iPadOS home screen ikonu
│   │   ├── icon-192.png              ← Home screen ikonu (any)
│   │   ├── icon-512.png              ← Splash screen ikonu (any)
│   │   └── web-app-manifest-512x512.png  ← Maskable ikon (Android adaptive icon)
│   └── screenshots/
│       └── login.webp                ← Kurulum dialog'u önizlemesi (1920x869)
└── src/
    └── index.html                    ← PWA meta tag'leri + favicon link'leri
```

---

## `index.html` Referansı

### Tam PWA Bölümü

```html
<title>KuyumSmart</title>
<meta name="description" content="Kuyumcu Programı" />
<!-- Kept in sync with the page background by ThemeManager, so the mobile browser chrome
     matches the active colour scheme. -->
<meta name="theme-color" />
<meta name="mobile-web-app-capable" content="yes" />
<meta name="apple-mobile-web-app-capable" content="yes" />
<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent" />
<meta name="apple-mobile-web-app-title" content="KuyumSmart" />
<link rel="manifest" href="manifest.webmanifest" />
<link rel="icon" type="image/x-icon" href="favicon/favicon.ico" sizes="16x16 32x32" />
<link rel="icon" type="image/png" sizes="96x96" href="favicon/favicon-96x96.png" />
<link rel="apple-touch-icon" href="favicon/apple-touch-icon.png" />
```

### Her Satır Açıklaması

#### `<title>KuyumSmart</title>`

Browser sekme başlığı. "Add to Home Screen" dialog'unda ve tarayıcı geçmişinde de görünür.

#### `<meta name="description" content="Kuyumcu Programı" />`

SEO (Google arama snippet'i) ve bazı tarayıcıların kurulum dialog'unda gösterdiği açıklama.

#### `<meta name="theme-color" />`

Android Chrome'da adres çubuğunun ve üst bar'ın rengini boyar. `content` sabit değil —
`ThemeManager` sayfanın arka plan rengiyle senkron tutar, böylece tarayıcı chrome'u aktif renk
şemasıyla eşleşir.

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

| Tag                                                                                    | Amaç                                                                                                                                       |
| --------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| `<link rel="icon" type="image/x-icon" href="favicon/favicon.ico" sizes="16x16 32x32" />` | Eski browser fallback (IE11, eski Edge) ve modern browser'ların sekme ikonu.                                                              |
| `<link rel="icon" type="image/png" sizes="96x96" href="favicon/favicon-96x96.png" />`    | Android eski browser'lar, site önizleme araçları, thumbnail oluşturucular.                                                                 |
| `<link rel="apple-touch-icon" href="favicon/apple-touch-icon.png" />`                    | iOS/iPadOS home screen ikonu. Safari 16.4+ manifest `icons`'ı da okur, ancak bu tag eski sürümler ve non-PWA bookmark'lar için gereklidir. |

```
Android ekosistemi → manifest.webmanifest icons[] → ikon alır           ✅
Apple ekosistemi   → manifest icons (16.4+) + apple-touch-icon fallback  ✅
```

### Tipografi

```html
<link rel="preconnect" href="https://fonts.googleapis.com" />
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin />
<link rel="preconnect" href="https://d3imt6smofqsnj.cloudfront.net" />
<link
  href="https://fonts.googleapis.com/css2?family=Outfit:wght@300;400;500;600&display=swap"
  rel="stylesheet"
/>
```

| Font          | Kullanım              | CSS Variable  |
| ------------- | ---------------------- | ------------- |
| **Outfit**    | Sans-serif, UI metin   | `--font-sans` |

`preconnect` ile DNS + TLS handshake önceden tamamlanır, font yüklemesi hızlanır. Görsel CDN'e
(`d3imt6smofqsnj.cloudfront.net`) giden preconnect `crossorigin` almaz — görseller düz `<img src>`
ile yüklenir, bu CORS'suz bir istektir ve anonim bağlantıyı yeniden kullanmaz.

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
      "src": "favicon/icon-192.png",
      "sizes": "192x192",
      "type": "image/png",
      "purpose": "any"
    },
    {
      "src": "favicon/icon-512.png",
      "sizes": "512x512",
      "type": "image/png",
      "purpose": "any"
    },
    {
      "src": "favicon/web-app-manifest-512x512.png",
      "sizes": "512x512",
      "type": "image/png",
      "purpose": "maskable"
    }
  ],
  "screenshots": [
    {
      "src": "screenshots/login.webp",
      "sizes": "1920x869",
      "type": "image/webp",
      "form_factor": "wide",
      "label": "KuyumSmart giriş ekranı"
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

> **Not:** `index.html`'deki `<meta name="theme-color">` içeriği `ThemeManager` tarafından aktif sayfa
> rengiyle senkron tutulur; manifest'teki `theme_color` (`#e2ba6b`) ise sabittir. Normal browser
> sekmesinde meta tag geçerlidir; uygulama kurulup standalone modda açıldığında manifest'teki
> `theme_color` kullanılır.

#### `lang`

Erişilebilirlik (screen reader'lar) ve SEO için. `"tr"` → Türkçe.

#### `icons`

`icon-192.png` ve `icon-512.png` `"purpose": "any"` — şeffaf arka planla, kendi şeklinde gösterilir.
`web-app-manifest-512x512.png` `"purpose": "maskable"` — Android adaptive icon güvenli alanı (safe
zone) içine sığacak şekilde hazırlanmış, arka planı doldurur.

| Dosya                          | Boyut   | Kullanım                                           |
| ------------------------------- | ------- | --------------------------------------------------- |
| `icon-192.png`                  | 192×192 | Home screen ikonu, `purpose: any`                    |
| `icon-512.png`                  | 512×512 | Splash screen, yüksek DPI ekranlar, `purpose: any`   |
| `web-app-manifest-512x512.png`  | 512×512 | Android adaptive icon, `purpose: maskable`           |

#### `screenshots`

Chrome 109+'da kurulum dialog'unda önizleme gösterir.

| Alan          | Değer      | Açıklama                           |
| ------------- | ---------- | ----------------------------------- |
| `form_factor` | `"wide"`   | Yatay (landscape) — tablet/desktop |
| `sizes`       | `1920x869` | Giriş ekranı önizlemesi            |

---

## Favicon Dosyaları

Kaynak: [realfavicongenerator.net](https://realfavicongenerator.net)

| Dosya                                  | Kullanım                                                  |
| --------------------------------------- | ---------------------------------------------------------- |
| `favicon/favicon.ico`                  | Sekme ikonu, eski browser fallback (geriye dönük uyumluluk) |
| `favicon/favicon-96x96.png`            | Android eski browser'lar, site önizleme araçları           |
| `favicon/apple-touch-icon.png`         | iOS/iPadOS home screen ikonu                               |
| `favicon/icon-192.png`                 | PWA home screen ikonu (`purpose: any`)                     |
| `favicon/icon-512.png`                 | PWA splash screen ikonu (`purpose: any`)                   |
| `favicon/web-app-manifest-512x512.png` | Android adaptive icon (`purpose: maskable`)                |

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

