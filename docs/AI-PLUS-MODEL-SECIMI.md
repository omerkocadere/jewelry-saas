# AI Studio — Görsel Modeli Seçim Rehberi (Yaşayan Referans)

> **Amaç:** KuyumSmart AI Studio'nun render hattında **hangi fal.ai modelini** kullanacağımıza bağımsız kanıtla karar
> vermek ve bu kararı güncel tutmak.
> **Kapsam:** Yalnız **image editing** (görsel-girdili düzenleme) modelleri. Saf text-to-image (girdi görsel almayan)
> modeller kapsam dışı.
> **Mevcut model:** `fal-ai/flux-2-pro/edit` ([AiStudioOptions.cs:43](../src/backend/Infrastructure/Services/AiStudio/AiStudioOptions.cs)) — **değiştirilmesi öneriliyor** (§6).
> **Son doğrulama:** 2026-06-27 (fal.ai fiyatları + 3 arena tam tablosu Firecrawl ile canlı çekildi).

İçindekiler: **1** Bağlam & iki katman · **2** Nasıl üretiyoruz (teknik) · **3** Kuyum yaklaşımı & hata haritası ·
**4** Boyut & referans · **5** Sıralama + karşılaştırma tablosu · **6** Fiyat hesapları · **7** Öneri & A/B planı ·
**8** Yardımcı araçlar · **9** Ek (sözlük, kaynaklar, bakım).

---

## 1. Bağlam & İki Katman

**İş akışı:** Kuyumcu ürün fotoğrafını çeker → KuyumSmart'a yükler → arka planı silinir → model ürünü yeni bir
sahne/arka planla **reklam görseline** dönüştürür.

| Serbest (model değiştirebilir) | Sabit (korunmalı) |
|---|---|
| Sahne, arka plan, ışık, yansıma, kompozisyon, stil | Taş düzeni/sayısı/kesimi |
| Açı/poz (değişebilir) | Metal rengi/tonu, genel form/oran |

**İki katman — en önemli karar çerçevesi.** Tek bir model/sıralama ikisine birden uymuyor:

| | **Sosyal hacim** | **Dergi/vitrin (premium)** |
|---|---|---|
| Kanal | Instagram, Twitter, çoğu üretim | Dergi, baskı, e-ticaret zoom |
| Adet | Çok yüksek | Düşük (seçili hero ürünler) |
| Çözünürlük | **≤1080 px yeter** (IG zaten küçültür) | **2K+ şart** |
| Maliyet | Belirleyici | İkincil |
| Referans | 1 referans | (opsiyonel) 2–3 referans — §4 |

> **Dürüstlük notu (tüm doküman için geçerli):** Mücevher materyal/kimlik sadakatini ölçen **bağımsız bir benchmark
> yok.** Arena sıraları *genel* edit kalitesini ölçer. Bu yüzden bu doküman adayları daraltır; **kuyum kazananını
> kendi ürünlerinle yapacağın A/B seçer.**

---

## 2. Nasıl Üretiyoruz (Teknik — Bizim Mantığımız)

Bu, model seçimini ve kalite/risk dengesini belirleyen **temel gerçek.** Üç olası teknik var; biz hangisindeyiz:

| Teknik | Ürün pikselleri | Sahne yansıması ürüne işler mi? | Kimlik riski |
|---|---|---|---|
| **Compositing** (montaj) | %100 kilitli | Hayır → düz/yapay durur | Yok |
| **Inpainting** (maske) | Çoğunlukla kilitli | Çok az (kenarda) | Düşük |
| **Reference-guided edit** ← **bizim** | Yeniden render | **Evet** | **Orta** |

**KuyumSmart `reference-guided image-to-image edit` kullanıyor** ([FalAiImageProvider.cs](../src/backend/Infrastructure/Services/AiStudio/FalAiImageProvider.cs) + model-başına istek profilleri [FalEditModels.cs](../src/backend/Infrastructure/Services/AiStudio/FalEditModels.cs)):
arka planı silinmiş ürün **tek referans** olarak modele verilir + sahne prompt'u; model **tüm görseli (ürün dahil)
yeniden render eder.** Maske yok, katman yapıştırma yok.

