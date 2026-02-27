# KuyumSmart PWA Kurulum & Kararlar Dokümanı

**Tarih**: Şubat 2026  
**Kapsam**: Angular 21, Tablet + Web, SaaS Kuyumcu Yönetim Sistemi

---

## `ng add @angular/pwa` Neden Kullanılmadı?

### Bu komut ne yapar?

```
ng add @angular/pwa şunları kurar:
  1. @angular/service-worker paketi
  2. ngsw-worker.js  →  offline cache yöneticisi (tarayıcıda arka plan thread)
  3. ngsw-config.json  →  neyi cache'le, neyi cache'leme konfigürasyonu
  4. manifest.webmanifest  →  PWA kimlik kartı (biz bunu elle yaptık)
  5. app.config.ts'e provideServiceWorker() ekler
```

### Deprecated mi?

Hayır. Angular 21'de hâlâ aktif, hâlâ destekleniyor.

### Neden diğer projeler kullanır?

Service Worker'ın asıl amacı **offline çalışma**. Mantıklı kullanım örnekleri:

- Haber sitesi → okuyucu metroya iner, makaleyi okumaya devam eder
- Gmail PWA → offline taslak kaydeder
- Harita uygulaması → önceden yüklenen haritaları gösterir

### Kuyumcu yönetim sistemi için neden sorun çıkarır?

| Sorun                      | Açıklama                                                              |
| -------------------------- | --------------------------------------------------------------------- |
| **Stale cache**            | Deploy ettin, kuyumcu hâlâ eski sürümü görür. "Neden güncellenmedi?"  |
| **Versiyon karmaşası**     | ngsw.json hash'leri değişince service worker eski bundle'ı serve eder |
| **Debug zorluğu**          | Chrome DevTools'da "neden bu sayfa açılmıyor" saatlerce araştırılır   |
| **Gereksiz karmaşıklık**   | 3 ekstra config dosyası, production'da farklı davranış                |
| **Offline çalışmaz zaten** | Veri tabanı verisi gerçek zamanlı gereklidir                          |

### Sonuç

`manifest.webmanifest` = PWA'nın **kimlik kartı** (isim, ikon, renk)  
Service Worker = PWA'nın **offline motoru** (opsiyonel)  
→ Sadece kimlik kartı yeterli. Offline motora gerek yok.

---

## `index.html` — Her Satır Açıklaması

### `<title>KuyumSmart</title>`

Browser sekme başlığı. Manifest olmadan bile "Add to Home Screen" dialog'unda ve tarayıcı geçmişinde görünür. Önceki değer `Angular` idi.

---

### `<meta name="description" content="Kuyumcu Mağaza Yönetim Sistemi" />`

