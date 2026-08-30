import { definePreset } from '@primeuix/themes';
import Aura from '@primeuix/themes/aura';

/**
 * The KuyumSmart theme.
 *
 * Deliberately tiny. Aura defines every token as `light-dark(lightValue, darkValue)`, so anything we
 * don't override is already correct in both colour schemes. Built-in palettes only — no raw hex
 * lives here or anywhere else in the app; the hex in the comments below is just a read-out of what
 * each palette reference currently resolves to, for a quick visual reference.
 *
 * KuyumSmart teması. Bilinçli olarak küçük tutuldu. Aura zaten her token'ı
 * light-dark(açıkDeğer, koyuDeğer) olarak tanımlıyor, yani üzerine yazmadığımız her şey her iki
 * şemada da zaten doğru. Sadece hazır paletler kullanılıyor — ne burada ne de uygulamanın başka
 * bir yerinde ham hex renk yok; aşağıdaki yorumlardaki hex kodları sadece her palet referansının
 * şu an neye karşılık geldiğini gösteren hızlı bir görsel referans.
 */
export const KuyumPreset = definePreset(Aura, {
  semantic: {
    // Brand ramp — amber carries gold (Aura's own default is emerald).
    // Marka rengi rampası — altını amber taşıyor (Aura'nın varsayılanı emerald'dı).
    primary: {
      50: '{amber.50}',
      100: '{amber.100}',
      200: '{amber.200}',
      300: '{amber.300}',
      400: '{amber.400}',
      500: '{amber.500}',
      600: '{amber.600}',
      700: '{amber.700}',
      800: '{amber.800}',
      900: '{amber.900}',
      950: '{amber.950}',

      // Text on gold buttons — white fails contrast in both schemes (2.15:1 light / 1.67:1 dark).
      // #451a03 clears AA in both (6.97:1 / 8.97:1). Don't "fix" this back to white.
      // Altın butonların üzerindeki yazı rengi — beyaz her iki şemada da kontrastı geçemiyor
      // (2.15:1 açık / 1.67:1 koyu). #451a03 ikisinde de AA'yı geçiyor (6.97:1 / 8.97:1).
      // Bunu tekrar beyaza "düzeltme".
      contrastColor: '{amber.950}',
    },
  },

  // App-level tokens PrimeNG has no opinion on, reaching Tailwind via the `@theme inline` bridge in
  // styles.css. Each is `light-dark()` so it follows the scheme like every built-in token does.
  //
  // PrimeNG'in fikri olmayan uygulama seviyesi token'lar, styles.css'teki `@theme inline` köprüsü
  // üzerinden Tailwind'e ulaşıyor. Her biri `light-dark()`, yani her hazır token gibi şemayı takip
  // ediyor.
  extend: {
    app: {
      // Surface behind panels — PrimeNG has content.background but nothing for the page itself.
      // Panellerin arkasındaki zemin — PrimeNG'de content.background var ama sayfanın kendisi
      // için bir şey yok.
      page: {
        background: 'light-dark({surface.50}, {surface.950})',
      },

      // Text/icon accent colours — one token per intent instead of naming two palette stops
      // (`text-primary-700 dark:text-primary-400`) at every call site.
      //
      // Yazı/ikon vurgu renkleri — her kullanım yerinde iki palet tonu yazmak yerine
      // (`text-primary-700 dark:text-primary-400`), niyet başına tek bir token.
      accent: {
        // brand — #b45309 light / #fbbf24 dark
        // marka — açık modda #b45309 / koyu modda #fbbf24
        primary: 'light-dark({primary.700}, {primary.400})',
        // error state — #dc2626 light / #f87171 dark
        // hata durumu — açık modda #dc2626 / koyu modda #f87171
        error: 'light-dark({red.600}, {red.400})',
        // warning state — #ea580c light / #fb923c dark
        // uyarı durumu — açık modda #ea580c / koyu modda #fb923c
        warn: 'light-dark({orange.600}, {orange.400})',
        // info state — #2563eb light / #60a5fa dark
        // bilgi durumu — açık modda #2563eb / koyu modda #60a5fa
        info: 'light-dark({blue.600}, {blue.400})',
        // success state — #16a34a light / #4ade80 dark
        // başarı durumu — açık modda #16a34a / koyu modda #4ade80
        success: 'light-dark({green.600}, {green.400})',
        // help / secondary — #9333ea light / #c084fc dark
        // yardım / ikincil — açık modda #9333ea / koyu modda #c084fc
        help: 'light-dark({purple.600}, {purple.400})',
      },

      // Tinted card background behind an `accent-*` text/icon. Same split PrimeNG's own Message
      // component uses: light takes the palette's pale `.50` stop near-opaque, dark mixes `.400`
      // down to 16%.
      //
      // Bir `accent-*` yazı/ikonun arkasındaki tonlu kart arka planı. PrimeNG'in kendi Message
      // bileşeninin kullandığı aynı ayrım: açık modda paletin soluk `.50` tonu neredeyse opak,
      // koyu modda `.400` tonu %16'ya kadar karıştırılıyor.
      accentSurface: {
        // brand card bg — #fffbeb @95% light / #fbbf24 @16% dark
        // marka kartı arka planı — açık modda #fffbeb %95 / koyu modda #fbbf24 %16
        primary:
          'light-dark(color-mix(in srgb, {primary.50}, transparent 5%), color-mix(in srgb, {primary.400}, transparent 84%))',
        // error card bg — #fef2f2 @95% light / #f87171 @16% dark
        // hata kartı arka planı — açık modda #fef2f2 %95 / koyu modda #f87171 %16
        error:
          'light-dark(color-mix(in srgb, {red.50}, transparent 5%), color-mix(in srgb, {red.400}, transparent 84%))',
        // Yellow, not orange — orange at 16% over a dark panel composites to a muddy brown, yellow
        // reads as mustard instead. `accent.warn` above stays orange (matches Button/Tag/Badge).
        //
        // Turuncu değil sarı — turuncu, koyu bir panelin üzerinde %16 oranında karışınca kirli
        // bir kahverengiye dönüşüyor, sarı ise hardal tonuna dönüşüyor. Yukarıdaki `accent.warn`
        // turuncu kalıyor (Button/Tag/Badge ile eşleşsin diye).
        //
        // warning card bg — #fefce8 @95% light / #facc15 @16% dark
        // uyarı kartı arka planı — açık modda #fefce8 %95 / koyu modda #facc15 %16
        warn: 'light-dark(color-mix(in srgb, {yellow.50}, transparent 5%), color-mix(in srgb, {yellow.400}, transparent 84%))',
        // info card bg — #eff6ff @95% light / #60a5fa @16% dark
        // bilgi kartı arka planı — açık modda #eff6ff %95 / koyu modda #60a5fa %16
        info: 'light-dark(color-mix(in srgb, {blue.50}, transparent 5%), color-mix(in srgb, {blue.400}, transparent 84%))',
        // success card bg — #f0fdf4 @95% light / #4ade80 @16% dark
        // başarı kartı arka planı — açık modda #f0fdf4 %95 / koyu modda #4ade80 %16
        success:
          'light-dark(color-mix(in srgb, {green.50}, transparent 5%), color-mix(in srgb, {green.400}, transparent 84%))',
        // help card bg — #faf5ff @95% light / #c084fc @16% dark
        // yardım kartı arka planı — açık modda #faf5ff %95 / koyu modda #c084fc %16
        help: 'light-dark(color-mix(in srgb, {purple.50}, transparent 5%), color-mix(in srgb, {purple.400}, transparent 84%))',
      },

      // Border that pairs with accentSurface — a distinct stop, not a fraction of the same
      // background, so it reads as an edge instead of blending into the tint.
      //
      // accentSurface ile eşleşen kenarlık — aynı arka planın bir kesri değil, ayrı bir ton;
      // böylece tonun içine karışmak yerine bir kenar gibi okunuyor.
      accentSurfaceEdge: {
        // The WARM two take a light stop in dark mode, the cool four keep the dark one — same lesson as
        // `accentSurface.warn` above, one layer out. A dark warm stop thinned over a near-black panel loses
        // its saturation before it loses its lightness, so it composites to mud: `{primary.700}` @36% over
        // #18181b lands on rgb(80,45,20), a brown line nobody chose. A light stop at a higher alpha keeps the
        // hue — `{primary.400}` @50% lands on rgb(138,108,32), gold. Blue/green/red/purple don't need it:
        // their hue survives the thinning (blue.700 @36% → rgb(26,43,95), still blue).
        //
        // SICAK ikili koyu temada açık ton alır, soğuk dördü koyu tonda kalır — yukarıdaki
        // `accentSurface.warn` ile aynı ders, bir katman dışarıda. Koyu sıcak bir ton, siyaha yakın panel
        // üzerinde inceltilince açıklığını değil doygunluğunu önce kaybeder ve çamura döner:
        // `{primary.700}` %36 → rgb(80,45,20), kimsenin seçmediği bir kahverengi. Açık ton + daha yüksek
        // alfa rengi korur: `{primary.400}` %50 → rgb(138,108,32), altın.
        //
        // brand card border — #fde68a light / #fbbf24 @50% dark
        // marka kartı kenarlığı — açık modda #fde68a / koyu modda #fbbf24 %50
        primary: 'light-dark({primary.200}, color-mix(in srgb, {primary.400}, transparent 50%))',
        // error card border — #fecaca light / #b91c1c @36% dark
        // hata kartı kenarlığı — açık modda #fecaca / koyu modda #b91c1c %36
        error: 'light-dark({red.200}, color-mix(in srgb, {red.700}, transparent 64%))',
        // warning card border (yellow) — #fef08a light / #facc15 @50% dark
        // uyarı kartı kenarlığı (sarı) — açık modda #fef08a / koyu modda #facc15 %50
        warn: 'light-dark({yellow.200}, color-mix(in srgb, {yellow.400}, transparent 50%))',
        // info card border — #bfdbfe light / #1d4ed8 @36% dark
        // bilgi kartı kenarlığı — açık modda #bfdbfe / koyu modda #1d4ed8 %36
        info: 'light-dark({blue.200}, color-mix(in srgb, {blue.700}, transparent 64%))',
        // success card border — #bbf7d0 light / #15803d @36% dark
        // başarı kartı kenarlığı — açık modda #bbf7d0 / koyu modda #15803d %36
        success: 'light-dark({green.200}, color-mix(in srgb, {green.700}, transparent 64%))',
        // help card border — #e9d5ff light / #a21caf @36% dark
        // yardım kartı kenarlığı — açık modda #e9d5ff / koyu modda #a21caf %36
        help: 'light-dark({purple.200}, color-mix(in srgb, {purple.700}, transparent 64%))',
      },

      // Six decorative hues for things that need to look different from each other (category
      // chips, store tags) but carry no success/warn/error meaning — kept out of `accent` so a
      // decorative red can't be mistaken for an alert.
      //
      // Birbirinden farklı görünmesi gereken ama başarı/uyarı/hata anlamı taşımayan şeyler için
      // (kategori etiketleri, mağaza etiketleri) altı dekoratif ton — dekoratif bir kırmızı bir
      // uyarıyla karışmasın diye `accent`'ın dışında tutuldu.
      category: {
        // category #1 — #0f766e light / #2dd4bf dark
        // kategori #1 — açık modda #0f766e / koyu modda #2dd4bf
        teal: 'light-dark({teal.700}, {teal.400})',
        // category #2 — #0e7490 light / #22d3ee dark
        // kategori #2 — açık modda #0e7490 / koyu modda #22d3ee
        cyan: 'light-dark({cyan.700}, {cyan.400})',
        // category #3 — #4f46e5 light / #818cf8 dark
        // kategori #3 — açık modda #4f46e5 / koyu modda #818cf8
        indigo: 'light-dark({indigo.600}, {indigo.400})',
        // category #4 — #be185d light / #f472b6 dark
        // kategori #4 — açık modda #be185d / koyu modda #f472b6
        pink: 'light-dark({pink.700}, {pink.400})',
        // category #5 — #a21caf light / #e879f9 dark
        // kategori #5 — açık modda #a21caf / koyu modda #e879f9
        fuchsia: 'light-dark({fuchsia.700}, {fuchsia.400})',
        // category #6 — #4d7c0f light / #a3e635 dark
        // kategori #6 — açık modda #4d7c0f / koyu modda #a3e635
        lime: 'light-dark({lime.700}, {lime.400})',
      },

      // Same tinted-panel pair as accentSurface, for the category colours.
      // Kategori renkleri için accentSurface ile aynı tonlu panel çifti.
      categorySurface: {
        // teal card bg — #f0fdfa @95% light / #2dd4bf @16% dark
        // teal kartı arka planı — açık modda #f0fdfa %95 / koyu modda #2dd4bf %16
        teal: 'light-dark(color-mix(in srgb, {teal.50}, transparent 5%), color-mix(in srgb, {teal.400}, transparent 84%))',
        // cyan card bg — #ecfeff @95% light / #22d3ee @16% dark
        // cyan kartı arka planı — açık modda #ecfeff %95 / koyu modda #22d3ee %16
        cyan: 'light-dark(color-mix(in srgb, {cyan.50}, transparent 5%), color-mix(in srgb, {cyan.400}, transparent 84%))',
        // indigo card bg — #eef2ff @95% light / #818cf8 @16% dark
        // indigo kartı arka planı — açık modda #eef2ff %95 / koyu modda #818cf8 %16
        indigo:
          'light-dark(color-mix(in srgb, {indigo.50}, transparent 5%), color-mix(in srgb, {indigo.400}, transparent 84%))',
        // pink card bg — #fdf2f8 @95% light / #f472b6 @16% dark
        // pembe kartı arka planı — açık modda #fdf2f8 %95 / koyu modda #f472b6 %16
        pink: 'light-dark(color-mix(in srgb, {pink.50}, transparent 5%), color-mix(in srgb, {pink.400}, transparent 84%))',
        // fuchsia card bg — #fdf4ff @95% light / #e879f9 @16% dark
        // fuşya kartı arka planı — açık modda #fdf4ff %95 / koyu modda #e879f9 %16
        fuchsia:
          'light-dark(color-mix(in srgb, {fuchsia.50}, transparent 5%), color-mix(in srgb, {fuchsia.400}, transparent 84%))',
        // lime card bg — #f7fee7 @95% light / #a3e635 @16% dark
        // lime kartı arka planı — açık modda #f7fee7 %95 / koyu modda #a3e635 %16
        lime: 'light-dark(color-mix(in srgb, {lime.50}, transparent 5%), color-mix(in srgb, {lime.400}, transparent 84%))',
      },

      // Border that pairs with categorySurface.
      // categorySurface ile eşleşen kenarlık.
      categorySurfaceEdge: {
        // teal card border — #99f6e4 light / #0f766e @36% dark
        // teal kartı kenarlığı — açık modda #99f6e4 / koyu modda #0f766e %36
        teal: 'light-dark({teal.200}, color-mix(in srgb, {teal.700}, transparent 64%))',
        // cyan card border — #a5f3fc light / #0e7490 @36% dark
        // cyan kartı kenarlığı — açık modda #a5f3fc / koyu modda #0e7490 %36
        cyan: 'light-dark({cyan.200}, color-mix(in srgb, {cyan.700}, transparent 64%))',
        // indigo card border — #c7d2fe light / #4f46e5 @36% dark
        // indigo kartı kenarlığı — açık modda #c7d2fe / koyu modda #4f46e5 %36
        indigo: 'light-dark({indigo.200}, color-mix(in srgb, {indigo.700}, transparent 64%))',
        // pink card border — #fbcfe8 light / #be185d @36% dark
        // pembe kartı kenarlığı — açık modda #fbcfe8 / koyu modda #be185d %36
        pink: 'light-dark({pink.200}, color-mix(in srgb, {pink.700}, transparent 64%))',
        // fuchsia card border — #f5d0fe light / #a21caf @36% dark
        // fuşya kartı kenarlığı — açık modda #f5d0fe / koyu modda #a21caf %36
        fuchsia: 'light-dark({fuchsia.200}, color-mix(in srgb, {fuchsia.700}, transparent 64%))',
        // lime card border — #d9f99d light / #4d7c0f @36% dark
        // lime kartı kenarlığı — açık modda #d9f99d / koyu modda #4d7c0f %36
        lime: 'light-dark({lime.200}, color-mix(in srgb, {lime.700}, transparent 64%))',
      },

      // What a POS line is made of — the five instruments value arrives and leaves in.
      //
      // The glyphs deliberately share a shape per substance (a bar is a bar, hurda is hurda), so on
      // the counter grid tone is the whole difference between "Gram Altın" and "Gram Gümüş". It also
      // makes the grid hittable without reading: a seller reaching for cash goes for the green
      // button, not for the third one along, which is the difference between a tap and a squint with
      // a customer waiting.
      //
      // Kept out of `accent` on purpose. `accent.success` is also green and `accent.info` is also
      // blue, but those two carry state — "this went well", "read this" — and a banknote is not a
      // success. Colour here says what a thing is made of, never how it is going.
      //
      // Bir POS satırının neyden yapıldığı — değerin gelip gittiği beş araç.
      //
      // Glifler her madde için bilerek aynı şekli paylaşır (külçe külçedir, hurda hurdadır); bu
      // yüzden tezgâh ızgarasında "Gram Altın" ile "Gram Gümüş" arasındaki tüm fark tondur. Ayrıca
      // ızgarayı okumadan basılabilir hale getirir: nakde uzanan bir satıcı yeşil butona gider,
      // soldan üçüncüsüne değil — müşteri beklerken tek dokunuşla gözünü kısmak arasındaki fark bu.
      //
      // Bilerek `accent`'ın dışında. `accent.success` de yeşil, `accent.info` de mavi; ama o ikisi
      // durum taşır — "bu iyi gitti", "şunu oku" — ve bir banknot bir başarı değildir. Buradaki renk
      // bir şeyin neyden yapıldığını söyler, nasıl gittiğini asla.
      tender: {
        // gold — #b45309 light / #fbbf24 dark. The brand ramp itself, because the brand ramp is
        // amber because gold is amber; the name is what lets a screen say "gold" and not "primary".
        // altın — açık modda #b45309 / koyu modda #fbbf24. Marka rampasının kendisi; çünkü marka
        // rampası amber, çünkü altın amber. Ad, bir ekranın "primary" değil "altın" diyebilmesi için.
        gold: 'light-dark({primary.700}, {primary.400})',
        // silver — #475569 light / #cbd5e1 dark. Slate in both schemes rather than `{surface.*}`,
        // which is slate in light but zinc in dark: silver's blue cast is what reads as polished
        // metal, and a neutral grey loses it exactly where the icon sits on a dark panel. Kept off
        // `{surface.500}` too — that is what `text-muted-color` resolves to in light mode, and an
        // icon painted in it reads as disabled rather than as metal.
        // gümüş — açık modda #475569 / koyu modda #cbd5e1. İki şemada da slate; `{surface.*}` değil,
        // çünkü o açık modda slate ama koyu modda zinc: gümüşün maviye çalan tonu, parlatılmış maden
        // gibi okunmasını sağlayan şey ve nötr bir gri bunu tam da ikonun koyu panelde durduğu yerde
        // kaybediyor. `{surface.500}`'ten de uzak tutuldu — açık modda `text-muted-color` ona
        // çözülüyor ve o tonla boyanan bir ikon maden gibi değil, devre dışı gibi okunuyor.
        silver: 'light-dark({slate.600}, {slate.300})',
        // cash — #15803d light / #4ade80 dark. Money green, the one colour association on this grid
        // that needs no learning.
        // nakit — açık modda #15803d / koyu modda #4ade80. Para yeşili; bu ızgarada öğrenilmesi
        // gerekmeyen tek renk çağrışımı.
        cash: 'light-dark({green.700}, {green.400})',
        // card — #7c3aed light / #a78bfa dark. Violet, not the `accent.help` purple beside it: the
        // two rails sit next to each other in the grid and have to separate at a glance.
        // kart — açık modda #7c3aed / koyu modda #a78bfa. Yanındaki `accent.help` moru değil violet:
        // iki ödeme kanalı ızgarada yan yana duruyor ve bir bakışta ayrılmaları gerekiyor.
        card: 'light-dark({violet.600}, {violet.400})',
        // transfer — #2563eb light / #60a5fa dark. Bank blue, which is what the glyph is too.
        // havale — açık modda #2563eb / koyu modda #60a5fa. Banka mavisi; glifin kendisi de o zaten.
        transfer: 'light-dark({blue.600}, {blue.400})',
      },

      // Solid background for a graphic marker with its own white label (a "SOLD" stamp on a product
      // photo) — deliberately not light-dark(), a stamp shouldn't shift tone between schemes.
      //
      // Kendi beyaz yazısı olan grafik bir işaretin (ürün fotoğrafındaki "SATILDI" damgası gibi)
      // düz arka planı — bilinçli olarak light-dark() değil, bir damganın şemaya göre tonu
      // değişmemeli.
      stamp: {
        // red stamp — #b91c1c, fixed
        // kırmızı damga — #b91c1c, sabit
        error: '{red.700}',
        // orange stamp — #c2410c, fixed
        // turuncu damga — #c2410c, sabit
        warn: '{orange.700}',
        // green stamp — #15803d, fixed (green.600 is only 3.30:1 with white)
        // yeşil damga — #15803d, sabit (green.600 beyazla sadece 3.30:1, yetmiyor)
        success: '{green.700}',
        // Neutral "TRASHED" stamp. Borrows PrimeNG's own surface ramp, which is the one primitive
        // palette that isn't scheme-fixed — so unlike the three above this shifts very slightly.
        //
        // Nötr "SİLİNDİ" damgası. PrimeNG'in kendi surface rampasını kullanıyor; bu, şemaya göre
        // sabit olmayan tek ilkel palet — yani yukarıdaki üçünün aksine bu hafifçe değişiyor.
        //
        // #334155 light / #3f3f46 dark
        // açık modda #334155 / koyu modda #3f3f46
        secondary: '{surface.700}',
      },
    },
  },

  // Component tokens. One entry per component we have a reason to disagree with Aura about; the
  // reason is written above each.
  components: {
    /*
     * The nav panel, one step up from Aura: an 18px glyph over a 15px label, so a row is found by
     * its icon instead of read word by word. The touch sizes live in `styles/touch.css`.
     *
     * The `css` line is here because `menuButton.icon.size` reaches nothing on its own — PrimeNG
     * spends it on `.p-sidebar-menu-button svg`, and our icons are PrimeIcons `<i class="pi">` font
     * glyphs. Routing the glyph back through the token is what keeps it the single knob, and what
     * lets the touch tier resize these with one variable and no selector of its own.
     */
    sidebar: {
      menuButton: { fontSize: '0.9375rem', icon: { size: '1.125rem' } },
      menuSubButton: { fontSize: '0.9375rem' },
      css: `.p-sidebar-menu-button .pi { font-size: var(--p-sidebar-menu-button-icon-size); }`,
    },

    /*
     * The one place Aura is not `light-dark()`, so the one place we have to be.
     *
     * Aura ships Gallery as a lightbox: its token set carries no colour-scheme split at all and points
     * straight at the surface ramp — `backdrop`/`header`/`footer` at `{surface.950}`, thumbnails at
     * `{surface.800}`. That ramp is *not* inverted between schemes (`950` is
     * `light-dark({slate.950}, {zinc.950})`, near-black in both) — scheme-following components reach it
     * through the semantic aliases instead, the way Card takes `{content.background}`. So the product
     * photo sat in a black well on a white page.
     *
     * Every value below is the same distance off `content.background` in both schemes: one surface stop
     * for the well, two for the thumbnails so they stay visible against it.
     *
     * Aura'nın `light-dark()` kullanmadığı tek yer, dolayısıyla bizim kullanmak zorunda olduğumuz tek yer.
     *
     * Aura, Gallery'yi bir lightbox olarak gönderiyor: token setinde renk şeması ayrımı hiç yok ve
     * doğrudan surface rampasını gösteriyor — `backdrop`/`header`/`footer` `{surface.950}`, küçük
     * görseller `{surface.800}`. O rampa şemalar arasında ters çevrilmiyor (`950`,
     * `light-dark({slate.950}, {zinc.950})`, ikisinde de siyaha yakın) — şemayı takip eden bileşenler
     * ona semantik takma adlar üzerinden ulaşıyor, Card'ın `{content.background}` alması gibi. Bu yüzden
     * ürün fotoğrafı beyaz sayfanın üstünde siyah bir kuyuda duruyordu.
     *
     * Aşağıdaki her değer iki şemada da `content.background`'a aynı uzaklıkta: kuyu için bir surface
     * tonu, küçük görseller kuyunun üstünde görünür kalsın diye iki ton.
     */
    gallery: {
      // The photo well — #f1f5f9 light / #18181b dark. Header and footer take the same value so the
      // thumbnail strip reads as part of the well instead of banding against it.
      // Fotoğraf kuyusu — açık modda #f1f5f9 / koyu modda #18181b. Başlık ve altlık aynı değeri alıyor
      // ki küçük görsel şeridi kuyunun içinden bir parça gibi okunsun, ona karşı bir bant gibi değil.
      backdrop: { background: 'light-dark({surface.100}, {surface.900})' },
      header: { background: 'light-dark({surface.100}, {surface.900})' },
      footer: {
        background: 'light-dark({surface.100}, {surface.900})',
        borderColor: '{content.border.color}',
      },

      // #e2e8f0 light / #27272a dark — one stop past the footer, so an unselected thumbnail still has
      // an edge. `activeBorderColor` stays Aura's `{primary.color}`: gold reads on both.
      // açık modda #e2e8f0 / koyu modda #27272a — altlıktan bir ton ötede, böylece seçili olmayan bir
      // küçük görselin de kenarı oluyor. `activeBorderColor` Aura'nın `{primary.color}`'ı olarak
      // kalıyor: altın iki şemada da okunuyor.
      thumbnail: {
        background: 'light-dark({surface.200}, {surface.800})',
        hoverBorderColor: 'light-dark({surface.300}, {surface.700})',
      },

      // Prev/next sit *on* the photo, not on the well, so the pill is translucent and inverted per
      // scheme — a white pill over an unknown image in light mode, a dark one in dark mode. Aura's
      // single dark pill vanished on the cream backgrounds our product shots are taken on.
      // İleri/geri okları kuyunun değil fotoğrafın *üstünde* duruyor; bu yüzden hap yarı saydam ve
      // şemaya göre ters — açık modda bilinmeyen bir görselin üstünde beyaz, koyu modda koyu bir hap.
      // Aura'nın tek koyu hapı, ürün çekimlerimizin yapıldığı krem zeminlerde kayboluyordu.
      navigation: {
        background:
          'light-dark(color-mix(in srgb, {surface.0}, transparent 25%), color-mix(in srgb, {surface.800}, transparent 40%))',
        color: '{text.muted.color}',
        hoverBackground: '{content.hover.background}',
        hoverColor: '{text.color}',
      },

      // Zoom/rotate/download. No screen projects a `<p-gallery-toolbar>` today — these are here
      // because the whole component was scheme-blind and leaving one group behind just means the
      // first screen that adds a toolbar gets a near-black pill on a light page.
      // Yakınlaştır/döndür/indir. Bugün hiçbir ekran `<p-gallery-toolbar>` basmıyor — bunlar burada,
      // çünkü bileşenin tamamı şemaya kördü ve tek bir grubu geride bırakmak, araç çubuğu ekleyen ilk
      // ekranın açık sayfada siyaha yakın bir hap alması demek.
      action: {
        color: '{text.muted.color}',
        hoverBackground: '{content.hover.background}',
        hoverColor: '{text.color}',
      },
    },
  },
});