İstek gövdesi **model-başına** kurulur (her fal modelinin şeması farklı; provider model-agnostik):

```
Nano Banana 2 → { prompt, image_urls:[cleanedProduct], num_images, aspect_ratio, resolution, seed, output_format, safety_tolerance }
MAI-Image-2.5 → { prompt, image_urls:[cleanedProduct], num_images, aspect_ratio, output_format }
```

**Bu, neden yansımanın güzel olduğunu açıklar:** ürün yeniden render edildiği için **sahnenin kırmızı parıltısını
üstüne alır** (Valentine preset örneği). Compositing yapsaydık ürün donar, o yansımayı alamazdı.

**Aynı madalyonun iki yüzü — kabul edilen denge:** Sana sahne-uyumlu yansımayı veren mekanizma (*ürünü yeniden render
etme*), **aynı zamanda kimlik kaymasının da (taş sayısı/form) kaynağı.** Yansıma değişebiliyorsa taş düzeni de
değişebilir. Hedef: ürünü tam kilitlemek **değil** (o güzelliği öldürür), **orta noktayı** tutturmak — yansıma
sahneye uysun ama taş/form kaymasın.

**Orta noktayı tutturma kaldıraçları:**
1. **Prompt'a koruma cümlesi** — preset prompt'larına ekle: *"keep the exact stone count, cut, metal tone and shape;
   only adapt lighting and reflections to the scene."* (Şu an preset'lerde yok.)
2. **Koruma-gücü parametresi** — payload'da **strength/guidance göndermiyoruz** → modelin **varsayılan edit
   agresifliğindeyiz.** Modelin böyle bir knob'u varsa en doğrudan kaldıraç budur (fal şemasından kontrol edilmeli).
3. **Model seçimi** — bazı modeller "relight ederken kimliği daha iyi korur" → §7 A/B tam bunu ölçmeli.
4. **Multi-angle** — modelin uydurma payını azaltır (§4).

**Kod notu — çıktı boyutu (çözüldü):** Çıktı boyutu artık **model-başına** kontrol ediliyor — Nano `resolution`
(Premium→`2K`, Social→`1K`), MAI ise `aspect_ratio` verip kendi çözünürlüğünü seçer. Eskiden gönderilen
`image_size {w,h}` **iki modelde de yoktu** (fal sessizce yok sayıyordu → render'lar modelin varsayılanı
**1K/"auto"**'da çalışıyordu); `FalEditModels.cs` ile düzeltildi. **Açık knob:** social tier `1K`'da — kalite için
`2K`'ya çekmek bir ürün/maliyet kararı (fal `2K`'yı daha pahalı faturalar), tek satırlık değişiklik.

**Kod notu — girdi formatı (çözüldü):** fal'a giden **girdi** görseli (`image_urls`) artık **PNG** data-URI;
eskiden WebP'ydi. **MAI-Image-2.5 WebP girdiyi reddediyor** — yanıltıcı şekilde HTTP `422 value_error` / `prompt`
("Could not process the request… different prompt") döndürüyor; gerçek sebep prompt **değil**, görsel formatı.
Canlı fal testiyle teyitli: aynı prompt + http-JPEG / JPEG-data-URI / PNG-data-URI ✅, yalnız **WebP-data-URI ❌**.
Nano WebP'yi kabul ettiğinden tuhaflık gizliydi. PNG, tüm edit modellerinin kabul ettiği ortak format + arka-plan
silme **alpha**'sını korur (JPEG koruyamaz). Varyasyon **çıktıları** depolama için WebP kalır — değişen yalnız fal'a
giden girdi. `FalAiImageProvider.EncodePngAsync` / `PngDataUri`.

---

## 3. Kuyum-Spesifik Yaklaşım & Hata Haritası

**Sektörün ilkesi: ürün = "ground truth", prompt değil.** Ciddi kuyum AI araçları ürünü "şuna benzer üret" diye
vermez; **gerçek piksellerini korur, yalnız sahneyi üretir.** Bizim akışımız (kes → yeni sahne) bu yöndedir — risk
yalnız modele ürünü fazla yeniden çizdirdiğimizde başlar (§2 dengesi).