Amaç: SEO (Google arama snippet'i) ve bazı tarayıcıların kurulum dialog'unda gösterdiği açıklama.

---

### `<meta name="theme-color" content="#d97706" />`

Android Chrome'da adres çubuğunun ve üst bar'ın rengini boyar.  
`#d97706` = Amber-600 = projenin `KuyumPreset` birincil rengiyle eşleşiyor.

---

### ~~`<meta name="mobile-web-app-capable" content="yes" />`~~ — KALDIRILDI

**Neden eklendi?** Android Chrome'un eski sürümlerinde standalone mod için gerekliydi.  
**Neden kaldırıldı?** Chrome ~2019'dan itibaren bu tag'e bakmıyor. `manifest.webmanifest`'teki `"display": "standalone"` tek başına yeterli. Zaten adres bar kayboluyordu — çünkü manifest çalışıyordu. Gereksiz.

---

### `<meta name="apple-mobile-web-app-capable" content="yes" />`

**Sadece iOS/iPadOS Safari için.** Manifest'in `display: standalone`'unun Apple karşılığı.  
Apple, web standartları komitenin `manifest.webmanifest` kararına uymaz ve kendi tag'ini ister.  
Bu olmadan iPad'de home screen'e ekleyince Safari URL bar'ı gizlemez.

---

### `<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent" />`

**Sadece iOS/iPadOS.** Status bar'ın (saat, pil, sinyal göstergeleri) görünümünü ayarlar.  
`black-translucent` → Koyu şeffaf, içerik status bar'ın altına uzanır, native app görünümü verir.

---

### `<meta name="apple-mobile-web-app-title" content="KuyumSmart" />`

**Sadece iOS/iPadOS.** Apple, `manifest.webmanifest`'teki `short_name`'i okumaz — bu tag'i okur.  
Home screen ikonunun altına yazılan ismi belirler. Bu olmadan domain adı veya boş görünür.

---

### `<link rel="manifest" href="manifest.webmanifest" />`

**Ana bağlantı.** Browser'a "bu uygulamanın PWA kimlik kartı şurada" der.  
Bu olmadan `manifest.webmanifest` dosyası var olsa da browser hiç okumaz.

---

### `<link rel="icon" type="image/svg+xml" href="favicon/favicon.svg" />`

Modern browser önceliği. SVG vektörel olduğu için her boyutta ve dark/light mode'da net görünür.  
`Chrome 80+`, `Firefox 41+`, `Edge 80+` destekler.

---

### `<link rel="icon" type="image/x-icon" href="favicon/favicon.ico" />`

Geriye dönük uyumluluk. SVG'yi desteklemeyen eski browser'lar (IE11, eski Edge) bu .ico'yu kullanır.  
Browser iki tag görünce kendi desteklediğini seçer — üstteki SVG tercih edilir.

---

### `<link rel="icon" type="image/png" sizes="96x96" href="favicon/favicon-96x96.png" />`

Android eski browser'lar ve bazı üçüncü taraf araçlar (site önizlemesi, thumbnail oluşturucu) için.  
96x96 en yaygın beklenen PNG boyutudur.

---

### `<link rel="apple-touch-icon" href="favicon/apple-touch-icon.png" />`

**Neden Android için ek tag yok?**  
Android / Samsung / Huawei / Pixel → `manifest.webmanifest`'teki `icons` array'ini okur. Ekstra tag gerekmez.  
Apple/Safari → `manifest.webmanifest`'i okumaz, bu tag'i okur.  
→ Bu tag sadece iOS/iPadOS için zorunludur.

```
Android ekosistemi → manifest.webmanifest icons[]'dan ikon alır  ✅
Apple ekosistemi   → apple-touch-icon link'ten ikon alır         ✅
```

---

## `manifest.webmanifest` — Her Alan Açıklaması

### `name` ve `short_name`

```json
"name": "KuyumSmart",
"short_name": "KuyumSmart"
```

`name` → Kurulum dialog'unda ve uygulama yöneticisinde tam isim  
`short_name` → Home screen ikon altı yazısı (alan kısıtlıysa kullanılır, ~12 karakter önerisi)

---

### `id` — Neden `"/"`, benzersiz değil mi?

```json
"id": "/"
```

**Browser `id`'yi tam URL olarak değerlendirir:**

```
Efektif ID = origin + id = "https://kuyumsmart.com/"
```

Bu değer dünya genelinde tek, çünkü domain benzersiz. `"/"` kısa ve doğru.

`id` farklı olması gereken durumlar:

- Aynı domain'de birden fazla PWA varsa: `/app1`, `/app2`
- KuyumSmart tek bir SaaS uygulaması, tek domain → `"/"` mükemmel

`id`'nin önemi: `start_url` ileride `/dashboard`'a taşınsa bile `id: "/"` sabit kalırsa aynı uygulama olarak tanınır — kullanıcı yeniden kurulumdan kurtulur.

---

### `start_url` ve `scope`

```json
"start_url": "/",
"scope": "/"
```

`start_url` → Home screen ikonuna tıklayınca açılacak URL  
`scope` → Uygulamanın kapsam sınırı. Bu scope dışına çıkılırsa browser normal sekmeye geçer. `"/"` = tüm site kapsam içinde.

---

### `display`

```json
"display": "standalone"
```

| Değer        | Açıklama                            |
| ------------ | ----------------------------------- |
| `browser`    | Normal browser, URL bar görünür     |
| `minimal-ui` | Küçük back/reload butonu kalır      |
| `standalone` | URL bar yok, native app görünümü ✅ |
| `fullscreen` | Status bar da yok, oyunlar için     |

`standalone` = kuyumcu yönetim sistemi için doğru seçim.

---

### `orientation`

```json
"orientation": "any"
```

`portrait` → sadece dikey  
`landscape` → sadece yatay  
`any` → tablet döndürülünce otomatik uyum sağlar — **tablet kullanımı için doğru seçim**

---

### `background_color`

```json
"background_color": "#1e293b"
```

Splash screen arka planı (uygulama ilk açılırken ikon yüklenene kadar görünen renk).  
Projenin `slate-900` arka planıyla eşleşiyor. Bu olmadan beyaz flash görünür.

---

### `theme_color`

```json
"theme_color": "#d97706"
```

Android için adres çubuğu rengi. `index.html`'deki `meta name="theme-color"` ile aynı olmalı.  
`#d97706` = Amber-600 = KuyumPreset birincil rengi.

---

### `lang`

```json
"lang": "tr"
```

Erişilebilirlik (screen reader'lar) ve SEO için. Browser'ın dil tespitini doğrular.

---

### `icons` array'i

```json
{
  "src": "favicon/favicon.svg",
  "sizes": "any",
  "type": "image/svg+xml",
  "purpose": "any"
}
```

SVG ikon. `sizes: "any"` = vektörel olduğu için tüm boyutlarda kullanılabilir.  
`purpose: "any"` = şeffaf arka planla, kendi şeklinde gösterilir.

```json
{
  "src": "favicon/web-app-manifest-192x192.png",
  "sizes": "192x192",
  "purpose": "maskable"
}
```

`purpose: "maskable"` = Android'in **adaptif ikon** sistemi için.  
Android cihazlar ikonu daire, kare veya teardrop şeklinde keser. Maskable ikonlar içeriği **%10 padding** ile güvenli bölgede tutar — kenarlarda kırpılma olmaz.  
192x192 = home screen için minimum boyut.  
512x512 = splash screen ve yüksek DPI ekranlar için.

---

### `screenshots` array'i

```json
{
  "src": "screenshots/screenshot.png",
  "sizes": "1920x1080",
  "form_factor": "wide",
  "label": "KuyumSmart Dashboard"
}
```

Chrome 109+'da kurulum dialog'unda önizleme gösterir.  
`form_factor: "wide"` = yatay (landscape) ekran görüntüsü, tablet/desktop için.  
`form_factor: "narrow"` = dikey (portrait), telefon için.  
Dosya: `public/screenshots/screenshot.png` (1920x1080)

---

## Favicon Dosyaları (realfavicongenerator.net)

| Dosya                                  | Kullanım                                           |
| -------------------------------------- | -------------------------------------------------- |
| `favicon/favicon.svg`                  | Modern browser'lar (vektörel, dark mode destekler) |
| `favicon/favicon.ico`                  | Eski browser'lar, geriye dönük uyumluluk           |
| `favicon/favicon-96x96.png`            | Android eski browser'lar, site önizleme araçları   |
| `favicon/apple-touch-icon.png`         | iOS/iPadOS home screen ikonu                       |
| `favicon/web-app-manifest-192x192.png` | Android home screen maskable ikon                  |
| `favicon/web-app-manifest-512x512.png` | Android splash screen maskable ikon                |

---

## Zebra Yazıcı Entegrasyonu

### Neden Web'den Zebra Yazıcıya Basılabilir?

**Zebra BrowserPrint SDK**: Kullanıcı bilgisayarına bir kez kurulan ücretsiz agent.  
Web uygulaması `http://localhost:9100`'e HTTP isteği gönderir → Agent → USB/Network Zebra yazıcı

```
Angular App → POST http://localhost:9100/write → BrowserPrint Agent → Zebra (USB/Wi-Fi)
```

Mevcut backend QuestPDF + ZPL altyapısı bu entegrasyona uygundur.

### Bluetooth Barkod Okuyucu

Kuyumculardaki Bluetooth barkod okuyucuların %99'u **HID profili** kullanır — kendini Bluetooth klavye olarak tanıtır. Taranan barkod doğrudan input alanına yazılır. Özel API gerekmez, tüm browser'larda çalışır.
