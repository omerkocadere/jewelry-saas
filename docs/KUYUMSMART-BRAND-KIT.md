# KuyumSmart — Brand Kit & Tasarım Sistemi

> **Tek görsel doğruluk kaynağı.** Logo, renk, tipografi, boşluk, token ve tüm tasarım kuralları burada — başka dosyada tekrarlanmaz. Görsel/video/web üreten her AI ve `src/styles/tokens.css` bu dosyayı referans alır.
>
> Marka stratejisi & ses/ton → `KUYUMSMART-CONTEXT.md` · Web sayfa düzeni → `KUYUMSMART-WEB-SITESI.md`.
>
> **North-star: güven veren kurumsallık** — premium, lüks ama abartısız.

---

## Premium'un formülü (ilke)

Tek **koyu çapa** + tek **kısıtlı metal** + tek **yumuşak nötr**. Lüks siteler 2-3 çekirdek renk kullanır ("paletin açıklama listesine ihtiyacı varsa fazla yapıyorsundur"). Altın asla büyük dolgu değil, **yalnızca vurgu** — tam sayfa altın kitsch okunur. Kısıtlama "flashy"yi "kurumsal"a çevirir.

## Logo

- **Simge:** altın folyo dokulu, 12 dilimli geometrik değerli-taş / pinwheel formu (elmas kesimi). Marka boyunca tekrar eden motif: favicon, uygulama ikonu, bölüm ayracı, bullet.
- **Kelime-logo:** "KUYUMSMART" — geometrik, yuvarlak-uçlu, monoline, tümü büyük harf, antika altın.
- **Kullanım:** simge tek başına (küçük alan) ya da simge + kelime-logo yatay kilit. Koyu zeminde altın parlar (tercih edilen).
- **Dosyalar:** `landing/assets/brand/ks-logo-brand.png` (yatay kilit) · `ks-brand.png` (wordmark) · `favicon.svg` (simge).

## Renk Sistemi

**60-30-10:** ~%60 nötr, ~%30 koyu çapa, ~%10 altın vurgu.

**Çekirdek üçlü — her şey bunun üstüne kurulur:**

| Renk | Hex | Rol |
|---|---|---|
| **Onyx** (sıcak siyah) | `#161310` | Koyu çapa — birincil zemin, kurumsal ağırlık |
| **Antika Altın** | `#C2A15B` | Metal vurgu — logo, CTA, highlight (**asla gövde metni**) |
| **Fildişi** (krem) | `#F7F4EC` | Yumuşak nötr — açık zemin, premium sıcaklık |

