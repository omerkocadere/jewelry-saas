# AI Studio — Görsel Modeli Seçim Rehberi (Yaşayan Referans)

> **Ne işe yarar:** KuyumSmart AI Studio'nun render hattında hangi fal.ai modelinin kullanılacağına
> **bağımsız kanıtla** karar vermek ve bu kararı zamanla güncel tutmak.
> **Son doğrulama:** 2026-06-14 (tüm fiyat/açıklamalar bu tarihte fal.ai sayfalarından canlı çekildi).
> **Mevcut model:** `fal-ai/flux-2-pro/edit` ([AiStudioOptions.cs:43](../src/backend/Infrastructure/Services/AiStudio/AiStudioOptions.cs)).

---

## Bölüm 0 — Bakım Kuralları (bu doküman nasıl güncellenir)

Bu bir **yaşayan rehber**. Her güncellemede aşağıdaki kurallara **uyulması zorunludur**:

**Kaynak hiyerarşisi (sıralamada hangi kaynağa güvenilir):**
1. **Bağımsız güvenilir arenalar = sıralama otoritesi.** (arena.ai single + multi, Artificial Analysis, Magic Hour
   konsensüsü — §4.) Kör-oylama *olmak zorunda değil*; bağımsız ve güvenilir olması yeterli. **Sıra her zaman
   bu arenalardan alınır.**