**Gerçek hata haritası** ([FormaNova](https://formanova.ai/blog/2026-06-13-ai-jewelry-photography-benchmark/), 200+
kodlanmış kuyumcu düzeltme talebi):

| Hata | Pay | Asıl çözüm | Multi-angle çözer mi? |
|---|--:|---|---|
| Ölçek/oran (16" kolyeyi 18" gösterme) | %27 | Gerçek ölçüyü **veri olarak** ver (§9 sözlük) | Hayır |
| Fidelity (benzer ama farklı ürün) | %21 | Ürünü ground truth tut | Kısmen |
| Model/kimlik (verilen el/modeli değiştirme) | %16 | Referans modeli koru | Hayır |
| Yapısal detay (pençe, taş sayısı, baget/yuvarlak) | %12 | — | **Evet** |
| Materyal (metal plastiğe kayıyor) | %9 | Materyali koruyan model | Hayır |

> **Bizim bağlamımız:** FormaNova verisi ağırlıkla **takıyı insana giydirme** senaryosundan; ölçek (%27) ve
> model-kimlik (%16) en çok orada kritik. Biz bugün ürünü **sahne önünde** gösteriyoruz (giydirme yok) → bu ikisi
> bizde **şimdilik daha az kritik.** Fidelity (%21), yapısal detay (%12), materyal (%9) ise her durumda geçerli.
> İleride giydirme eklenirse ölçek-girdisi özelliği öncelik olur.

---

## 4. Girdi/Çıktı Boyutu & Referans Sayısı

**Girdi: 2048 uzun kenar** (koddan teyitli: [`WebpEncoding.SourceMaxDimension = 2048`](../src/backend/Infrastructure/Services/Images/WebpEncoding.cs)).
≈3–4 MP, frontier modellerin işleme tavanı, kuyumun ince detayını korur. Değiştirme.

**Çıktı: tek 2K (2048) master üret, kanala göre bedava küçült.** IG maks 1080 px gösterir; backend (ImageSharp)
master'dan IG'ye 1080, e-ticarete 2048 kopya çıkarır — **0 kredi.** 4K üretme; baskı gerekirse upscale (§8).

> **Fiyat varsayımı (§5/§6):** girdi ~3 MP · çıktı 1K≈1 MP, 2K≈4 MP, 4K≈8 MP. **Per-MP modeller (FLUX/Qwen/Luma)
> girdi MP'sini de sayar** ve fal toplamı yukarı yuvarlar → bu yüzden FLUX göründüğünden pahalı.

**Kaç referans?**

| Referans | Değerlendirme |
|---|---|
| **1** (bugünkü) | Standart, çalışan yöntem. Çıktıda açı değişmezse kimlik riski düşük. |
| **2–3** | Modeller destekliyor (NB 14, Seedream/Kling 10). Yapısal detayı (hata #12) güçlendirebilir **ama "aynı nesne çok açı" kullanımı kuyum için kanıtlanmamış** + kuyumcu friction'ı (3 açı çekmeli). Kimse bunu ana özellik yapmıyor (yaygın olan tersi: 1 görselden çok açı *üretmek*). |

**Karar:** Bugün **1 referans** (kalsın). Multi-angle = **dergi/hero ürünler için opsiyonel, A/B ile kanıtlanacak
deneysel iyileştirme.** Çekirdek zorunluluk yapma; önce §2'deki "yansıma↔kimlik" dengesini prompt/parametre ile oturt.

---

## 5. Bağımsız Sıralama & Karşılaştırma Tablosu

**Kaynaklar (2026-06-27, Firecrawl ile tam tablo):** **A** = arena.ai Single-Image Edit (49 model) · **M** = arena.ai
Multi-Image Edit (37 model) · **AA** = Artificial Analysis (64 model, single-image). Düşük sayı = daha iyi. "—" = listede yok.

> **Kaynak dengesizliği (önemli):** A ve AA **ikisi de single-image** ölçer (AA metodolojisi: "each prompt is paired
> with *a reference image*"). M ise **tek** multi-image kaynağı (AA'nın multi tablosu yok). Pratik sonuç: **sosyal/tek-ref
> seçimleri iki kaynakla sağlam; dergi/çok-ref seçimleri tek göstergeye (M) dayanır** → dergide A/B daha kritik.
> *(Magic Hour kullanılmadı — kendisi bu arenaların bir ortalaması; ikinci ortalama katmanı bilgi katmaz.)*

Tablo **bağımsız sırayla değil, KuyumSmart-uygunluğuyla** dizili. Fiyat = **2K çıktı** (master boyutumuz); 1K/4K
farkları "Not"ta. Tüm fiyatlar 2026-06-27 fal sayfalarından.

| # | Model | 2K $ | Ref | A | M | AA | Not (KuyumSmart) |
|---|---|--:|--:|--:|--:|--:|---|
| 1 | [Nano Banana 2](https://fal.ai/models/fal-ai/nano-banana-2/edit) | 0.12 | 14 | 6 | **2** | 4 | **Dergi varsayılanı.** Pro ile eş kalite (AA tam eşit Elo, multi'de Pro'yu geçiyor) ama ucuz. 4K=$0.16, 1K=$0.08. |
| 2 | [Nano Banana Pro](https://fal.ai/models/fal-ai/nano-banana-pro/edit) | 0.15 | 14 | 5 | 4 | 5 | Üç arenada top-5, düz fiyat, 4K=$0.30. NB2 ile **eş A/B**; prim ödemeye değmeyebilir. |
| 3 | [MAI-Image-2.5](https://fal.ai/models/microsoft/mai-image-2.5/edit) | ~.05 | evet | **2** | — | **3** | A2+AA3, en ucuz top-3. **AMA edit'te iki sert kısıt (canlı fal testiyle kanıtlı):** ① `aspect_ratio`'yu **yok sayıyor** — çıktı her zaman **girdinin şeklini** taklit eder (kare girdi→kare, 1600×900 girdi+`1:1`→1360×768), yani Story 9:16 / Feed 4:5 / Website 16:9 kanallarını **yeniden çerçeveleyemez**, sadece kare kaynak↔Square kanalı uyar. ② **WebP girdiyi reddeder** (PNG/JPEG ✅) — §2 girdi-format notu. Bu ikisi yüzünden **çok-aspect kanal sistemimize uygun değil**; Nano her ikisini de doğru yapar. |
| 4 | [GPT Image 2](https://fal.ai/models/fal-ai/gpt-image-2/edit) | 0.078ᵐ | 1+ | **1** | **1** | 2ʰ | Arena single+multi **#1** (medium tier, ~$0.078 token dahil). High tier AA#2, 2K=$0.234. GPT renk-sapması riskini A/B'de gör. |
| 5 | [GPT Image 1.5](https://fal.ai/models/fal-ai/gpt-image-1.5/edit) | 0.20 | 1+ | 8 | 6 | **1** | AA **#1** (high). Maks **1536 px** → 2K için upscale. Medium 1K=$0.034 çok ucuz. |
| 6 | [Seedream 4.5](https://fal.ai/models/fal-ai/bytedance/seedream/v4.5/edit) | **0.04** | 10 | 15 | 9 | 19 | **Toplu varyant katmanı.** Üç arenada NB2'nin ~80-90 Elo altında → kalite alternatifi değil; değeri düz $0.04 + 10 ref ile ucuz deneme. |
| 7 | [Kling Image O1](https://fal.ai/models/fal-ai/kling-image/o1) | **0.028** | 10 | 25 | 15 | 15 | En ucuz çoklu-ref (10). `@Image1/@Image2` söz dizimi → "ürünü bu sahneye koy" için ilginç. Maks 2K. Deneysel A/B. |
| 8 | [Kling Image 3.0/Omni](https://fal.ai/models/fal-ai/kling-image/o3/image-to-image) | 0.028 | çoklu | — | — | 10/13 | AA top-15, 4K=$0.056. arena.ai'da bu adla yok → spec + A/B doğrulaması gerek. |
| 9 | [Seedream 5.0 Lite](https://fal.ai/models/fal-ai/bytedance/seedream/v5/lite/edit) | **0.035** | 10 | 19 | 13 | 26 | En ucuz "kaliteli", hep ≥2K (9 MP'a kadar). Hacim/draft. |
| 10 | [Reve (edit)](https://fal.ai/models/fal-ai/reve/edit) | ~.01 | evet | 9 | 7 | 22 | En ucuz; **fiyat sayfası 404 — doğrulanmadı.** Toplu draft denemesi. |
| 11 | [Seedream 4](https://fal.ai/models/fal-ai/bytedance/seedream/v4/edit) | 0.03 | çoklu | 20 | 23 | 20 | Önceki nesil; 4.5 her açıdan üstün, neredeyse aynı fiyat → sadece ucuz yedek. |
| 12 | [FLUX.2 Pro](https://fal.ai/models/fal-ai/flux-2-pro/edit) *(mevcut)* | 0.135 | 9 | 26 | 17 | 24 | **Mevcut model — değiştir.** Girdi-MP faturalandığı için pahalı + arenalarda orta-alt. |
| 13 | [FLUX.2 Max](https://fal.ai/models/fal-ai/flux-2-max/edit) | 0.28 | çoklu | 22 | 16 | 12 | Çok pahalı + orta sıra → fiyat kaliteyi haklı çıkarmıyor. |
| 14 | [HunyuanImage 3.0 Instruct](https://fal.ai/models/fal-ai/hunyuan-image/v3/instruct/edit) | 0.36 | evet | 17 | — | 8 | $0.09/MP → 2K'da FLUX.2 Pro'dan bile pahalı. Sırası iyi ama fiyat avantajı yok. |
| 15 | [Qwen Image Edit 2511](https://fal.ai/models/fal-ai/qwen-image-edit-2511) | 0.12 | çoklu | 29 | 26 | 30 | Yazı/metin düzenlemede güçlü; ürün kimliği ikincil. Niş. |
| 16 | [Grok Imagine edit](https://fal.ai/models/xai/grok-imagine-image/edit) | — | çoklu | 12 | — | 11 | **Maks 1K** → 2K üretemez, e-ticareti karşılamaz. Eler. |
| 17 | [Luma Photon modify](https://fal.ai/models/fal-ai/luma-photon/modify) | 0.076 | — | 11 | 8 | 9 | Sıralar Luma UNI 1 içindir (Photon ayrı sıralı değil). Kuyum sadakati kanıtsız. |
| 18 | [FLUX.1 Kontext Pro](https://fal.ai/models/fal-ai/flux-pro/kontext) | 0.04 | text+ref | 42 | 33 | 52 | Arenalarda çok düşük; "kimlik koruma" ünlü ama düşük çözünürlük → sadece nokta-edit yedeği. |
| 19 | [Nano Banana (orig)](https://fal.ai/models/fal-ai/nano-banana/edit) | 0.039 | çoklu | 18 | 18 | 23 | Eski nesil; NB Pro/2 her yönden üstün → kullanma. |

ᵐ medium tier (arena bunu ölçüyor). ʰ high tier (AA bunu ölçüyor, 2K=$0.234) — GPT'nin iki tier'ı ayrı ölçülüyor.

**İzlemede (fal'da uygulanabilir endpoint yok):** *chatgpt-image-latest-high-fidelity* (A3/M5 ama ChatGPT tüketici
modu, API yok) · *MAI-Image-2.5-Flash* (AA6 ama fal'da ayrı endpoint yok).

---

## 6. Fiyat Hesapları (sadece per-MP / tier-li modeller)

Düz fiyatlılar (Nano Banana, Seedream, Kling, Kontext) tabloda nettir. Karmaşık olanlar:

- **GPT Image 2** — çözünürlük×kalite tablosu + token. **Medium:** 2K $0.068 + token ~$0.01 ≈ **$0.078.** **High:**
  2K $0.234. Token = girdi görsel ($8/1M ≈ $0.009) + prompt (~$0.001). Arena medium'u, AA high'ı ölçer.
- **GPT Image 1.5** — maks ~1536 px (native 2K yok). 1536: med $0.05 / high $0.20. 1024: med $0.034. + token ~$0.01.
- **FLUX.2 Pro** — $0.03 ilk MP + $0.015/ek MP (girdi+çıktı toplam). Girdi ~3 MP: 2K çıktı (4+3=7 MP) ≈ **$0.135.**
- **FLUX.2 Max** — $0.07 ilk MP + $0.03/ek MP. 2K (7 MP) ≈ **$0.28.**
- **Hunyuan 3.0 Instruct** — $0.09/MP. 2K (4 MP) = **$0.36** (girdi MP'si ayrıca binebilir — doğrulanmalı).
- **Qwen 2511** — $0.03/MP (çıktı). 2K = **$0.12.**
- **Luma Photon** — $0.019/MP. 2K = **$0.076.**

---

## 7. Öneri & A/B Planı

### Sosyal hacim katmanı (single-ref, ucuz, ≤1080 px)
1. **Nano Banana 2** — sosyalde de varsayılan: `aspect_ratio`'yu doğru uyguluyor (kanalın 9:16/4:5/16:9 şeklini üretir) ve her girdi formatını kabul ediyor. Sosyal hacmin çoğu kanalı yeniden-çerçeveleme istediği için pratik birinci bu.
1. **MAI-Image-2.5 — sadece Square (1:1) kanalı için aday.** En ucuz ama edit'te `aspect_ratio`'yu yok sayıp girdinin şeklini taklit ediyor (canlı testle kanıtlı, §5) → reframe gereken kanallara uygun değil. Yalnız kare kaynak + Square kanalında devreye alınabilir.
2. **GPT Image 2 (medium)** — arena single+multi #1, NB2'den ucuz (~$0.078). Çekince: GPT renk-sapması riski (A/B'de gör).
3. **Nano Banana 2** — biraz pahalı ($0.12) ama düz fiyat + renk-sapması yok + native 2K → "tek modelle iki katman" istersen.

### Dergi/vitrin katmanı (2K+, kimlik sadakati, maliyet ikincil)
- **Eş-lider A/B: Nano Banana 2 ↔ Nano Banana Pro** — AA'da eşit, multi'de NB2 önde; NB2 ucuz → NB2 başla, Pro'yu yan-yana test et.
- **En yüksek kalite rakibi: GPT Image 2 (high)** — AA #2, 2K $0.234 (dergide maliyet ikincil).
- **MAI-2.5 dergi için şimdilik değil** — ~1 MP tavanı 2K'yı karşılamaz; fal'da 2K teyit edilirse aday olur.

### Yan roller
- **Toplu varyant/draft:** Seedream 4.5 ($0.04, 10 ref) → sahneyi ucuza dene, kazananı NB2 ile yeniden üret.
- **Deneysel hedefli kompozisyon:** Kling Image O1 ($0.028, `@Image` söz dizimi).
- **Kaçın:** FLUX.2 Pro/Max, Hunyuan (pahalı), Kontext (sıra düşük), Grok/Qwen/Luma (1K / niş).

### İlk adım — kendi ürününle kanıtla
8–10 zorlu örnekle (çok taşlı yüzük, baget+yuvarlak kolye, parlak beyaz altın bilezik) iki A/B:
- **Sosyal:** MAI-2.5 vs GPT Image 2 (medium) vs Nano Banana 2 — 1 ref, ≤1080 px.
- **Dergi:** Nano Banana 2 vs Nano Banana Pro vs GPT Image 2 (high) — 2K çıktı.
- Her testte §2'nin **koruma cümlesini** prompt'a ekle ve yansıma↔kimlik dengesini göz at.

---

## 8. Yardımcı Araçlar (üretici değil)

- **Arka plan silme:** [`fal-ai/birefnet/v2`](https://fal.ai/models/fal-ai/birefnet/v2) (mevcut) · [`fal-ai/sam-3/image`](https://fal.ai/models/fal-ai/sam-3/image) (promptlu segmentasyon).
- **Upscale (2K→4K, baskı gerekince):** [`fal-ai/seedvr/upscale/image`](https://fal.ai/models/fal-ai/seedvr/upscale/image) ($0.001/MP, çok ucuz) · [`fal-ai/topaz/upscale/image`](https://fal.ai/models/fal-ai/topaz/upscale/image) (en yüksek kalite).
- **Strateji:** 2K üret → yalnız baskı gerekirse upscale. Çoğu görsel web/IG → toplam maliyet en düşük.
- **Uygun olmayanlar:** Recraft V4 + saf t2i (FLUX.1 Krea, Imagen) — referans almaz.

---

## 9. Ek

### Kavram Sözlüğü
- **Fidelity (sadakat):** AI çıktısının **yüklediğin gerçek ürüne ne kadar bağlı kaldığı.** Yüksek = aynı ürün; düşük = "benzer ama farklı" ürün (müşteri farklı ürün gelince iade eder — FormaNova'da %21'lik hata). Bizim koruduğumuz: taş düzeni/sayısı, metal tonu, form.
- **Inpainting (içe-boyama):** AI'a maske çizip "şu bölgeyi üret, gerisine dokunma" demek. Ürünü maskelemezsin → pikselleri kalır; arka planı maskelersin.
- **Compositing (montaj):** Kesilmiş ürün PNG'sini ayrı üretilmiş arka planın üstüne **yapıştırma** (katman). Ürün hiç değişmez; ışık uyuşmazsa yapay durabilir.
- **Reference-guided edit (bizimki):** Ürünü referans + prompt verip modele **tüm görseli yeniden render** ettirme. Ürün de değişir → yansıma alır ama kimlik kayabilir (§2).
- **Ground truth:** Korunması gereken asıl veri = yüklenen ürün fotoğrafı.
- **ControlNet:** AI'a "şu kenar/şekil haritasına sadık kal" diye ek kılavuz veren teknik (ileri seviye).
- **Ölçek girdisi:** Ürünün gerçek dünya ölçüsünü (ör. "yüzük 18 mm") modele **sayı olarak** verme. **Neden gerekli:** arka plan silme yalnız *piksel sınırını* bulur, gerçek mm'yi bilmez (yakın 10mm ile uzak 30mm fotoğrafta aynı görünür).
- **Multi-angle:** Aynı ürünü birden çok açıdan verme → görmediği yüzü "uydurma"yı azaltır.
- **MP / 1K-2K-4K:** Megapiksel = (en×boy)/1M. 1K≈1024px (~1 MP), 2K≈2048px (~4 MP), 4K≈4096px (~8 MP).

### Kaynaklar
- **Sıralama:** [arena.ai single](https://arena.ai/leaderboard/image-edit) · [arena.ai multi](https://arena.ai/leaderboard/image-edit/multi-image-edit) · [Artificial Analysis](https://artificialanalysis.ai/image/leaderboard/editing)
- **Kuyum yaklaşımı/hata haritası:** [FormaNova benchmark](https://formanova.ai/blog/2026-06-13-ai-jewelry-photography-benchmark/) · [Claid](https://claid.ai/blog/article/ai-product-photo-tools)
- **Destekleyici (benchmark değil):** [fal learn](https://fal.ai/learn/tools/ai-image-editing-tools) · GPT renk-sapması [apiyi](https://help.apiyi.com/en/gpt-image-2-ai-image-edit-implementation-principle-en.html)

### Bakım Kuralları (bu doküman nasıl güncellenir)
- **Sıra otoritesi = bağımsız arenalar** (A/M/AA). fal sayfası = fiyat/spec gerçeği. Üretici/satıcı blogları (DeepMind, apiyi) tek başına kanıt değil.
- **Her fal linki açılıp 200 teyit edilir** (fal her şeyi `fal-ai/...` altında namespace'ler — tahmini URL yazma).
- **Her fiyat canlı fal sayfasından, KuyumSmart I/O ölçüsünde** yazılır; eski dokümandan/hafızadan rakam kopyalanmaz.
- **Ne zaman güncellenir:** yeni model · fal fiyat değişimi · arena sıra kayması · KuyumSmart kullanım profili değişimi.

### İlgili Dokümanlar
- [AI-PLUS-FAZ1-REFERENCE.md](AI-PLUS-FAZ1-REFERENCE.md) (§7 Görsel Sağlayıcı) · [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md)