**Altın = gradyan** (ekranda metalik parlar; düz sarı ucuz durur): Şampanya `#E3CD92` → Altın `#C2A15B` → Bronz `#8A6D34`. Antika altın (Rolex/#A37E2C ailesi) sofistike; doygun sarı (#FFD700) **yasak**.

**Nötr rampa & metin (destek — çekirdek değil):**

| Rol | Hex |
|---|---|
| Koyu yüzey: zemin → kart → yüksek | `#161310` → `#221D17` → `#2C2620` |
| Açık yüzey: zemin → kart | `#F7F4EC` → `#FFFFFF` |
| Koyu üstünde metin: birincil / muted | `#EDE7DA` / `#A79E8C` |
| Açık üstünde metin: birincil / muted | `#1C1813` / `#6E6559` |
| Hairline: açık / koyu | `#E7E1D5` / `#3A342B` |
| İşlevsel: başarı / uyarı / hata (yalnız UI, doygun değil) | `#3F7D5A` / `#C08A2E` / `#B3453B` |

**Renk kuralları:**
- **Gri tonlarında tasarla, rengi en sona bırak** — hiyerarşiyi önce boşluk/kontrast/tipografiyle kur; renk koltuk değneği olmasın.
- **Saf siyah/beyaz yok:** çok koyu gri kullan (bizde sıcak Onyx ✓). Rampa: 1-2 ana renk × 5-10 ton + **8-10 gri**. 50% aydınlıktan uzaklaştıkça **doygunluğu artır** (yoksa soluk durur).
- **WCAG AA:** metin **4.5:1**, büyük metin & UI bileşeni **3:1**. Kontrast tutmuyorsa önce **aydınlığı** değiştir, tonu değil; her iki temada test et.

## Tipografi

**Tipeface & ağırlık** (araştırma: lüks markaların %80'i serif + geometrik-sans ikilisi):
- **Başlık (display):** **Playfair Display** — yüksek kontrastlı serif (Didot/Bodoni ruhu), kuyumcu zarafeti. Yalnız büyük başlıklarda (alt: Cormorant Garamond).
- **Gövde & UI:** **Inter** — nötr, yüksek okunurluk, güven fontu.
- **Logo:** geometrik monoline (değişmez, kelime-logo kendi çizimi).
- İkisi de ücretsiz (Google Fonts), tam Türkçe glyph. **En fazla 2 aile.** **Ağırlık ≥ 400** — geri plana atmak için ince ağırlık değil, açık renk / küçük boyut. Vurgu = boyut + ağırlık + renk (2-3 ile sınırla).

**Ölçek (taban 16-18px):** oranı **~1.25** başlangıç al, sonra **elle ayarla** — katı matematik oran değil (Material 3 ölçeği de hand-tune: gövde 14-22 sıkışık, başlıklar daha büyük sıçrar). Örnek ölçek:

| Rol | px / rem | Font | Ağırlık |
|---|---|---|---|
| Eyebrow / caption | 12-13 / .75-.8 | Inter | 600 · uppercase +.2em |
| Küçük metin | 14 / .875 | Inter | 400 |
| **Gövde (taban)** | 16-18 / 1-1.125 | Inter | 400 |
| Lead / alt başlık | 20 / 1.25 | Inter | 400-500 |
| H3 | 28-30 / 1.75-1.9 | Inter | 600 |
| H2 | 36-40 / 2.25-2.5 | Playfair | 600 |
| H1 / Hero | 48-72 / 3-4.5 (clamp) | Playfair | 600-700 |

**Okunurluk:**
- **Satır yüksekliği:** gövde **1.5-1.6**, başlık **1.1-1.25** (küçük metin uzun boşluk, büyük metin kısa).
- **Satır uzunluğu:** **45-75 karakter** (hedef ~66); uzun satır daha çok satır yüksekliği ister.
- **Letter-spacing:** gövde 0; büyük başlıklar hafif **negatif** (−0.01…−0.02em); uppercase eyebrow **+0.15…0.22em**.
- **Hizalama:** farklı font boyutlarını **taban çizgisinden** hizala, ortadan değil.

## Boşluk (8pt grid)

- **8px taban** (ince ayrım için 4px): 4 · 8 · 12 · 16 · 24 · 32 · 48 · 64 · 96 … Her margin/padding/gap bu basamaklardan.
- **Yakınlık = ilişki:** ilişkili öğeler yakın; **iç boşluk ≤ dış boşluk** (öğe içi < gruplar arası).
- **Bol boşlukla başla, sonra azalt.** Hero/bölüm nefesi cömert.

## Görsel Stil & Imagery

Modern lüks + kurumsal netlik: koyu, ferah, kısıtlı (hero'lar onyx üstünde altın vurgu; bol boşluk) · **kanıt > dekor** (gerçek ürün makro + gerçek uygulama ekranı — uydurma/temsilî arayüz mockup'ı değil) · görseller arası tutarlılık (tek tipografi/renk sistemi) güvenin ta kendisidir · ince altın doku az (hairline ayraç, CTA gradyanı) · sakin mikro-hareket (fade/slide, simgede hafif ışıltı — asla zıpzıp). Serbest malzeme: stok, 3D, illustration, AI, animation.

**"MVP artığı"ndan kaçın** (güveni kıran #1 sinyal): uyumsuz ikonlar, cılız/sahte ekran görüntüleri, muğlak özellik kartları, tutarsız boşluklar, jenerik illüstrasyon paketleri, uydurma oynayan fiyat ticker'ı. **Kaçın:** neon, doygun sarı-altın, kalabalık kolaj, klişe stok, uydurma UI mockup, tutarsız tasarım, aşırı efekt.

## Hiyerarşi, Köşe & Gölge

- **Rakip öğeleri geri plana at** (yalnız anahtarı öne çıkarma yetmez). Etiketler ikincil: küçük, düşük kontrast, açık renk.
- **Köşe yarıçapı tutarlı** (bizde orta ~10-16px; kurumsal his).
- **Gölge en fazla 5 basamak**, yükseklikle ölçekli — ama **koyu modda gölge değil, yükseldikçe açılan yüzey** (luminance elevation).

## Token'lar (Astro implementasyonu)

**Sistem düşün, tek tek değer uydurma:** renk, boşluk, font boyutu, gölge, köşe — hepsini önceden tanımla; bileşen yaparken hazır token'dan seç, yeni değer icat etme.

**3 katmanlı token:** **primitive** (ham rampa: `--onyx`, `--gold`, `--champagne`, `--bronze`, `--ivory` + nötr basamaklar) → **semantic** (rol: `--bg`, `--surface`, `--surface-raised`, `--text`, `--text-muted`, `--accent`, `--accent-gradient`, `--hairline`) → **tema** (light/dark eşlemesi). Bileşenler **yalnız semantic token** kullanır, asla ham hex. Değerler tek dosyada: `src/styles/tokens.css`.

```css
:root[data-theme="dark"] {
  --bg: var(--onyx);            /* #161310 */
  --surface: #221D17;          /* yükseldikçe açılır */
  --surface-raised: #2C2620;
  --text: #EDE7DA;  --text-muted: #A79E8C;
  --accent: var(--gold);
  --accent-gradient: linear-gradient(135deg, var(--champagne), var(--gold) 55%, var(--bronze));
  --hairline: #3A342B;
}
:root[data-theme="light"] {
  --bg: var(--ivory);  --surface: #FFFFFF;
  --text: #1C1813;  --text-muted: #6E6559;
  --hairline: #E7E1D5;         /* --accent aynı */
}
```

**Font tokenları:** `--font-display: "Playfair Display"` (yalnız başlık) · `--font-body: "Inter"`. Astro'da `@fontsource/playfair-display` + `@fontsource-variable/inter` ile **self-host** (harici CDN yok → hızlı + izleyici-temiz). `<html data-theme>` ile tema geçişi; altın yalnız `--accent`/`--accent-gradient` üzerinden — gövde metninde değil.

## Neden bu yön

Premium'un evrensel formülü _koyu çapa + kısıtlı metal + yumuşak nötr_ — bizde Onyx + Antika Altın + Fildişi, "siyah+altın+fildişi" klasik lüks standardının kuyuma özel hâli. Antika altın sofistike, doygun sarı ucuz; altın gradyanla metalik parlar, koyu zeminde en iyi okunur. Onyx çapa ciddiyet ve kurumsal güven verir, altını vurguya iter. Fildişi + bol boşluk premium sıcaklık. Yüksek kontrastlı serif başlık kuyumcu zarafetini, nötr sans gövde yazılım netliğini taşır. Hepsi tek amaçta buluşur: **güven veren kurumsallık.**

## Kaynaklar

**Tasarım-zanaatı:** [Refactoring UI](https://refactoringui.com/) ([özet](https://www.sglavoie.com/posts/book-summary-refactoring-ui/)) · [Modular Scale](https://www.modularscale.com/) · [Type Scale](https://typescale.com/) · [8pt Grid — WP Dean](https://wpdean.com/what-is-the-8-point-grid-system/) · [4/8pt — Designership](https://www.thedesignership.com/blog/the-ultimate-spacing-guide-for-ui-designers) · [Satır uzunluğu/yüksekliği — UXPin](https://www.uxpin.com/studio/blog/optimal-line-length-for-readability/) · [USWDS Typography](https://designsystem.digital.gov/components/typography/) · [60-30-10 — sixtythirtyten](https://www.sixtythirtyten.co/blog/60-30-10-rule-complete-guide) · [Erişilebilir 60-30-10 — Vision Australia](https://www.visionaustralia.org/business-consulting/digital-access/Creating-accessible-digital-colour-palettes-60-30-10-design-rule) · [UI Color Palette — IxDF](https://ixdf.org/literature/article/ui-color-palette)

**Çapraz kontrol — birinci-el design system'ler:** [Material Design 3 — Type Scale](https://m3.material.io/styles/typography/type-scale-tokens) · [Material — Dark Theme Elevation](https://codelabs.developers.google.com/codelabs/design-material-darktheme) · [Apple HIG — Typography](https://developer.apple.com/design/human-interface-guidelines/typography) · [IBM Carbon — Spacing](https://carbondesignsystem.com/elements/spacing/overview/) · [Butterick — Practical Typography](https://practicaltypography.com/summary-of-key-rules.html)

**Marka/renk/lüks:** [Hook Agency — Luxury Colors](https://hookagency.com/blog/luxury-website-colors/) · [zoviz — Luxury Palette](https://zoviz.com/blog/luxury-brand-colors-meanings) · [Joe Kotlan — Gold on Web](https://www.joekotlan.com/using-gold-color-web/) · [Raze Growth — MVP Residue](https://razegrowth.com/blog/b2b-saas-design-agency-tips) · [The Good — User Trust](https://thegood.com/insights/user-trust/) · [Muzli — Dark Mode Tokens](https://muz.li/blog/dark-mode-design-systems-a-complete-guide-to-patterns-tokens-and-hierarchy/) · [Setproduct — UI Kit Foundation](https://www.setproduct.com/blog/how-to-design-a-ui-kit-foundation)

**Dokümantasyon yapısı:** [NN/g — Design Systems vs Style Guides](https://www.nngroup.com/articles/design-systems-vs-style-guides/) · [Inkbot — Brand Book](https://inkbotdesign.com/creating-a-brand-book/)

---

_Tek görsel doğruluk kaynağı. Strateji/ses: `KUYUMSMART-CONTEXT.md` · web düzeni: `KUYUMSMART-WEB-SITESI.md`._
