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
        // Dark takes 12%, not the family's 16%, and the reason is the hue rather than the maths.
        // Amber at the lightness a 16% wash lands on (OKLCH L 0.32) is not gold — it is brown, because
        // brown IS dark low-chroma amber. Blue and green survive the same treatment with their names
        // intact; the warm end does not. 12% drops the chroma from 0.038 to 0.029, which is what turns
        // the panel from mud into a warm dark surface, and 1.28:1 still sits inside the family's band
        // (error 1.27, help 1.29, info 1.30). The gold is not lost — it lives in `accent.primary` and
        // the edge, where the tone is light enough to actually read as gold.
        //
        // Koyu tema ailenin %16'sını değil %12'yi alıyor; sebebi matematik değil, tonun kendisi.
        // %16'lık bir yıkamanın indiği açıklıkta (OKLCH L 0.32) kehribar altın değildir — kahverengidir,
        // çünkü kahverengi zaten koyu ve düşük kromalı kehribardır. Mavi ve yeşil aynı işlemden adlarını
        // koruyarak çıkıyor; sıcak uç çıkamıyor. %12, kromayı 0.038'den 0.029'a indiriyor — paneli
        // çamurdan sıcak koyu bir yüzeye çeviren şey bu; 1.28:1 ise hâlâ ailenin bandının içinde
        // (error 1.27, help 1.29, info 1.30). Altın kaybolmuyor: `accent.primary`'de ve kenarda yaşıyor,
        // orada ton altın gibi okunacak kadar açık.
        //
        // brand card bg — #fffbeb @95% light / #fbbf24 @12% dark → #332c1c
        // marka kartı arka planı — açık modda #fffbeb %95 / koyu modda #fbbf24 %12 → #332c1c
        primary:
          'light-dark(color-mix(in srgb, {primary.50}, transparent 5%), color-mix(in srgb, {primary.400}, transparent 88%))',
        // error card bg — #fef2f2 @95% light / #f87171 @16% dark
        // hata kartı arka planı — açık modda #fef2f2 %95 / koyu modda #f87171 %16
        error:
          'light-dark(color-mix(in srgb, {red.50}, transparent 5%), color-mix(in srgb, {red.400}, transparent 84%))',
        // Orange, matching `accent.warn` above — and the ONE token in this family that is deliberately
        // stronger than its siblings. This was yellow, to keep a warm wash from compositing to brown.
        // Measured, that trade was the wrong way round: yellow sits 7° from amber on the hue wheel, so
        // the warning panel and the BRAND panel came out the same colour — dEok 0.9 in dark, 0.5 in
        // light, the closest pair in the entire system. Hue alone cannot fix it either: at the family's
        // 16% there is not enough chroma left for any hue to register, so orange at 16% only trades the
        // collision from primary to error.
        //
        // So warn separates by intensity as well as hue — 30% dark, opaque `.100` light. It reads as
        // the strongest panel of the six (1.81:1 dark vs the family's 1.27–1.42), which is the right
        // hierarchy: a warning should outrank a brand tile. Do not "restore" it to the family alpha;
        // that is what made it invisible next to primary. Full numbers in `accentSurfaceEdge` below.
        //
        // Turuncu — yukarıdaki `accent.warn` ile eşleşiyor ve bu ailede bilerek kardeşlerinden güçlü
        // olan TEK token. Eskiden sarıydı; sıcak bir yıkamanın kahverengiye dönmesini engellemek için.
        // Ölçünce bu takasın ters olduğu çıktı: sarı, renk çemberinde kehribardan 7° uzakta, yani uyarı
        // paneliyle MARKA paneli aynı renge düşüyordu — koyu temada dEok 0.9, açıkta 0.5; sistemdeki en
        // yakın çift. Tonu değiştirmek de tek başına yetmiyor: ailenin %16'sında hiçbir tonun kendini
        // gösterecek kroması kalmıyor, turuncu %16'da çarpışmayı primary'den error'a taşımaktan öteye
        // gitmiyor.
        //
        // Bu yüzden warn tonla birlikte yoğunlukla da ayrışıyor — koyuda %30, açıkta opak `.100`.
        // Altının en güçlü paneli olarak okunuyor (koyuda 1.81:1, ailenin 1.27–1.42'sine karşı) ve
        // doğru hiyerarşi bu: bir uyarı, marka kutucuğunun önüne geçmeli. Aile alfasına "geri
        // düzeltme" — primary'nin yanında görünmez yapan şey oydu. Sayılar aşağıda `accentSurfaceEdge`'de.
        //
        // warning card bg — #ffedd5 light / #fb923c @30% dark → #5c3d25
        // uyarı kartı arka planı — açık modda #ffedd5 / koyu modda #fb923c %30 → #5c3d25
        warn: 'light-dark({orange.100}, color-mix(in srgb, {orange.400}, transparent 70%))',
        // info card bg — opaque #dbeafe light (1.22:1 on the page; the old #eff6ff @95% was 1.09:1 and a tinted
        // row in it did not show) / #60a5fa @16% dark
        // bilgi kartı arka planı — açık modda opak #dbeafe (sayfaya karşı 1.22:1; eski #eff6ff %95 1.09:1'di ve
        // onunla boyanan satır görünmüyordu) / koyu modda #60a5fa %16
        info: 'light-dark({blue.100}, color-mix(in srgb, {blue.400}, transparent 84%))',
        // success card bg — #f0fdf4 @95% light / #4ade80 @16% dark
        // başarı kartı arka planı — açık modda #f0fdf4 %95 / koyu modda #4ade80 %16
        success:
          'light-dark(color-mix(in srgb, {green.50}, transparent 5%), color-mix(in srgb, {green.400}, transparent 84%))',
        // help card bg — #faf5ff @95% light / #c084fc @16% dark
        // yardım kartı arka planı — açık modda #faf5ff %95 / koyu modda #c084fc %16
        help: 'light-dark(color-mix(in srgb, {purple.50}, transparent 5%), color-mix(in srgb, {purple.400}, transparent 84%))',
      },

      /*
       * The edge that pairs with accentSurface. One rule sets all six in both schemes: an accent
       * edge is this app's ordinary panel border, tinted — so it must land at the same contrast
       * against its own tint that `border-surface` lands against a plain panel. Measured, that
       * anchor is 1.23:1 in light and 1.70:1 in dark. Every value below is solved to it, and the
       * `x.xx:1` on each line is the measured result, not an intention.
       *
       * LIGHT keeps the opaque `.200` stop. It already measures 1.13–1.34:1, and opaque means the
       * edge does not shift when a card is mounted on something other than its own tint.
       *
       * DARK takes `.400` — the LIGHT stop — for all six. A dark stop thinned over a near-black
       * panel loses its saturation before its lightness and composites to mud: `{primary.700}` @36%
       * over #18181b lands on rgb(80,45,21), a brown nobody chose.
       *
       * The alpha is then solved PER INTENT, not shared, because at equal alpha a luminous hue reads
       * brighter, and because each edge sits on a tint of its own strength: amber needs ~23% to reach
       * 1.70:1, indigo and orange ~33%. A shared 50% is what put primary and warn at 3.1:1 — double
       * the rest of the family, a gold outline where the tint was supposed to do the talking. Ratios
       * are what's shared; alpha is the knob. Change a tint and its edge must be re-solved with it.
       *
       * accentSurface ile eşleşen kenar. Altısını da iki şemada tek kural belirliyor: bir accent
       * kenarı, bu uygulamanın olağan panel kenarının tonlanmış hâlidir — yani kendi tonuna karşı,
       * `border-surface`'in düz bir panele karşı durduğu kontrastta durmalı. Ölçülen çıpa: açık
       * modda 1.23:1, koyu modda 1.70:1. Aşağıdaki her değer buna göre çözüldü ve satırlardaki
       * `x.xx:1` bir niyet değil, ölçüm sonucu.
       *
       * AÇIK mod opak `.200` tonunda kalıyor. Zaten 1.13–1.34:1 ölçüyor ve opak olması, kart kendi
       * tonundan başka bir zemine oturduğunda kenarın kaymamasını sağlıyor.
       *
       * KOYU mod altısında da `.400`'ü — AÇIK tonu — alıyor. Koyu bir ton, siyaha yakın panel
       * üzerinde inceltilince açıklığını değil doygunluğunu önce kaybeder ve çamura döner:
       * `{primary.700}` %36, #18181b üzerinde rgb(80,45,21) — kimsenin seçmediği bir kahverengi.
       *
       * Alfa ise ortak değil, HER NİYET İÇİN AYRI çözüldü: eşit alfada parlak bir ton daha aydınlık
       * okunur ve her kenar kendi gücündeki bir tonun üstünde oturur — kehribar 1.70:1'e ~%23'te
       * varıyor, indigo ve turuncu ~%33'te. Bir tonu değiştirirsen kenarını da yeniden çözmen gerekir.
       * Ortak %50, tam da
       * primary ile warn'ı 3.1:1'e, ailenin iki katına çıkaran şeydi: tonun konuşması gereken yerde
       * altın bir çerçeve. Ortak olan oran; alfa ise ayar düğmesi.
       */
      accentSurfaceEdge: {
        // brand edge — #fde68a 1.20:1 light / composites to #68531e 1.69:1 dark
        // marka kenarı — açık modda #fde68a 1.20:1 / koyu modda #68531e 1.69:1
        primary: 'light-dark({primary.200}, color-mix(in srgb, {primary.400}, transparent 77%))',
        // error edge — #fecaca 1.33:1 light / composites to #773e40 1.69:1 dark
        // hata kenarı — açık modda #fecaca 1.33:1 / koyu modda #773e40 1.69:1
        error: 'light-dark({red.200}, color-mix(in srgb, {red.400}, transparent 68%))',
        // warning edge (orange, following accentSurface.warn) — #fed7aa 1.18:1 light / #90582c 1.70:1 dark
        // uyarı kenarı (accentSurface.warn'ı takiben turuncu) — açık modda #fed7aa 1.18:1 / koyu modda #90582c 1.70:1
        warn: 'light-dark({orange.200}, color-mix(in srgb, {orange.400}, transparent 67%))',
        // info edge — #bfdbfe 1.31:1 light / composites to #365277 1.70:1 dark
        // bilgi kenarı — açık modda #bfdbfe 1.31:1 / koyu modda #365277 1.70:1
        info: 'light-dark({blue.200}, color-mix(in srgb, {blue.400}, transparent 70%))',
        // success edge — #bbf7d0 1.16:1 light / composites to #2a5f3f 1.69:1 dark
        // başarı kenarı — açık modda #bbf7d0 1.16:1 / koyu modda #2a5f3f 1.69:1
        success: 'light-dark({green.200}, color-mix(in srgb, {green.400}, transparent 76%))',
        // help edge — #e9d5ff 1.27:1 light / composites to #5e4579 1.70:1 dark
        // yardım kenarı — açık modda #e9d5ff 1.27:1 / koyu modda #5e4579 1.70:1
        help: 'light-dark({purple.200}, color-mix(in srgb, {purple.400}, transparent 69%))',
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

      /*
       * The edge that pairs with categorySurface — same rule as accentSurfaceEdge above, same
       * anchor (1.23:1 light / 1.70:1 dark), same per-intent alpha. Not a stylistic echo: stat-card
       * puts accent and category swatches in one row, so an edge that is calibrated in one family
       * and not the other reads as a mistake the moment the two sit side by side.
       *
       * categorySurface ile eşleşen kenar — yukarıdaki accentSurfaceEdge ile aynı kural, aynı çıpa
       * (açık 1.23:1 / koyu 1.70:1), aynı niyet-başına alfa. Süs olsun diye değil: stat-card accent
       * ve category örneklerini tek sıraya diziyor, dolayısıyla bir ailede kalibre edilip diğerinde
       * edilmeyen bir kenar, ikisi yan yana gelir gelmez hata gibi okunuyor.
       */
      categorySurfaceEdge: {
        // teal edge — #99f6e4 1.21:1 light / composites to #205d57 1.70:1 dark
        // teal kenarı — açık modda #99f6e4 1.21:1 / koyu modda #205d57 1.70:1
        teal: 'light-dark({teal.200}, color-mix(in srgb, {teal.400}, transparent 75%))',
        // cyan edge — #a5f3fc 1.20:1 light / composites to #1c5c68 1.70:1 dark
        // cyan kenarı — açık modda #a5f3fc 1.20:1 / koyu modda #1c5c68 1.70:1
        cyan: 'light-dark({cyan.200}, color-mix(in srgb, {cyan.400}, transparent 76%))',
        // indigo edge — #c7d2fe 1.34:1 light / composites to #464b7c 1.69:1 dark
        // indigo kenarı — açık modda #c7d2fe 1.34:1 / koyu modda #464b7c 1.69:1
        indigo: 'light-dark({indigo.200}, color-mix(in srgb, {indigo.400}, transparent 67%))',
        // pink edge — #fbcfe8 1.27:1 light / composites to #743e5c 1.70:1 dark
        // pembe kenarı — açık modda #fbcfe8 1.27:1 / koyu modda #743e5c 1.70:1
        pink: 'light-dark({pink.200}, color-mix(in srgb, {pink.400}, transparent 69%))',
        // fuchsia edge — #f5d0fe 1.28:1 light / composites to #6c3f75 1.69:1 dark
        // fuşya kenarı — açık modda #f5d0fe 1.28:1 / koyu modda #6c3f75 1.69:1
        fuchsia: 'light-dark({fuchsia.200}, color-mix(in srgb, {fuchsia.400}, transparent 71%))',
        // lime edge — #d9f99d 1.13:1 light / composites to #485f24 1.70:1 dark
        // lime kenarı — açık modda #d9f99d 1.13:1 / koyu modda #485f24 1.70:1
        lime: 'light-dark({lime.200}, color-mix(in srgb, {lime.400}, transparent 78%))',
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
     * A card's only separation from the page is a drop shadow, and a drop shadow is black — so in
     * dark mode a card has no edge at all. Measured on /products: page `{surface.950}` #09090b
     * against card `{content.background}` #18181b is 1.13:1, a fill difference the eye does not
     * resolve, and Aura's `rgba(0,0,0,0.1)` shadow over a near-black ground is nothing. The panel
     * simply ended where the page began.
     *
     * The fix has to ride the shadow, because `.p-card` declares no `border` property at all
     * (`@primeuix/styles/card` — only background, colour, radius and box-shadow), so a
     * `borderColor` token would reach nothing. The first of the three shadows below is a 1px spread
     * at zero blur and zero offset: a hairline ring outside the border-box, following the radius,
     * costing no layout. It takes `{content.border.color}`, so a card's edge is the same tone as
     * every `border-surface` divider in the app and follows the scheme on its own. Aura's own two
     * shadows are kept verbatim behind it — they still do the lifting in light mode, where the ring
     * alone reads flat.
     *
     * Two screens had already hand-rolled a `border-2` to get out of this; both now opt out of the
     * ring with `shadow-none` rather than double up. That class wins because the layer order the app
     * ends up with is `theme, base, primeng, properties, primeicons, components, utilities` — a
     * Tailwind utility outranks a PrimeNG component rule.
     *
     * Bir kartı sayfadan ayıran tek şey gölgesi, gölge de siyah — yani koyu modda kartın hiç kenarı
     * yok. /products üzerinde ölçüldü: sayfa `{surface.950}` #09090b ile kart
     * `{content.background}` #18181b arasında 1.13:1 var; bu, gözün ayırt edemediği bir fark ve
     * Aura'nın `rgba(0,0,0,0.1)` gölgesi siyaha yakın bir zeminde hiçbir şey yapmıyor. Panel,
     * sayfanın başladığı yerde bitiyordu.
     *
     * Çözümün gölgeye binmesi gerekiyor, çünkü `.p-card` hiç `border` özelliği tanımlamıyor
     * (`@primeuix/styles/card` — yalnızca arka plan, renk, yarıçap ve box-shadow); dolayısıyla bir
     * `borderColor` token'ı hiçbir yere ulaşmaz. Aşağıdaki üç gölgeden ilki, bulanıklığı ve kaydırması
     * sıfır olan 1px'lik bir yayılma: kutunun dışında, yarıçapı takip eden ve yerleşime hiçbir maliyeti
     * olmayan saç teli kalınlığında bir çerçeve. `{content.border.color}` alıyor; böylece bir kartın
     * kenarı uygulamadaki her `border-surface` ayracıyla aynı tonda oluyor ve şemayı kendi başına
     * takip ediyor. Aura'nın kendi iki gölgesi arkasında olduğu gibi korunuyor — açık modda kaldırma
     * işini hâlâ onlar yapıyor, orada çerçeve tek başına düz duruyor.
     *
     * İki ekran bu durumdan kurtulmak için kendi `border-2`'sini elle yazmıştı; ikisi de artık
     * üst üste binmek yerine `shadow-none` ile çerçevenin dışında kalıyor. O sınıfın kazanmasının
     * nedeni, uygulamada oluşan katman sırası: `theme, base, primeng, properties, primeicons,
     * components, utilities` — bir Tailwind utility'si PrimeNG bileşen kuralını geçiyor.
     */
    card: {
      root: {
        shadow:
          '0 0 0 1px {content.border.color}, 0 1px 3px 0 rgba(0, 0, 0, 0.1), 0 1px 2px -1px rgba(0, 0, 0, 0.1)',
      },
    },

    /*
     * A table's column headings are the table's own voice, not its rows': a tone of their own.
     * Aura sets them in `{content.color}` — the rows' own white at 600 weight — so in a list whose
     * first column is bold names the heading row read as one more row ("kolon yazısının rengi başka
     * olsun, satırlardan ayrılsın"). Muted grey was tried and was still the family of the rows' own
     * secondary text; the brand amber at full strength is also the colour of every link and number a
     * row carries, so the headings and the things to press were one yellow; and steel blue, the one
     * hue no row draws in, was tried on the real screen and looked foreign beside the brand's gold.
     *
     * So the brand's own family, but muted: the link amber (`primary.400`) taken 28% of the way to
     * neutral grey on the dark surface (#fbbf24 → #cca033, 7.3:1 on the page), a deep bronze
     * (`primary.800`) on the light. Every step of the ramp itself was tried on the real screen and
     * missed: `primary.200` read washed out, `primary.300` sits on the link's own yellow, `primary.500`
     * is the old orange again, `primary.600` turns brown. A muted gold is none of those — darker than
     * the pale one, and not the bright yellow a link is — so it reads as the brand and still as
     * another kind of line. Only `color`: the column being sorted keeps `selectedColor`, so the one
     * heading that is acting on the rows stays in the body's colour.
     */
    datatable: {
      headerCell: {
        color: 'light-dark({primary.800}, color-mix(in srgb, {primary.400} 72%, {surface.600}))',
      },
    },

    /*
     * The nav panel, one step up from Aura: an 18px glyph over a 15px label, so a row is found by
     * its icon instead of read word by word. A phone gets the same row.
     *
     * The `css` line is here because `menuButton.icon.size` reaches nothing on its own — PrimeNG
     * spends it on `.p-sidebar-menu-button svg`, and our icons are PrimeIcons `<i class="pi">` font
     * glyphs. Routing the glyph back through the token is what keeps it the single knob.
     */
    sidebar: {
      menuButton: { icon: { size: '1.125rem' } },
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