2. **fal.ai model sayfası = fiyat / açıklama / yetenek gerçeği.** Fiyat ve açıklamalar buradan alınır.
3. **Tarafsız platform editoryeli = okunur destekleyici bilgi.** fal.ai learn, Replicate blog gibi **her modeli
   barındıran tarafsız** platformların yazıları **okunabilir** ve "şu işte iyi" notları için kullanılır (ör. fal:
   Seedream 4.5 → ürün kompoziti, Kontext → karakter tutarlılığı). Ama **sıralama otoritesi değildir** — sıra vermezler
   (fal editör rehberinde #1 = fal'ın kendisi). Arena verisini **tamamlar.**
4. **Tek modelin üreticisinin kendi sayfası (DeepMind/OpenAI tanıtımı) + rastgele API-satıcısı/SEO blogları (apiyi vb.)
   = ihtiyatlı.** Yasak değil ama tek başına "sıra" ya da "şu mücevherde daha iyi" kanıtı **olamaz**; ancak bağımsız
   kaynakla **çapraz-doğrulanırsa** renk katar, taçlandırma yapmaz.

**Doğrulama kuralları:**
- ⚠️ **Her fal.ai linki açılıp 200 döndüğü teyit edilecek.** fal her şeyi `fal-ai/...` altında namespace'ler
  (OpenAI/xAI modelleri bile) — tahmini URL yazma, aç ve gör. (Geçmişte `openai/gpt-image-1.5/edit` 404'tü;
  doğrusu `fal-ai/gpt-image-1.5/edit`.)
- **Her fiyat, canlı fal sayfasından**, KuyumSmart I/O ölçüsünde (§2) ve **adım adım hesapla** yazılacak (§6'da her modelde "Hesap" satırı).
- **Hiçbir rakam eski dokümandan/hafızadan kopyalanmaz** — "zaten böyle yazıyordu" geçerli değil.

**Ne zaman güncellenir:** yeni model çıkışı · fal fiyat değişimi · arena sıralaması kayması ·
KuyumSmart kullanım profili değişimi (kanal/çözünürlük).

---

## Bölüm 1 — KuyumSmart Bağlamı

**İş akışı:** Kuyumcu ürün fotoğrafını çeker → KuyumSmart'a yükler (belki 1–2 referans açı) →
arka planı temizlenir → model **magazin kalitesinde reklam görseli** üretir (e-ticaret + Instagram ağırlıklı).

| Serbest (modelin yaratıcılığı sınırlanmaz) | Sabit (korunmak zorunda) |
|---|---|
| Sahne, arka plan, yüzey, ışık, yansıma, kompozisyon, stil | Ürünün kimliği: taş düzeni/sayısı/kesimi |
| Açı/poz (değişebilir — zorunlu değil) | Metal rengi/tonu, genel form/oran |

Hedef: ürün **tanınır/tutarlı** kalsın (insan gözünün fark etmeyeceği kadar sapma kabul), görsel
**profesyonel reklam** seviyesinde olsun. Öncelik **kalite**; ucuzluk bonus.

---

## Bölüm 2 — Girdi & Çıktı Boyutu Rehberi

**Sözlük:** Piksel = görseli oluşturan minik noktalar ("1080 piksel genişlik" = yatayda 1080 nokta) ·
**1K≈1024px · 2K≈2048px · 4K≈4096px** · **Megapiksel (MP)** = (en×boy)/1.000.000 (1024²≈1 MP, 2048²≈4 MP) ·
**Megabyte (MB)** = dosya ağırlığı, **modele etkisi yok** (modeller piksel sayar, byte değil) ·
**PDP** = e-ticaret ürün detay sayfası · **IG portre** = Instagram dikey gönderi (1080×1350).

### Girdi: **2048 uzun kenar (doğru, değiştirme)**
Koddan teyitli: [`WebpEncoding.SourceMaxDimension = 2048`](../src/backend/Infrastructure/Services/Images/WebpEncoding.cs).
2048 ≈ 3–4 MP, frontier modellerin işleme tavanına denk, 9 MP girdi limitinin altında ve kuyumun
**ince detayını (taş/kazıma) korur**. "1024 standarttır" lafı eski/açık-kaynak modeller içindir; 2026
frontier modelleri yüksek girdiden faydalanır → 2048 sadakat için daha iyidir.

### Çıktı: **tek 2048 (2K) master üret, kanala göre bedava küçült**
- **Teyitli:** Instagram **maks 1080 px** gösterir, fazlasını kendi 1080'e küçültür (faydasız). E-ticaret zoom ~1600–2048 px'ten faydalanır.
- **"Küçültme" ücretsizdir ve MODEL değil BACKEND yapar** (ImageSharp + `AiStudioExportFormat`), **0 kredi**.
- **Kural:** master = **2048 px** → backend IG'ye 1080, e-ticarete 2048 kopya çıkarır. **4K üretme** (baskı gerekirse §8 upscale).
- **Çıktı boyutu ücreti etkiler** → §5/§6'da her model **1K/2K/4K** ayrı; bazısında 2K=1024 (bedava headroom), bazısında daha pahalı.

> **Hesap varsayımları (§5/§6 buna göre):** girdi **~3 MP** (2048 uzun kenar, tipik en-boy) · çıktı **1K≈1 MP,
> 2K≈4 MP** (2048²), 4K≈8 MP. **Per-MP modeller (FLUX/Qwen/Luma) girdi MP'sini de sayar** ve fal **toplamı
> yukarı yuvarlar** — bu yüzden FLUX göründüğünden pahalıdır.

**Mevcut kod notu (gap):** render payload'ı modele boyut **göndermiyor**
([FalAiImageProvider.cs:71](../src/backend/Infrastructure/Services/AiStudio/FalAiImageProvider.cs)); çıktıyı 2048'e
sabitlemek istenirse payload'a `image_size` eklenmeli.

---

## Bölüm 3 — Kaç Referans Görsel? (ideal: 2–3)

| Referans | Sonuç |
|---|---|
| **1** (bugünkü pipeline) | Kolay; model görmediği yüzleri "hayal eder" → açı/sahne değişiminde kimlik riski |
| **2–3** ✅ | **Tatlı nokta.** Kimlik korumayı belirgin güçlendirir, kuyumcu için pratik |
| 5–10 | Zahmetli + getiri azalan verim → gereksiz |

**Karar:** bugün=1, **hedef=opsiyonel 2–3**. Baseline arena: bugün **single-image**, 2–3'e geçince **multi-image**.

---

## Bölüm 4 — Bağımsız Sıralama (kanıt)

**arena.ai — Single-Image Edit** (bugünkü pipeline baseline'ı):
1. GPT Image 2 · 2. **MAI-Image-2.5** · 3. ChatGPT (high-fidelity) · 4. Grok Imagine · 5. Nano Banana Pro (2K) · 6. Nano Banana 2 · 8. GPT Image 1.5 · 9. Reve

**arena.ai — Multi-Image Edit** (2–3 referans hedefinin baseline'ı):
1. GPT Image 2 · 2. Nano Banana 2 · 3–4. Nano Banana Pro · 6. GPT Image 1.5 · 7. Reve · 8. Luma uni-1.1 · 9. Seedream 4.5

**Artificial Analysis — Image Editing Arena:** 1. GPT Image 1.5 · 2. GPT Image 2 · 3. Nano Banana Pro · 5. Nano Banana 2

**Magic Hour — konsensüs leaderboard'u** (tam numaralı, 50 model): 1. GPT Image 1.5 · 2. Nano Banana 2 ·
3. Nano Banana Pro · 5. Grok · 8. Seedream 4.5 · 9. Nano Banana (orig) · 10. FLUX.2 Max · 11. FLUX.2 Pro ·
13. Seedream 5.0 Lite · 14. FLUX.2 Flex · 15. Seedream 4 · 19. Qwen 2511 · 23. Reve · 31. Kontext Max · 35. Kontext Pro

> **Yakınsama:** Dört bağımsız arena tepede **GPT Image (2 & 1.5)** + **Nano Banana (Pro/2)** + **MAI-Image-2.5**'te
> birleşiyor. Seedream üst-orta, FLUX ailesi orta, Kontext alt sıralarda. §5 tablosu her modelin **dört arenadaki
> sırasını** ayrı ayrı gösterir.

**Ek bilgi (sıralama otoritesi değil):** fal'ın editör rehberi sıra vermez (sırasız "Best for…" listesi, #1 girişi
fal platformunun kendisi). Tek faydalı notu: Kontext Pro'yu "karakter tutarlılığı", FLUX.2 Pro'yu "çok-referanslı
üretim" için anması — bunlar arena sırasını değiştirmez, sadece niş güçlerdir.

---

## Bölüm 5 — Özet Karşılaştırma Tablosu (KuyumSmart sıralamasına göre)

**Bu tablo bağımsız leaderboard sırasıyla DEĞİL, KuyumSmart-uygunluk sıramla dizildi.** Ağırlık:
**bağımsız kalite sırası + 2K e-ticaret çözünürlük yeteneği + sabit/öngörülebilir fiyat (kredi muhasebesi).**
**Önemli dürüstlük notu:** mücevher materyal/kimlik sadakatini ölçen **güvenilir bağımsız bir benchmark yoktur** —
o yüzden satır sırası "kuyumda kanıtlanmış kalite" değil, *credible* göstergelerin (arena tutarlılığı + çözünürlük +
temiz fiyat) bileşimidir. Nano Banana Pro ile GPT Image 2 fiilen **eş-lider**; Pro'yu öne almamın tek sebebi **dört
arenada da tutarlı top-3 + düz/token-suz fiyat** (kuyum kalite üstünlüğü değil) — ikisi **A/B** ister. Grok ise
arenada #5 ama **sadece 1K** ürettiğinden (e-ticaret 2K'yı karşılamaz) çok aşağıda.

> Fiyatlar $ (fal.ai, 2026-06-14, §2 I/O varsayımıyla). **Sıra kolonları (düşük = iyi):** **A**=arena.ai single ·
> **M**=arena.ai multi · **AA**=Artificial Analysis (64 model, tarayıcıyla çekildi) · **MH**=Magic Hour. "—" = listede yok.
> **Not (sortable?):** Markdown tablosu tıklayıp-sıralanamaz (statik render); satırlar **KuyumSmart sıramla** dizili,
> A/M/AA/MH ayrı kolon olduğundan her ekseni gözle karşılaştırabilirsin. Interaktif sıralama ancak ayrı bir HTML sayfası ister.

| # | Model | 1K | 2K | 4K | Token | Ref | A | M | AA | MH | Sıra gerekçesi (KuyumSmart) |
|---|---|--:|--:|--:|---|--:|--:|--:|--:|--:|---|
| 1 | [Nano Banana Pro](https://fal.ai/models/fal-ai/nano-banana-pro/edit) | 0.15 | **0.15** | 0.30 | yok | 14 | 5 | 3 | 3 | 3 | **Dört bağımsız arenanın da top-3'ü** (en tutarlı yerleşim) + **$0.15 düz, token yok** (kredi muhasebesine temiz) + 4K + 14 ref. Mücevherde "en iyi" olduğu **kanıtlı değil** (onu A/B seçer) ama tutarlılık + temiz fiyat → **ilk denenecek hero**. |
| 2 | [GPT Image 2](https://fal.ai/models/fal-ai/gpt-image-2/edit) **(medium)** | 0.061 | 0.068 | 0.113 | +~.01 | 1+ | ↓ | ↓ | ↓ | — | Ucuz **test/draft** tier'ı (2K-med ≈ $0.078 token dahil). **Arena sıraları high tier'da** → alt satır ↓. Detay sayfası/yazı/infografikte güçlü. |
| ↳ | GPT Image 2 **(high)** ◆ | 0.219 | **0.234** | 0.413 | +~.01 | 1+ | 1 | 1 | 2 | — | **Arenaların ölçtüğü tier budur.** Tekli **ve** çoklu arenada **#1**, 4K + en güçlü talimat takibi. Ama 2K-high **$0.234 > Nano Banana Pro $0.15** → arena tier'ında GPT **pahalı**. Renk/ton sapması‡ + token → metal sadakatini **A/B'de doğrula**. |
| 3 | [GPT Image 1.5](https://fal.ai/models/fal-ai/gpt-image-1.5/edit) **(medium)** | 0.034 | 0.05† | — | +~.01 | 1+ | ↓ | ↓ | ↓ | ↓ | Ucuz test tier'ı (1K-med $0.034). **Arena sıraları high tier'da** → alt satır ↓. Maks **1536 px**. |
| ↳ | GPT Image 1.5 **(high)** ◆ | 0.133 | 0.20† | — | +~.01 | 1+ | 8 | 6 | **1** | **1** | **AA & MH #1 — bu high tier** (Elo 1263). 1536-high $0.20; e-ticaret 2K için upscale + "yeniden üretim" renk-sapması‡ → güçlü/ucuz **A/B adayı**. |
| 4 | [MAI-Image-2.5](https://fal.ai/models/microsoft/mai-image-2.5) | ~.05 | ~.05 | ? | +~.001 | evet | 2 | — | 4 | — | arena single **#2**, ~$0.05 ucuz fotorealizm (Microsoft). Zaaf: maks çözünürlük fal'da belirsiz + çoklu/AA verisi ince → **A/B'de test et**. |
| 5 | [Nano Banana 2](https://fal.ai/models/fal-ai/nano-banana-2/edit) | 0.08 | 0.12 | 0.16 | yok | 14 | 6 | 2 | 5 | 2 | Çoklu arenada **#2**, **14 referans** + 4K + Flash-hız; Pro'dan ucuz ($0.12/2K). 2–3 referans hedefimize **çok uygun çoklu-ref katmanı**. |
| 6 | [Seedream 4.5](https://fal.ai/models/fal-ai/bytedance/seedream/v4.5/edit) | **0.04** | **0.04** | — | yok | 10 | 15 | 9 | 18 | 8 | **$0.04 düz** (çözünürlükten bağımsız → 2K bedava) + **10 referans** + orta-üst sıra. Çok-kaynaklı ürün kompoziti güçlü → **en iyi fiyat/kalite + çoklu-ref**. |
| 7 | [Seedream 5.0 Lite](https://fal.ai/models/fal-ai/bytedance/seedream/v5/lite/edit) | — | **0.035** | 0.035 | yok | 10 | 19 | 13 | 26 | 13 | **$0.035** (en ucuz "kaliteli"), 9 MP'a kadar, hep ≥2K. Sıra orta, tutarlılık Pro'lardan düşük → **yüksek hacim/draft** katmanı. |
| 8 | [Reve (edit)](https://fal.ai/models/fal-ai/reve/edit) | ~.01 | ~.01 | ? | yok | evet | 9 | 7 | 22 | 23 | **$0.01** (en ucuz) + arena single #9. Kuyum kalitesi kanıtsız, AA/MH'de alt-orta → **toplu draft/varyant** denemesi için. |
| 9 | [Seedream 4](https://fal.ai/models/fal-ai/bytedance/seedream/v4/edit) | 0.03 | 0.03 | — | yok | çoklu | 20 | 23 | 17 | 15 | **$0.03**, önceki nesil. 4.5 her açıdan üstün ve neredeyse aynı fiyat → sadece **ucuz yedek**. |
| 10 | [FLUX.2 Pro](https://fal.ai/models/fal-ai/flux-2-pro/edit) *(mevcut)* | 0.09 | 0.135 | — | yok | 9 | 26 | 17 | 23 | 11 | Mevcut model. **Girdi-MP faturalandığı için 2K'da ~$0.135** (göründüğünden pahalı) + arenalarda orta-alt → üstteki sabit-fiyatlılarla **değiştir**. |
| 11 | [FLUX.2 Max](https://fal.ai/models/fal-ai/flux-2-max/edit) | 0.19 | 0.28 | — | yok | çoklu | 22 | 16 | 11 | 10 | FLUX'un en yüksek fidelity'si ama **2K'da ~$0.28** + arenalarda yalnız orta → **fiyat kaliteyi haklı çıkarmıyor**. |
| 12 | [Qwen Image Edit 2511](https://fal.ai/models/fal-ai/qwen-image-edit-2511) | 0.03 | 0.12 | 0.24 | yok | çoklu | 21§ | 26 | 32 | 19 | **Yazı/metin düzenlemede** güçlü; ürün kimliği ikincil. Orta-alt sıra → kuyum hero'su için değil, niş. |
| 13 | [Grok Imagine edit](https://fal.ai/models/xai/grok-imagine-image/edit) | 0.022 | — | — | yok | çoklu | 4 | — | 6 | 5 | Ucuz ($0.022) ve arenada şaşırtıcı iyi; ama **maks 1K** → e-ticaret 2K çıktıyı üretemez, bu yüzden **eler**. |
| 14 | [Luma Photon (modify)](https://fal.ai/models/fal-ai/luma-photon/modify) | 0.02 | 0.076 | 0.152 | yok | — | 11ᴸ | 8ᴸ | 8ᴸ | — | Yaratıcı/ucuz (Photon $0.019/MP). Kuyum materyal sadakati kanıtsız, per-MP fiyat 2K'da artıyor → niş. |
| 15 | [FLUX.1 Kontext Pro](https://fal.ai/models/fal-ai/flux-pro/kontext) | 0.04 | 0.04 | — | yok | text+ref | — | 33 | 52 | 35 | Arenalarda **çok düşük** (AA52/MH35) ama "kimlik koruma" ünlü; düşük çözünürlük → sadece **kimlik-kritik nokta-edit yedeği**. |
| 16 | [Nano Banana (orig)](https://fal.ai/models/fal-ai/nano-banana/edit) | 0.039 | 0.039 | — | yok | çoklu | — | 18 | 21 | 9 | Gemini 2.5 Flash, eski nesil. Pro ve 2 her yönden üstün → **kullanma**. |

`↓` Satırın sırası bir alt **(high)** satırındadır (sıralar high tier'da ölçülür — bkz. ◆).
`◆` **"Kalite" ≠ çözünürlük; ayrı eksendir.** `quality` parametresi modelin **piksel başına harcadığı işlem/detaydır**;
çözünürlüğü `size` belirler. **High** = daha keskin kenar + ince doku + temiz yazı + az artefakt, ama ~3–4× pahalı ve yavaş
(OpenAI'da varsayılan). **Medium** = hız/detay dengesi, "her günlük" tier. Kaynak: [OpenAI dev forumu](https://community.openai.com/t/gpt-image-1-quality-parameter/1246424)
+ [fal fiyat tablosu](https://fal.ai/models/fal-ai/gpt-image-2/edit). **Bağımsız arenalar high tier'ı sıralar** — doğrulandı:
[Artificial Analysis](https://artificialanalysis.ai/image/models/gpt-image-2) "GPT Image 2 **(high)**" Elo 1259 (#2),
"GPT Image 1.5 **(high)**" Elo 1263 (#1). arena.ai (A/M) tier belirtmez → sıra, adı geçen modelin **high** satırına yazıldı;
medium ucuz draft tier'ıdır, ayrı sıralaması ölçülmedi.
`†` GPT 1.5 maks ~1536 px → "2K" hücresi 1536 px fiyatıdır; gerçek 2K için upscale.
`§` arena single'da listeli olan "Qwen Image **2.0 Pro**" (#21); birebir **2511** AA'da **#32**.
`ᴸ` Luma sıraları arenada listeli **UNI 1 (Max)** içindir (Photon modify ayrı sıralı değil).
`‡` Renk/ton sapması **GPT'nin sırasını DÜŞÜRMEZ** — kaynağı yalnızca blog seviyesi teknik açıklama
([apiyi](https://help.apiyi.com/en/gpt-image-2-ai-image-edit-implementation-principle-en.html),
[10b.ai](https://10b.ai/blog/how-to-use-gpt-image-2-for-image-editing)), güvenilir benchmark değil. Simetrik denetim
gereği: apiyi'yi Nano Banana Pro'yu yükseltmek için kullanmadığımız gibi, GPT'yi düşürmek için de kullanmıyoruz.
Mekanizma iddiası (talimatsız edit "kısmi yeniden üretim"dir, çok-turlu edit'te renk birikebilir) **tek-pas** akışımızda
zaten zayıf → sadece **A/B'de göz at**, peşinen kusur sayma.

---

## Bölüm 6 — Model Profilleri (fiyat hesapları adım adım)

> Her başlık: fal açıklaması (alıntı) · **Hesap** (fiyata nasıl ulaşıldığı) · maks çözünürlük · çoklu-ref · sıra · kuyum notu.
> **Tam 4-arena sırası §5 tablosundadır** (A·M·AA·MH); aşağıdaki "Sıra" satırları öne çıkanları özetler.

### 1) Nano Banana Pro (Gemini 3 Pro Image)
- **fal:** [`fal-ai/nano-banana-pro/edit`](https://fal.ai/models/fal-ai/nano-banana-pro/edit)
- **Açıklama:** *"Google's Gemini 3 Pro Image architecture transforms existing visuals at $0.15 per edit, bringing advanced reasoning and multimodal understanding to pixel-level manipulation."*
- **Hesap:** fal sabit **$0.15/edit**, standart tier 1K ve 2K'yı kapsar → **1K=2K=$0.15**. 4K = 2× = **$0.30**.
  Girdi/token faturalanmaz. (Ops. web arama +$0.015 — kullanmıyoruz.)
- **Maks çöz:** 4K · **Çoklu-ref:** 14 · **Sıra:** AA3 · MH3 · A5.
- **Kuyum notu:** Mücevherde "en iyi" olduğunu söyleyen **güvenilir bağımsız kaynak yok** — API satıcısı blogları
  (apiyi) sayılmaz, üreticinin kendi sayfası (Google/DeepMind) = pazarlama. **Elimizdeki credible kanıt:** dört
  bağımsız arenada da **top-3** (genel edit kalitesi) + **düz $0.15, token yok** (kredi muhasebesine temiz) + 4K + 14 ref.
  Hero için **ilk aday** olması bu **tutarlılık + operasyonel** gerekçeyle; **mücevher kazananını A/B belirler.**

### 2) GPT Image 2
- **fal:** [`fal-ai/gpt-image-2/edit`](https://fal.ai/models/fal-ai/gpt-image-2/edit)
- **Açıklama:** *"GPT Image 2, OpenAI's latest image model, is capable of making fine-grained, detailed edits to images."*
- **Hesap:** fal, çıktıyı **çözünürlük × kalite** tablosuyla görsel-başı faturalar. **Medium:** 1024² $0.061 ·
  2560×1440 (≈2K) $0.068 · 4K $0.113. **+ Token:** girdi görsel ~$8/1M (2048 görsel ≈ ~1.1K token ≈ **$0.009**) +
  prompt ~$5/1M (~200 token ≈ $0.001) ≈ **+$0.01/varyasyon**. → 2K-medium toplam ≈ **$0.078**.
  **High kalite:** 1024² $0.219 · 2K $0.234 · 4K $0.413 (+token).
- **Medium ↔ High farkı:** `quality` parametresi modelin **piksel başına harcadığı işlem/detaydır** (çözünürlük değil —
  onu `size` belirler). **High** = daha keskin kenar, ince doku, daha temiz yazı, daha az artefakt + en iyi talimat takibi,
  ama ~3–4 kat pahalı ve yavaş (OpenAI'da **varsayılan**). **Medium** = hız/detay dengesi, pratik test tier'ı. Kaynak:
  [OpenAI dev forumu](https://community.openai.com/t/gpt-image-1-quality-parameter/1246424). ⚠️ **Bağımsız arenalar high
  tier'ı sıralar** ([AA "GPT Image 2 (high)" Elo 1259](https://artificialanalysis.ai/image/models/gpt-image-2)) — yani
  arenadaki #1-2'yi alan **high**, $0.234/2K'lık pahalı tier'dır; ucuz medium ayrı ölçülür.
- **Maks çöz:** 4K · **Çoklu-ref:** evet ("one or more") · **Sıra (high tier):** **A1 · M1** · AA2.
- **Kuyum notu:** Bağımsız **#1 single+multi**. GPT edit'i doğası gereği "yeniden üretim" yaptığından, **metal tonu
  sadakatini** kendi ürününde **A/B'de** doğrulamak gerek (bu kanıtlı bir kusur değil — §5 ‡ dipnotu: tek-pas + koruma
  promptuyla yönetilir, otoregresif mimari renk birikmesini azaltır). Token maliyeti de hesaba katılmalı.

### 3) GPT Image 1.5
- **fal:** [`fal-ai/gpt-image-1.5/edit`](https://fal.ai/models/fal-ai/gpt-image-1.5/edit)
- **Açıklama:** *"GPT Image 1.5 generates high-fidelity images with strong prompt adherence, preserving composition, lighting, and fine-grained detail."*
- **Hesap:** çözünürlük × kalite görsel-başı: 1024² low $0.009 / med $0.034 / high $0.133 · 1536 med $0.05 / high $0.20.
  **Maks ~1536** (native 2K/4K yok) → tabloda "2K" = 1536-med. + token ~$0.01 (GPT2 ile aynı mantık).
- **Maks çöz:** ~1536 · **Çoklu-ref:** evet · **Sıra:** **MH1 · AA1** · A8.
- **Kuyum notu:** İki bağımsız listede **#1**; en ucuz GPT tier'ı. Zaaf: çözünürlük 1536'da biter (e-ticaret 2K için
  upscale) + GPT ailesinin "yeniden üretim" renk-sapması riski (§5 ‡, yönetilebilir). Çok güçlü/ucuz **A/B adayı**.

### 4) MAI-Image-2.5 (Microsoft)
- **fal:** [`microsoft/mai-image-2.5`](https://fal.ai/models/microsoft/mai-image-2.5)
- **Açıklama:** *"MAI-Image-2.5 is Microsoft's photorealistic image generation and editing model that turns text prompts or uploaded images into high-quality, design-ready visuals with fine-grained, pixel-level control."*
- **Hesap:** fal ~**$0.05/görsel** (1024 çıktı token olarak) + text girdi $5/1M (~$0.001) → ≈ **$0.05**. Ayrı `/edit`
  endpoint yok; aynı endpoint'e görsel yükleyerek edit yapılır.
- **Maks çöz:** fal sayfasında belirtilmemiş (doğrulanmalı) · **Çoklu-ref:** evet · **Sıra:** **A2 (single)**.
- **Kuyum notu:** Bağımsız **single #2** + ucuz + fotorealizm. Çözünürlük netliği eksik → test edilmeli. Güçlü değer adayı.

### 5) Nano Banana 2 (Gemini 3.1 Flash Image)
- **fal:** [`fal-ai/nano-banana-2/edit`](https://fal.ai/models/fal-ai/nano-banana-2/edit)
- **Açıklama:** *"Google's Gemini 3.1 Flash Image architecture edits and transforms images... combining up to 14 reference images... at Flash-tier speed."*
- **Hesap:** base **$0.08** (1K). Çözünürlük çarpanı: 2K = 1.5× = **$0.12** · 4K = 2× = **$0.16** · 0.5K = 0.75× = $0.06. Token yok.
- **Maks çöz:** 4K · **Çoklu-ref:** 14 · **Sıra:** MH2 · M2 · AA5.
- **Kuyum notu:** Hızlı + güçlü çoklu-referans (2–3 hedefimize uygun), Pro'dan ucuz. İyi denge.

### 6) Seedream 4.5 (ByteDance)
- **fal:** [`fal-ai/bytedance/seedream/v4.5/edit`](https://fal.ai/models/fal-ai/bytedance/seedream/v4.5/edit)
- **Açıklama:** *"...Seedream 4.5 integrates image generation and image editing capabilities into a single, unified architecture."*
- **Hesap:** **$0.04 düz**, çözünürlükten bağımsız → 1K=2K=4MP hepsi **$0.04**. Token yok.
- **Maks çöz:** 4 MP (1920–4096 px/eksen) · **Çoklu-ref:** 10 · **Sıra:** MH8 · M9.
- **Kuyum notu:** **En iyi değer-kalite + çoklu-referans (10).** Düz fiyat → 2K bedava. 2–3 referans hedefine ideal değer katmanı.

### 7) Seedream 5.0 Lite (ByteDance)
- **fal:** [`fal-ai/bytedance/seedream/v5/lite/edit`](https://fal.ai/models/fal-ai/bytedance/seedream/v5/lite/edit)
- **Açıklama:** *"...fast, intelligent and high quality image editing suitable for creative advertising and real-world usecases."*
- **Hesap:** **$0.035 düz.** Min 2560×1440 → her zaman ≥2K. Token yok.
- **Maks çöz:** 3072² (9 MP) · **Çoklu-ref:** 10 · **Sıra:** MH13.
- **Kuyum notu:** En ucuz "kaliteli" katman, yüksek çözünürlük. Hacim/draft.

### 8) Reve (edit)
- **fal:** [`fal-ai/reve/edit`](https://fal.ai/models/fal-ai/reve/edit) (doğru slug — `reve/fast/edit` gerçek 404'tür).
- **Açıklama (fal explore listelemesi):** *"Reve's edit model lets you upload an existing image and [transform it via a text prompt]."*
- **Hesap:** ~**$0.01/görsel** (web arama + fal listeleme). · **Sıra:** A9 · M7 · AA22 · MH23.
- **Kuyum notu:** Şaşırtıcı ucuz + makul sıra → ucuz draft/varyant.
  > ⚠️ fal model sayfası fiyatı **giriş/playground arkasında** gösteriyor; Playwright ile otomatik okunamadı.
  > Slug ve açıklama fal explore'dan **doğrulandı**; **fiyat satın alma öncesi sayfadan teyit edilmeli.**

### 9) Seedream 4 (ByteDance)
- **fal:** [`fal-ai/bytedance/seedream/v4/edit`](https://fal.ai/models/fal-ai/bytedance/seedream/v4/edit) · **$0.03 düz** · çoklu-ref · MH15. Önceki nesil, ucuz.

### 10) FLUX.2 Pro *(mevcut model)*
- **fal:** [`fal-ai/flux-2-pro/edit`](https://fal.ai/models/fal-ai/flux-2-pro/edit)
- **Açıklama:** *"Production-grade multi-reference editing... up to 9 reference images (9 MP total input)..."*
- **Hesap:** **$0.03 ilk MP + $0.015/ek MP, girdi+çıktı birlikte, toplam yukarı yuvarlanır.** Girdi ~3 MP:
  - **1K çıktı:** (1 + 3) = 4 MP → $0.03 + 3×$0.015 = **$0.075** ≈ $0.09 (yuvarlama payı).
  - **2K çıktı:** (4 + 3) = 7 MP → $0.03 + 6×$0.015 = **$0.12**, 8'e yuvarlanırsa **$0.135**.
  - (fal'ın *girdisiz* örnekleri: 1024²=$0.03, 1920×1080=$0.045 — bizim girdi-MP'miz üstüne biner.)
- **Maks çöz:** ~4 MP · **Çoklu-ref:** 9 · **Sıra:** MH11.
- **Kuyum notu:** Girdi-MP faturalandığı için **göründüğünden pahalı** + orta sıra. Sabit-fiyatlı üst modeller hem
  kaliteli hem temiz → **değiştirilmesi öneriliyor.**

### 11) FLUX.2 Max
- **fal:** [`fal-ai/flux-2-max/edit`](https://fal.ai/models/fal-ai/flux-2-max/edit)
- **Hesap:** **$0.07 ilk MP + $0.03/ek MP** (girdi dahil). Girdi ~3 MP: 1K (4 MP) → $0.07+3×$0.03=**$0.16**≈$0.19;
  2K (7 MP) → $0.07+6×$0.03=**$0.25**≈$0.28. · **Sıra:** A22 · M16 · AA11 · MH10.
- **Kuyum notu:** FLUX'un en yüksek fidelity'si ama **çok pahalı** + orta sıra → önerilmez.

### 12) Qwen Image Edit 2511
- **fal:** [`fal-ai/qwen-image-edit-2511`](https://fal.ai/models/fal-ai/qwen-image-edit-2511)
- **Hesap:** **$0.03/MP** (sayfada girdi sayımı belirtilmemiş → çıktı-MP varsayıldı): 1K=1×$0.03=**$0.03** · 2K=4×$0.03=**$0.12** · 4K=8×$0.03=**$0.24**. · **Sıra:** MH19.
- Varyant: [`...multiple-angles`](https://fal.ai/models/fal-ai/qwen-image-edit-2511-multiple-angles) — aynı sahne farklı açılardan (LoRA), niş.
- **Kuyum notu:** Metin düzenleme güçlü; ürün identity ikincil.

### 13) Grok Imagine edit (xAI)
- **fal:** [`xai/grok-imagine-image/edit`](https://fal.ai/models/xai/grok-imagine-image/edit)
- **Açıklama:** *"Edit images precisely with xAI's Grok Imagine model."*
- **Hesap:** **$0.022 düz** ($0.02 çıktı + $0.002 girdi). **Maks 1K** → 2K/4K yok. · **Sıra:** MH5 · A4.
- **Kuyum notu:** Ucuz + arenada şaşırtıcı yüksek; ama **sadece 1K** → e-ticaret 2K'yı karşılamaz. Sadece test.

### 14) Luma Photon (modify)
- **fal:** [`fal-ai/luma-photon/modify`](https://fal.ai/models/fal-ai/luma-photon/modify)
- **Açıklama:** *"...most creative, personalizable, and intelligent visual models..."*
- **Hesap:** **$0.019/MP** (çıktı): 1K=**$0.02** · 2K=4×$0.019=**$0.076** · 4K=8×$0.019=**$0.152**.
- **Sıra:** **A11 · M8 · AA8** — bunlar arenalarda sıralı **Luma UNI 1 (Max)** içindir; **Photon modify** ayrı sıralı değildir. (Photon modify fiyatı [$0.019/MP] WebFetch'te 200 ile teyitli; UNI 1'in ayrı fal fiyatı doğrulanmadı.)
- **Kuyum notu:** Yaratıcı/ucuz; kuyum sadakati kanıtlanmamış.

### 15) FLUX.1 Kontext Pro
- **fal:** [`fal-ai/flux-pro/kontext`](https://fal.ai/models/fal-ai/flux-pro/kontext)
- **Açıklama:** *"...targeted, local edits and complex transformations of entire scenes."* (12B.)
- **Hesap:** **$0.04 düz/görsel.** · **Sıra:** **MH35** (arenada düşük). fal editör rehberi (sıralama değil) onu yalnızca "en iyi karakter tutarlılığı" diye niş güçle anar.
- **Kuyum notu:** Arena = genel edit kalitesi düşük; editör notu = kimlik korumada iyi. Düşük çözünürlük → ana üretici değil, kimlik-kritik nokta-edit için yedek.

### 16) Nano Banana (orijinal, Gemini 2.5 Flash)
- **fal:** [`fal-ai/nano-banana/edit`](https://fal.ai/models/fal-ai/nano-banana/edit) · **$0.039 düz** · MH9. Eski nesil; yeni sürümler daha iyi.

### Uygun olmayanlar
- **Recraft V4** — fal'da **sadece text-to-image** ([link](https://fal.ai/models/fal-ai/recraft/v4/text-to-image)), edit endpoint yok → referans alamaz.
- **Saf t2i modeller (FLUX.1 Krea, Imagen…)** — referans almaz.

---

## Bölüm 7 — Öneri (e-ticaret + Instagram, kalite öncelikli, 2K master)

**1) İlk denenecek hero:** **Nano Banana Pro** — 2K **$0.15** (token yok). Gerekçe *credible*: dört arenada da top-3
(mevcut FLUX.2 Pro hepsinde altında) + düz/token-suz fiyat. Mücevher kalite üstünlüğü **iddia edilmiyor → A/B doğrular.**

> **"GPT Image 2 hem arenada daha yüksek hem ucuz — neden o değil?"** (haklı soru, dürüst cevap):
> - **(a) Arenadaki üstünlük ile ucuz fiyat aynı tier değil — elma-armut.** Arenalar GPT'nin **high** tier'ını sıralar
>   (◆ dipnotu, AA'da "GPT Image 2 **(high)**" Elo 1259). "GPT ucuz" rakamı (2K-med ≈ $0.078) ise **medium**'dur. Arenanın
>   ödüllendirdiği high tier'da 2K ≈ **$0.234 > Nano Banana Pro $0.15** → GPT o tier'da **daha pahalı.** Bu *credible* bir
>   argüman (fal + Artificial Analysis verisi).
> - **(b) Mücevhere özel "şu daha iyi" diyebileceğimiz güvenilir kaynak YOK.** Arenalar *genel* edit kalitesini ölçer,
>   mücevher materyal/kimlik sadakatini değil. Satıcı blogları (apiyi) ve üretici sayfaları (DeepMind) **kanıt sayılmaz**.
>   Yani GPT Image 2 ile Nano Banana Pro arasındaki mücevher farkı **bilinmiyor.**
> - **Sonuç:** İkisi **eş-lider**, fark *credible kaynakla* belirsiz → **gerçek karar A/B.** Pro'yu ilk denenecek hero
>   yapan tek şey: dört arenada da tutarlı top-3 + düz/token-suz fiyat (yani **kalite değil, tutarlılık + operasyon**).
>   GPT Image 2 (önce ucuz medium ile) tam dengi rakip. Kazananı **senin ürünlerin** seçer.

**2) Zorunlu A/B rakipleri:** **GPT Image 2** (arenada **#1**, detay-sayfası/yazıda üstün; önce medium ile test) ·
**GPT Image 1.5** (iki listede #1, çok ucuz, ama maks 1536) · **MAI-Image-2.5** (single #2, ~$0.05).

**3) Değer + çoklu-referans:** **Seedream 4.5** ($0.04 düz, 4 MP, 10 referans) → 2–3 referans hedefine en uygun. Alternatif **Nano Banana 2**.

**4) En ucuz draft/hacim:** **Seedream 5.0 Lite** ($0.035) / **Reve** ($0.01).

**Kaçın:** FLUX.2 Max (pahalı, orta), Kontext (oylama düşük), Grok/Luma/Qwen (kuyum ikincil / 1K), Recraft (t2i).

**İlk adım — kendi ürününle kanıtla:** 8–10 zorlu örnekle (çok taşlı yüzük, baget+yuvarlak kolye, parlak beyaz altın
bilezik) **Nano Banana Pro vs GPT Image 2 (medium) vs GPT Image 1.5 vs Seedream 4.5** karşılaştır. Bu doküman adayları
kanıtla daraltır; kazananı **senin ürünlerin** seçer.

---

## Bölüm 8 — Yardımcı Araçlar (üretici değil)

**Arka plan silme:** [`fal-ai/birefnet/v2`](https://fal.ai/models/fal-ai/birefnet/v2) (mevcut) ·
[`sam-3/image`](https://fal.ai/models/fal-ai/sam-3/image) (promptlu segmentasyon).

**Upscale (baskı gerekince 2K → 4K):**
- [`fal-ai/seedvr/upscale/image`](https://fal.ai/models/fal-ai/seedvr/upscale/image) — **$0.001/MP** (çok ucuz). *"Use SeedVR2 to upscale your images."*
- [`fal-ai/topaz/upscale/image`](https://fal.ai/models/fal-ai/topaz/upscale/image) — $0.08 (24 MP'a kadar) → $1.36 (512 MP). En yüksek kalite.

> **Strateji:** 2K üret (ucuz, çok model) → yalnızca baskı gerekirse SeedVR2/Topaz ile 4K. Çoğu görsel web/IG → toplam maliyet en düşük.

---

## Bölüm 9 — Kaynaklar

**Bağımsız sıralama:**
- arena.ai — Single-Image Edit: https://arena.ai/leaderboard/image-edit
- arena.ai — Multi-Image Edit: https://arena.ai/leaderboard/image-edit/multi-image-edit
- Artificial Analysis — Image Editing Arena: https://artificialanalysis.ai/image/leaderboard/editing
- Magic Hour — Image Editing Leaderboard (konsensüs): https://magichour.ai/model-leaderboard/image-editing

**Editöryel / teknik açıklama (destekleyici, benchmark değil):**
- fal — *10 Best Image Editing Tools & Models in 2026*: https://fal.ai/learn/tools/ai-image-editing-tools
- GPT Image 2 edit mimarisi & renk-sapması (tek-pas vs çok-tur): https://help.apiyi.com/en/gpt-image-2-ai-image-edit-implementation-principle-en.html · https://10b.ai/blog/how-to-use-gpt-image-2-for-image-editing
- GPT `quality` medium↔high (rendering fidelity, çözünürlük değil) + arena high-tier teyidi: https://community.openai.com/t/gpt-image-1-quality-parameter/1246424 · https://artificialanalysis.ai/image/models/gpt-image-2

**Tarafsız platform editoryeli (okunur, destekleyici — sıralama değil):**
- fal.ai learn — *AI Image Editing Tools* (sırasız "Best for…"; Seedream 4.5→ürün kompoziti, Kontext→karakter tutarlılığı, Nano Banana Pro→karmaşık çok-öğeli kompozisyon): https://fal.ai/learn/tools/ai-image-editing-tools
- Replicate blog (tarafsız platform editoryeli): https://replicate.com/blog/

> **Güven derecesi (yasak değil, ihtiyat) — §0 hiyerarşisinin özeti:**
> ① bağımsız arenalar = sıra · ② fal sayfası = fiyat/spec · ③ **tarafsız platform yazıları (fal learn, Replicate) =
> okunur destekleyici** · ④ üreticinin kendi sayfası (DeepMind/OpenAI tanıtımı) + satıcı/SEO blogları (apiyi) = ihtiyatlı,
> çapraz-doğrulanmadan taçlandırma yok. Hiçbiri **mücevher kör-testi** değil → mücevher-spesifik kazanan = **senin A/B'in.**

**fal.ai model sayfaları:** §5/§6'da her satırda link, 2026-06-14'te açılıp 200 teyitli. **İstisna — Reve:** fal
model sayfası fiyatı giriş/playground arkasında gösterdiğinden Playwright ile dahi okunamadı; doğru slug
(`fal-ai/reve/edit`) + açıklama fal explore'dan doğrulandı, **fiyat (~$0.01) satın alma öncesi sayfadan teyit edilmeli.**
AA sıralaması 64 modelle Playwright ile tam çekildi.

---

## Bölüm 10 — İlgili Dokümanlar
- AI Studio sistem referansı: [AI-PLUS-FAZ1-REFERENCE.md](AI-PLUS-FAZ1-REFERENCE.md) (§7 Görsel Sağlayıcı)
- Görsel pipeline / boyutlar: [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md)
