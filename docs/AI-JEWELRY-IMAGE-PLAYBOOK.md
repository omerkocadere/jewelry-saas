# AI Kuyum Görsel Üretim Playbook'u

> **Ne bu doküman:** KuyumSmart AI Studio'nun ürettiği görselin **standardı** — sistem buna göre kurulur, her değişiklik
> buna göre yargılanır. Kanıt tabanı, girdi çekimi, vendor prompt reçetesi, yaratıcı standart (ürün tipi, yaratıcı
> yönler, plan-güdümlü set çeşitliliği, kimlik-kilit) ve model seçimi tek referansta toplanır.
> **İmplementasyon:** [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) (kredi, pipeline, entity, composer sınıfları, config).
> **Bugünkü model önerisi:** **Nano Banana 2** (`fal-ai/nano-banana-2/edit`, sosyal + premium). Gerekçe: §6 tablosu.
> **Son güncelleme:** 2026-07-26 (**Yaratıcı yön kataloğu yeniden tasarımı** — §5.5'teki 8 gevşek "ruh hali" yönü
> **10 somut sunum yönüne** (+ gizli `auto`) dönüştü: her yön artık gerçek bir yüzey/kurulum adlandırır, ruh hali
> ayrı bir karo değil yönün doğal sıcaklığından + serbest metinden gelir. Mekanizma **değişmedi** — yalnız katalog
> içeriği. Spec `docs/superpowers/specs/2026-07-26-ai-studio-direction-catalog-rework-design.md`.
> **Önceki:** 2026-07-25 **CreativeSetPlanner + Planlayıcı v2** — set-seviyesi çeşitlilik sabit `VariationIntent`
> dörtlüsünden job başına tek çağrıda tüm varyasyonları kaynak görselle birlikte gören bir **vision LLM**'e
> (`ICreativeSetPlanner` → Claude Haiku 4.5) taşındı; aynı gün, aynı tek çağrı ürünün `jewelryType`'ını VE
> `metalColour`'ını da tespit etmeye başladı — metal rengi `system_prompt`'a pozitif bir kilit oldu (sarı-altın→bakır
> sürüklenmesini kapatan kanıtlı düzeltme) ve manuel tip seçici kaldırıldı. §5 yeniden yazıldı — spec
> `docs/superpowers/specs/2026-07-25-ai-studio-creative-set-planner-design.md`,
> `docs/superpowers/specs/2026-07-25-ai-studio-planner-v2-type-metal-colour-design.md`.
> **Daha önceki:** 2026-07-24 Motor v2 yeniden tasarımı — 26 katı sahne karosu → 8 gevşek yaratıcı yön, kompozisyon
> rolleri/ışık modları kaldırıldı, ürün-sıkı/sahne-gevşek kısa prompt; cutout varsayılan KAPALI/doğrudan-gönder §2.
> **v2** kanıt tabanı: 2026-07-02, sıfırdan kuruldu).

Bölümler: **0** Kanıt tabanı nasıl kuruldu · **1** Fotoğraf konsensüsü (n=22) · **2** Nasıl çalışıyor ·
**3** Girdi: kuyumcunun fotoğrafı · **4** Vendor prompt reçetesi · **5** Yaratıcı standart (Motor v2) ·
**6** Model tablosu · **7** Kaynaklar (iddia-etiketli) · **8** Bakım.

---

## 0. Kanıt Tabanı — Nasıl Kuruldu

Bu sürümün her yaratıcı kuralı **doğrudan fetch edilip okunmuş** kaynaklara dayanır; eski sürümün küratörlüğüne
güvenilmedi, tamamı yeniden doğrulandı:

1. **26 eski kaynak + fal model sayfaları** yeniden fetch edildi (erişilemeyen/paywall'lu elendi).
2. **13 yeni fotoğraf otoritesi** keşfedilip doğrulandı: GIA, Ganoksin, JCK, Shopify, BigCommerce, Etsy, Fstoppers,
   PetaPixel, SLR Lounge, Nikon, Orbitvu, PhotoRobot, Ortery. (MJSA paywall, National Jeweler içeriksiz — alınmadı.)
3. **10 resmî vendor rehberi** okundu — kullandığımız modellerin üreticilerinin kendi prompt dokümanları
   (Google ×4, OpenAI, fal ×2, ByteDance ×2, FLUX geliştirici rehberi). Prompt mimarisi §4'te bunlara dayanır.
4. **2 sahne-kapsam taraması:** (a) 12 rakip AI aracının **fiilî** sahne katalogları (Pebblely, CreatorKit, Mokker,
   Photta, SellerPic, FormaNova, Photoroom, Flair, Claid, Mintly, ZMO, Pixelcut); (b) gerçek dünya envanteri —
   lüks maison'lar (Tiffany/Cartier/Bulgari/VCA), DTC markaları, Etsy/IG satıcıları, 2025-26 trend kaynakları.
   Sahne kataloğu (§5.5) bu iki boşluk analizinden geçirildi.

**Kanıt disiplini:** fotoğraf kuralları `(n/22)` etiketiyle (22 bağımsız fotoğraf kaynağındaki görülme sayısı),
diğer iddialar `(kaynak)` etiketiyle yazılır. Etiketsiz yaratıcı kural bu dokümana giremez. Kanıt disiplini iki yönde
de çalıştı — taslak sürecinde çürüyen iddialar da kayıtlıdır (örn. "kolyede büst standarttır" düştü: drape 5/22,
büst 2/22 → büst yalnız **opsiyon**; "çift-mod ışık kuralı" kural olarak düştü, taşlı üründe opsiyonel pro tekniği
olarak 3/22 ile geri geldi).

### 0.1 Rakip haritası & fiyat gerçeği (2026-07)

**Kuyum-dikey araçlar (doğrudan rakip):**
[FormaNova](https://formanova.ai/) (kuyum-özel üretim + tek kamuya açık kuyum benchmark'ı; "az ama kuyum-doğrulanmış"
katalog felsefesi) · [Mintly](https://www.trymintly.com/) (kuyum görsel üretimi) · [Photta](https://www.photta.app/)
(kuyum foto — araç + zengin içerik).

**Genel ürün-foto AI'ları, kuyum kategorisi olan (dolaylı rakip):**
[Pebblely](https://pebblely.com/) · [CreatorKit](https://creatorkit.com/) (~22 named sahne, en zengin katalog) ·
[Mokker](https://mokker.ai/) · [SellerPic](https://www.sellerpic.ai/) (try-on ağırlıklı) ·
[Photoroom](https://www.photoroom.com/) · [Flair](https://flair.ai/) · [Claid](https://claid.ai/) ·
[ZMO](https://www.zmo.ai/) · [Pixelcut](https://www.pixelcut.ai/).

**Konum farkımız:** (1) görsel aracı değil, kuyum mağaza SaaS'ının **içine gömülü** modül — görsel, envanterdeki
üründen tek tıkla üretilip ürüne bağlanır; (2) **kimlik sadakati disiplini** (jenerik araçların en büyük hata sınıfı —
FormaNova: ölçek+sadakat+kimlik = talep hatalarının ~%64'ü); (3) **sezonluk Türk kuyum takvimi** kartları (0/8 rakipte
named preset olarak yok); (4) ürün-only (canlı insan yok) bilinçli kararı — try-on yarışına girmiyoruz.

**Fiyat gerçeği:** Pebblely perakendesi $19/ay 200 görsel (≈$0.095/görsel) veya $39/ay 500 (≈$0.078) —
[pricing](https://pebblely.com/pricing/). Bu rakam bizim fal **COGS'umuza** ($0.08 1K / $0.12 2K) yakın, ama
karşılaştırma perakende↔perakende yapılmalı: bizim kredi perakendemiz Social ≈$0.60-0.75/görsel → **brüt marj ~%85-90.**
Rekabet stratejisi fiyat değil, dikey değer (kimlik + iş-akışı + sezonluk). Fiyat baskısı gelirse maliyet kaldıraçları
hazır: Social tier'ı Seedream v5-lite'a A/B ($0.035 → Pebblely biriminin altında COGS), A/B-1 sonucu cutout'un
kalkması, cutout cache, print için upscale-asla-regenerate (§6).

---

## 1. Fotoğraf Konsensüsü — n=22 Sayımlar

Profesyonel kuyum fotoğrafçılığının 22 bağımsız kaynağından çıkan konsensüs. Bunlar sahne kataloğunun ve prompt
şablonunun ışık/kompozisyon dilini belirler:

| Kural | Kanıt | Not |
|---|---|---|
| **Yumuşak/difüz ana ışık** | **18/22** | Softbox/ışık çadırı dili; prompt default'u |
| **Yansıma kontrolü** | **16/22** | Kuyum fotoğrafının **1 numaralı zorluğu**; her prompt yansımayı yeni sahneye uyarlar ("environmental reflections"), kaynak yansımayı dondurmaz |
| **Doğru/tutarlı beyaz ayarı → metalin GERÇEK rengi** | **13/22** | PetaPixel: "fazla turuncu/soluk altın güveni anında yıkar, iade artırır"; GIA: karışık ışık yasak, TEK tutarlı kaynak |
| Yüzük açılı/dik sunum | 6/22 | Ortery hava-emişli dik tutucu, SLR Lounge glue-dot |
| Kolye doğal drape/asılı | 5/22 | Büst yalnız **2/22** → büst placement OPSİYONU, default değil |
| Küpe asılı | 4/22 | Çift-düz 2/22 — ikisi de sunulur |
| Temas gölgesi (contact shadow) | 4/22 | Yerleşim gerçekliği; "floating jewelry syndrome"un panzehiri |
| **Sparkle accent** (taşlı üründe yumuşak-ana + küçük yönlü aksan) | 3/22 | PetaPixel düşük-açılı accent, Orbitvu snoot/yönlü spot, Ortery donanımsal "Sparkle Lights" — **kural değil, pro tekniği** |
| Metal-bazlı Kelvin (altın ~3000K / beyaz >5500K) | 2/22 | Azınlık; Orbitvu "set boyunca sıcaklık sabit" der → birincil dil "metalin gerçek rengini koru" (13/22), sıcak/soğuk yön ikincil ipucu |

**Tekil-otorite nüansları** (tek kaynaklı ama otorite doğrudan konunun sahibi):
- **Opak parça baştan-sona keskin; şeffaf/yarı-şeffaf taş alçak açıdan** aydınlatılır (Nikon).
- Taş **rengi** en iyi tabla dik üstten görünür (GIA); açık-tonlu parça koyu zeminde daha iyi okunur (GIA).
- Kompozisyonda **≤3 parça/prop** (JCK).
- Beyazdan-siyaha **gradyan sweep** klasik kuyum zeminidir (Ganoksin).
- Ölçek algısı için el/kısmi manken kullanılır (Shopify, SLR Lounge) — **bizde canlı insan/el yasak** (ürün kararı)
  → ölçek prompt dili ("at its true real-world size") + bağlam nesnesiyle verilir.

---

## 2. Nasıl Çalışıyor

Üç olası teknik var; biz **reference-guided edit** kullanıyoruz:

| Teknik | Ürün pikselleri | Sahne yansıması ürüne işler mi? | Kimlik riski |
|---|---|---|---|
| Compositing (montaj) | %100 kilitli | Hayır → yapay durur | Yok |
| Inpainting (maske) | Çoğunlukla kilitli | Çok az | Düşük |
| **Reference-guided edit** ← bizim | Yeniden render | **Evet** | **Orta** |

Kaynak ürün fotoğrafı **tek referans** olarak modele verilir + yön prompt'u; model **tüm görseli (ürün dahil)
yeniden render eder.** Ürün yeniden render edildiği için sahnenin yansımasını üstüne alır — güzelliğin kaynağı da,
kimlik riskinin kaynağı da bu. (Motor v2 varsayılanı: cutout KAPALI → fotoğraf modele **doğrudan** gider; aşağıdaki
cutout kararı.) Kod: [QueuedImageProvider.cs](../src/backend/Infrastructure/Services/AiStudio/Providers/QueuedImageProvider.cs)
(satıcı-nötr hat) + satıcı lehçeleri [FalAiDialect.cs](../src/backend/Infrastructure/Services/AiStudio/Providers/FalAi/FalAiDialect.cs) /
[KieAiDialect.cs](../src/backend/Infrastructure/Services/AiStudio/Providers/KieAi/KieAiDialect.cs), model-başına
istek profilleri [IImageModelProfile.cs](../src/backend/Infrastructure/Services/AiStudio/Providers/IImageModelProfile.cs).

**Kimlik ↔ yansıma dengesinin kaldıraçları** (öncelik sırasıyla):
1. **Prompt koruma listesi** — vendor'ların kanonik kalıbı, ÖNde + sonda kısa tekrar (§4).
2. **Referans-rol tekniği** — üründen `"the {type} in the first image"` diye bahset (§4).
3. **Model seçimi** — kimliği koruyan model; liderlik tabloları bunu ölçmez (§6).
4. **Girdi kalitesi** — çıktı girdiden iyi olamaz (§3).

**Cutout (arka plan silme) — A/B-1 KOŞULDU (2026-07-02).** Vendor çelişkisi (Google/fal: maskesiz direkt edit ·
OpenAI: extract-first · üçüncü-taraf: cutout-first) 5 gerçek ürün fotoğrafı × 2 yol ile test edildi (bilezik, küpe
çifti, taşlı yüzük, zincir kolye, dağınık-vitrin-arka-planlı set; her çiftte aynı prompt+seed, tek fark cutout).
**Sonuç:** 4 temiz çiftte kalite **başa baş** (kuyumcu gözüyle); en dağınık fotoğrafta (set) **direkt yol üretimi
reddetti** (fal `no_media_generated`) ve **cutout yanlış kesti** — iki yol da dağınık girdiyi kurtaramadı.
**Karar (güncel, 2026-07-24): BiRefNet kodu KALIR ama VARSAYILAN KAPALI** (`SkipBackgroundRemoval=true` →
doğrudan-gönder standart). Gerekçe sektör-kanıtı: Pebblely 2026 rebuild cutout adımını kaldırdı; NB2 in-context
editing ürünü zaten yerinde korur; cutout takıda ince zincir/tırnak/şeffaf-taş kenarını yanlış kesip **kendisi
bozulma sebebi** olabiliyor (A/B-1'de bile "cutout yanlış kesti" notu). Eski A/B-1 (2026-07-02) 4 temiz çiftte
başa-baş bulmuştu; büyük oyuncular ölçekte doğrudan-göndermeye geçtiği için varsayılan çevrildi, cutout tek config
anahtarıyla (`false`) opt-in yedek kalır. Asıl ders **girdi kalitesi belirleyici** (§3 girdi rehberi).

**Determinizm gerçeği:** Gemini/Nano Banana ailesinde **seed mimari olarak yoktur** (autoregressive üretim;
ai.google.dev image-generation dokümanında seed hiç geçmez; Google'ın kendi forumunda sabit-seed'in bile
non-deterministik olduğu raporlanmıştır). Aynı prompt iki kez üretilse aynı görüntü çıkmaz. Tutarlılık ihtiyacı
**saklı Recipe** (§5.6) + referans-rol tekniğiyle karşılanır; gerçek seed isteyen A/B adayları Seedream/FLUX.2/Qwen'dir.

**Drift çaresi:** zincirleme edit'te kimlik bozulursa yama prompt değil **temiz baştan** başlanır (Google DeepMind)
— iterate-edit tasarımının temel deseni.

**Boyut & referans (pipeline sabiti):** girdi **2048 uzun kenar** ([WebpEncoding.SourceMaxDimension](../src/backend/Infrastructure/Services/Images/WebpEncoding.cs)).
Çıktı: **tek master üret, kanala göre bedava küçült** — 4K üretme; baskı gerekirse **piksel upscale**
(SeedVR2 ≈1¢, §6), asla yeniden üretme. Çoklu görsel verilirse model **SON görselin oranını benimser**
(Google) — referans sıralamasında dikkat.

---

## 3. Girdi: Kuyumcunun Fotoğrafı = Kalite Tavanı

Reference-guided edit'te yüklenen fotoğraf **"ground truth"**tur — model ürünü o kareden okur. **Çıktı girdiden daha
iyi olamaz**; eksik detayı model *uydurur*. Kuyumcu kanal başına ayrı çekim yapmaz — **tek kusursuz master kare**
çeker, kanal farkını AI + pipeline üretir.

Sık kuyum hataları (FormaNova benchmark, 200+ kodlanmış talep): **ölçek %27 · fidelity (benzer ama farklı ürün)
%21 · kimlik %16.** Jenerik modeller geometride kayar — bizim hendeğimiz kısıt sistemi + doğrulamadır, model değil.

### 3.1 Kusursuz kuyum karesinin 6 kuralı

| Kural | Neden | Nasıl |
|---|---|---|
| **Keskin & net** | Bulanık girdi → model prong/taş sayısını uydurur | f/8–f/11, tripod, ISO 100–200; master için focus-stacking |
| **Yumuşak/difüz ana ışık** (18/22) | Sert parlama/hotspot cutout'a ve kimliğe bulaşır | Softbox/ışık çadırı veya tül perdeli pencere, 45°; V-flat ile gölge doldur |
| **Taşlıysa küçük yönlü aksan** (3/22 pro) | Metal difüzü sever ama taş fire/sparkle için nokta ışık ister | Ana difüzün yanında küçük düşük-açılı vurgu (PetaPixel); polarize filtre yansımayı keser |
| **Doğru beyaz dengesi** (13/22) | Yanlış WB → model metal tonunu kaydırır | Tek tutarlı kaynak, karışık ışık yasak (GIA); gri kart ile sabitle |
| **Temiz ürün & sade zemin** | Parmak izi/toz cutout'a taşar | Ürünü parlat; mat, tek renk, yansımasız zemin |
| **Yüksek çözünürlük** | 2048 uzun-kenar tavanını doldur | Sıkı kadraj ama kenarda pay bırak (reframe için) |

**Şeffaf/opak nüansı** (Nikon): opak parçayı baştan-sona keskin çek; şeffaf/yarı-şeffaf taşı alçak açıdan aydınlat.
Taş rengini göstermek istiyorsan tablayı dik üstten çek (GIA).

### 3.2 Girdi arka planı — atılacak, o yüzden sadece "temiz cutout"

Çektiğin arka plan **her zaman silinip yeni sahneyle değiştirilir.** Girdi zemininin estetikle işi yok — tek görevi
ürünü **temiz ve renk-nötr kesmek.** İste: mat, tek renkli, üründen kontrastlı zemin (parlak beyaz/gümüş parça için
orta-gri). Kaçın: desenli yüzey; renkli zemin (metale renk sıçratır); parlak/yansıtıcı yüzey.

### 3.3 Ürün tipine göre en iyi çekim açısı

| Tip | En iyi girdi açısı | Kanıt |
|---|---|---|
| **Yüzük** | Hafif üstten / açılı 45°; düz desen için top-down | (6/22) |
| **Kolye** | Doğal drape ya da düz karşıdan; pandantif 3/4 | (5/22) |
| **Küpe** | Asılı (tek ince telle) ya da simetrik çift-düz | (4/22 · 2/22) |
| **Bilezik/kelepçe** | Doğal kavis/yarım-daire ya da top-down düz kavis | (hedefli tarama: Tom Crowl · PixelRetouching) |
| **Evrensel hero** | **45°** — derinlik + en iyi yansıma/sparkle | (çıkarım) |

### 3.4 Kanal başına ayrı çekim gerekir mi? — Hayır

Tek master → AI aspect + bedava küçültme her kanalı üretir. **4:5 dikey Instagram default'udur** (kare düşüşte);
Story/Reels 1080×1920, güvenli merkez 1080×1350. Master'ı **merkezli ve kenarda payla** çek — 9:16 ↔ 16:9 reframe
için nefes alanı gerekir.

---

## 4. Vendor Prompt Reçetesi — Resmî Rehberler

Kullandığımız modellerin **üreticilerinin kendi dokümanları** — prompt mimarisinde en yüksek otorite. Composer'ın
prompt şablonu (§5.4) satır satır buradan türetilmiştir.

### 4.1 Uzunluk & anlatım
- **fal:** "tatlı nokta **1-3 açıklayıcı cümle**; aşırı uzun prompt öğeleri deprioritize eder."
- **Google:** "sahneyi **ANLAT**, kelime listeleme"; edit'e **güçlü fiille başla** ("Replace the background...");
  5-slot yapı: Subject / Action / Setting / Composition / Style.
- Bizim hedef: **3-5 cümle** (fal tatlı-noktası + kuyum koruma listesi).

### 4.2 Kimlik koruması — kanonik kalıp
- **Google (kanonik):** *"Ensure that the features of (X) remain completely unchanged"* + neyi aynen koruyacağını
  **açıkça** söyle.
- **fal:** neyi değiştireceğini VE neyi koruyacağını **birlikte** tarif et.
- **OpenAI:** koruma listesini **her turda tekrarla**.
- Sıra mutabakatı: FLUX "önce gelen önemli" (fal FLUX.2 rehberi), OpenAI "sonda ama tekrarlı" → **bizim düzen:
  fiil → koruma listesi ÖNde → sonda kısa tekrar.**

### 4.3 Negatif ifade
- **Gemini/FLUX:** **pozitif ifade** kullan — "no cars" değil "empty street".
- **OpenAI aykırı:** kısa yasak listesi önerir.
- Motorumuz Gemini ailesi → **pozitif çerçeve ana kaldıraç** + tek kısa "Do not..." cümlesi düşük-riskli ek.

### 4.4 Referans-rol tekniği (vendor-onaylı kimlik aracı)
Üründen isim/rolle bahset: *"the ring in the first image"*. Gemini 3.1 Flash referans bütçesi: 10 obje + 4 karakter +
3 stil referansı (Google). Çoklu görselde model **SON görselin oranını benimser** — referans eklerken sıralamaya dikkat.

### 4.5 Seed gerçeği
**Doğrulandı (2026-07-02, canlı fal API sayfası):** `seed` alanı fal'ın nano-banana-2/edit **şemasında VAR** — yani
gönderilmesi geçersiz değil, kod göndermeye devam ediyor (provenance + best-effort). Ama altta yatan Gemini görüntü
ailesi **determinizm garantisi vermez** (autoregressive; Google'ın kendi forumunda sabit-seed'le bile farklı çıktılar
raporlu) → determinizm bu motorda YOK sayılır; "kırılgan seed" yerine **yapılandırılmış Recipe** tutarlılığın tek
mekanizmasıdır (Nightjar: Recipe nesnesi Custom Directions dahil her boyutu saklar; seed'i "brittle" sayar).
Gerçek seed isteyen A/B adayları: Seedream / FLUX.2 / Qwen.

---

## 5. Yaratıcı Standart (CreativeSetPlanner)

Çekirdek ilke: **önce yapılandırılmış yaratıcı karar (yön + plan), sonra prompt.** Prompt string merkezde
değildir; `CreativeBrief`'in deterministik render'ıdır ve karar asset provenance'ında (`CreativeDirectionKey` +
`RenderRecipe` — yön + `CreativeScenePlan` + `AngleFreedom`) saklanır (feedback analizi için). **Motor v2
(2026-07-24)** eski "beş bağımsız zar"ı (sahne + placement + lighting + palette + props + role — çelişen kamera/poz
emirleriyle monotonluk/bozulma üreten kök neden) kaldırdı; yerine **kısa, ürün-sıkı / sahne-gevşek** bir prompt
geldi. **CreativeSetPlanner (2026-07-25)** bunun üstüne tek bir katman kurdu: set-seviyesi çeşitlilik artık sabit
bir niyet sıfatından değil, job'a özel **plan üreten bir vision LLM**'den geliyor (§5.3). İmplementasyon:
[AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §5.

### 5.1 Karar nesnesi — `CreativeBrief` + `RenderRecipe`

Composer'ın okuduğu yapılandırılmış karar: **yaratıcı yön** (gevşek dünya cümlesi + avoid) + kanal + ürün tipi +
kullanıcı serbest metni + **`ICreativeSetPlanner`'ın job için ürettiği `CreativeScenePlan[]`** (§5.3) + **kod-sahipli
`AngleFreedom`** bütçesi (§5.6). Somut sahne (prop / palet / tam ışık / kompozisyon) **prompt'a elle yazılmaz — plan
LLM'den gelir, kompozisyona kod çevirir.** Saklanan görünüm (`RenderRecipe`):

```json
{
  "directionKey": "gift-box",
  "plan": {
    "concept": "intimate premium gifting",
    "surface": "open velvet jewelry case",
    "composition": "close and product-dominant",
    "lighting": "warm restrained glow",
    "colorRelation": "deep green with warm gold",
    "propApproach": "minimal, one supporting prop"
  },
  "angle": "Subtle",
  "userDirection": null
}
```

> `RenderRecipe` yalnız **yön anahtarı + `CreativeScenePlan` + `AngleFreedom` + kullanıcı yönü** taşır (reproduce'in
> kaynağı); kanal saklanmaz (yeni job'dan gelir). Eski `SceneBrief`'in `placement` / `lighting` / `palette` / `props`
> alanları ve ardından gelen sabit `VariationIntent` (Commercial/Editorial/AlternativeComposition/Bold, 2026-07-25'te
> kaldırıldı) donmuş/soyut mantığın kök nedeniydi — plan artık **her job'a özel, LLM'in ürettiği** somut bir sahne.

### 5.2 Ürün tipi + metal rengi belirleyicidir (kimlik-kilit kuyruğu + pozitif renk kilidi)

`JewelryType` = **Ring · Necklace · Earring · Bracelet · Set** (+ `Unknown` fallback — tip bilinmiyorsa tip-nötr
güvenli kilit). **Kullanıcı elle seçmez** (manuel tip seçici 2026-07-25'te kaldırıldı, planlayıcı v2) — tip
**kategori-öncelikli** çözülür: ürün yolunda Category-map bedava (`JewelryTypeResolver.FromCategoryCode`);
upload yolunda kategori sinyali olmadığından `Unknown` başlar ve **`ICreativeSetPlanner`'ın tek vision çağrısının**
kendi tespitiyle (§5.3) geri-doldurulur — ayrı bir sınıflandırma çağrısı değil, aynı planlama isteğinin bir alanı.
Motor v2'de tip **poz havuzu değil** — kimlik-kilidinin (`IdentityLock`) prompt'un ÖNüne eklenen **tip-özel
kuyruğunu** sürer (neyin aynen korunacağını söyler):

| Tip | Kimlik-kilit kuyruğu (`IdentityLock` eki) |
|---|---|
| **Ring** | prong yapısı + band form/kalınlık |
| **Necklace** | zincir baklası + kapama + pandantif form |
| **Earring** | çift aynılığı |
| **Bracelet** | kapama + baklalar |
| **Set** | her parçanın kendi kimliği |

Poz artık **dikte edilmez:** Normal Üret kaynak ürünün görüş açısını korur (§5.6) — tip yalnız neyin aynen
korunacağını söyler, ürünü nasıl pozlayacağını değil. Eski tip-başına poz havuzları (yatık/dik/drape, katalog v2)
kaldırıldı; girdi-çekim açısı kanıtı §3.3'te, fotoğraf konsensüsü §1/§7'de referans için durur.

**`MetalColour` — pozitif metal-renk kilidi (2026-07-25, planlayıcı v2).** Ürünün metal ton ailesi (`YellowGold ·
WhiteGold · RoseGold · TwoTone · Other`, + `Unknown` fallback — beyaz altın/platin/gümüş tek ton ailesinde birleşir,
fotoğraftan ayırt edilemezler) **aynı vision çağrısında** tespit edilir ve `system_prompt`'a `IdentityLock`'un genel
"gerçek metal rengini koru" cümlesinin üstüne **somut, pozitif** bir kilit olarak eklenir (örn. sarı altın → "keep
the metal a warm yellow-gold hue; do not shift it toward rose, copper, or white/silver"). **Kanıt (bakır bug'ı):**
canlı bir sarı-altın yüzük bakır çıktı — kök neden planlayıcının metal tonunu **sahne** alanına (`colorRelation`:
"rose gold with pastel confetti") yazması ve genel kilidin somut bir sahne metal-adına karşı yeterince güçlü
olmamasıydı. Çözüm iki parçalı: `colorRelation` artık kuralla ürünün metal rengini asla adlandıramaz (§5.3), VE bu
pozitif kilit ürünün gerçek tonunu isim vererek savunur. Metal rengi **hiç saklanmaz** — yalnız o job'un promptuna
akar (reproduce vision'ı tekrar çağırmadığından her zaman `Unknown`/genel kilit kullanır; eski ürünün rengi yeni
ürüne asla sızmaz).

### 5.3 `ICreativeSetPlanner` — plan-güdümlü set çeşitliliği (`VariationIntent`'in yerine, 2026-07-25)

Eski `JewelryFraming` ekseni (Hero/FlatLay/Macro/Floating) ve onu izleyen `CompositionRole` (Main/Detail/Styled/
TopDown) **kaldırıldı** — rol/kadraj ekseni prompt'ta kamera dikte edip placement ile çelişiyordu (kök neden). Yerine
gelen **set-seviyesi `VariationIntent`** (Commercial/Editorial/AlternativeComposition/Bold — sabit dörtlü, composer
sırayla dağıtırdı) de kısa ömürlü çıktı: canlı üretimde 4 varyasyonun promptunun **%95'i birebir aynı** çıktı — tek
değişen soyut niyet sıfatıydı, somut sahne (`DirectionSentence`) dördünde de aynıydı ve dört fal çağrısı birbirini
görmüyordu (set-düzeyi koordinasyon yok). **Kök neden:** çeşitlilik soyut bir sıfattan geliyordu, somut sahne
tasarımından değil.

**Karar:** yapılandırılmış hibrit bir **planlayıcı** — serbest bir "LLM prompt yazarı" DEĞİL. `ICreativeSetPlanner`
job başına **tek çağrıda**, kaynak görseli (vision) görerek, seçilen yönün ruhunda ama birbirinden gerçekten farklı
`CreativeScenePlan[]` üretir — **ve aynı çağrıda** (2026-07-25, planlayıcı v2) ürünün `jewelryType`'ını ve
`metalColour`'ını da tespit eder (§5.2); ikisi `plans` dizisinin **üstünde** duran set-seviyesi, katı-enum alanlardır
(ürün tüm varyasyonlarda aynı olduğundan plan-başına değil). Sorumluluk ikiye ayrılır:

| Katman | Sahibi | İçerik |
|---|---|---|
| Yaratıcı (sahne, kompozisyon, ışık atmosferi, prop yaklaşımı) | **LLM planlayıcı** | Değişken, çeşitli, yön-ruhuna bağlı |
| Güvenlik/kimlik/açı/entegrasyon/assembly | **Deterministik kod** | Sabit, kelimesi kelimesine, LLM ezemez |

**`CreativeScenePlan`** altı kısa alan taşır — `concept` (baskın sahne fikri), `surface` (yüzey/ortam), `composition`
(kompozisyon yaklaşımı), `lighting` (ışık atmosferi), `colorRelation` (renk ilişkisi), `propApproach` (prop
yaklaşımı). **Kimlik/geometri/açı planın parçası DEĞİL** — planlayıcı bunlara asla karar vermez (açı bütçesi kod-
sahiplidir, §5.6). Planlayıcının sabit kuralları: (1) set içindeki tüm planlar **aynı seçilen yön ruhunda** kalır,
(2) planlar birbirinden **en az 3 eksende** ayrışır, (3) set içinde aynı baskın sahne/prop düzeni **tekrar etmez**
(örn. 4 hediye karesi 4 kez kutu-kurdele olamaz), (4) ürün tipine uygun sunum (yüzük/kolye/küpe/bilezik/set farklı
ister), (5) kimlik/geometri/açıya **asla dokunmaz**, (6) yalnız yapılandırılmış JSON döner, (7) `colorRelation`
**yalnız sahne/prop paletini** tarif eder — ürünün metalinin rengini asla adlandırmaz (gold/rose gold/copper/silver
yazamaz); metal rengi ayrı, pozitif bir kilitle korunur (§5.2, bakır bug'ının kök nedeniydi).

**Model:** Claude **Haiku 4.5** (vision + zorlanmış tool-call ile structured output) — hızlı/ucuz, sınırlı
yaratıcı-katman planlama görevine yeter. **Sağlayıcı/veri-işleme notu:** Anthropic yeni bir **alt-işleyicidir**;
tenant ürün görselleri bugünkü tek sağlayıcı fal.ai'nin yanında ikinci bir sağlayıcıya da gider (kullanıcı bunu
bilerek kabul etti). **`system_prompt` bir garanti DEĞİLDİR** — fal'da "yüksek öncelikli talimat kanalı" olarak
tanımlanır, "model ürünü bozamaz" garantisi olarak değil; asıl savunma yine kimlik kilidinin prompt'a zorlanması +
iyi kaynak görsel + `safety_tolerance`.

**Doğrulama + enjeksiyon hiyerarşisi:** plan JSON'u şema-doğrulanır ve sanitize edilir — boş/aşırı-uzun alanlar ve
enjeksiyon riski taşıyan ifadeler (açı komutları "high angle"/"from behind", insan/el referansları, "ignore"/
"disregard" gibi talimat-ezme dili) reddedilir; geçersiz plan → fallback. Planlayıcının system-instruction'ı
otoritedir; kullanıcının serbest metni yalnız **yaratıcı tercih** girdisidir, divergence/kimlik/açı kurallarını
ezemez — kimlik kuralları zaten planlayıcı tarafından yazılmaz (kod + `system_prompt`), böylece enjeksiyon kimlik
katmanına ulaşamaz.

**Fallback (küçük, ana motor DEĞİL):** planlayıcı kullanılamazsa (hata/timeout/anahtar yok), yön başına dört sahne
elle yazmak yerine **birkaç güvenli yapısal kompozisyon** (yön-agnostik: yakın/ürün-baskın · bol negatif alan ·
atmosferik · grafik) koddan seçilir, `DirectionSentence`'la birleşir. Render yine başarılı olur; sessiz jenerik
kalite kaybı log'lanır.

Kullanıcıya artık ne niyet adı ne rol/kadraj seçici gösterilir — "1 görsel + yakın plan" gibi ihtiyaçlar serbest
metin + "Farklı açı" / "Daha sade" sonuç-kartı eylemleriyle karşılanır. "true real-world size" güvencesi hâlâ her
prompt'ta cümle olarak yaşar; Floating üretimden çıktı ("floating jewelry syndrome" panzehiri); canlı insan/el yasak.

### 5.4 Prompt şablonu — plan + kod-sahipli açı + ayrı `system_prompt` (kısa)

CreativeSetPlanner promptu kısa ve yapılandırılmıştır (fal NB2 rehberi: "tatlı nokta 1-3 cümle, aşırı uzun prompt
öğeleri deprioritize eder" — §4.1; Google: "sahneyi ANLAT, kelime listeleme"). Somut sahne artık **plandan** gelir
(donmuş havuz da yok, serbest model-doldurma da yok — LLM'in job'a özel ürettiği yapılandırılmış alanlar):

```
ANA PROMPT (yaratıcı — fal'ın "prompt" alanı):
1. FİİL+YÖN:     "Edit the provided image into a premium jewelry campaign photo
                 set in [yönün gevşek dünya cümlesi]."
2. SAHNE (plan):  "Scene: [concept], on [surface]. Composition: [composition].
                 Lighting: [lighting]. Colour: [colorRelation]. Props: [propApproach]."
                 — CreativeScenePlan'den (§5.3), job'a özel, LLM planlı
3. AÇI (kod):     AngleFreedom.SourceClose → "Use the source view as a geometric
                 anchor; keep the piece's original viewing perspective, and do not
                 invent surfaces not visible in the source."
                 AngleFreedom.Subtle → "...you may make a subtle, plausible
                 adjustment to the piece's orientation or viewing perspective when
                 it improves the composition, keeping the same principal visible
                 surfaces. Do not reveal or invent hidden geometry..."
                 — planlayıcı DEĞİL, kod-sahipli bütçe (§5.6); "çapa, hapishane değil"
4. ENTEGRASYON:   "Integrate the piece into the scene with restrained styling:
                 position and scale it naturally in frame, let it rest on a
                 believable surface and pick up the scene's lighting, environmental
                 reflections and a realistic contact shadow, under professional
                 jewelry lighting that preserves the true metal colour. Render for
                 a [oran] composition."
                 — "restrained styling" + "professional jewelry lighting" kalite
                   çıpaları: ışık serbest DEĞİL, kimlik lehine sınırlanır
5. [USER]:       sanitize edilmiş serbest metin (varsa) + yöne-özel avoid

SYSTEM PROMPT (kimlik/koruma — fal'ın ayrı "system_prompt" alanı, deterministik kod):
6. TASARIM KİLİDİ: "Keep the jewelry's design unchanged — preserve its exact metal
                 (ÖNde)        colour, stone count and layout, proportions,
                 engraving and texture, [tip-özel kuyruk §5.2]."
                 — SADECE tasarım/kimlik; yansıma ve ışık kilide GİRMEZ (ortamsal, §5.2)
7. METAL RENGİ:  "[MetalColour tespit edildiyse — örn. yellow gold] The piece is yellow
                 gold — keep the metal a warm yellow-gold hue; do not shift it toward
                 rose, copper, or white/silver."
                 — pozitif kilit, tasarım kilidinin ÜSTÜNE (planlayıcı v2, §5.2); Unknown/
                   Other'da boş döner, tasarım kilidinin genel cümlesi tek başına yeterli kalır
8. KISA KAPANIŞ: "Do not add text, letters, logos, watermarks, people or hands;
                 keep every prop secondary, never covering the piece;
                 do not redraw the piece's geometry."
```

**İki kanalın ayrılışı bilinçli:** kimlik/koruma dili artık yaratıcı prompt'a hiç karışmıyor — set içindeki her
varyasyon aynı `system_prompt`'u paylaşır (yön-agnostik, sette yeniden kullanılabilir), yalnız ana prompt planla
değişir. Bu da planlayıcının dilinin kilit-dilini asla görmemesini garanti eder (enjeksiyon savunması, §5.3).

**Kritik ayrım (yapıştırılmış-görüntü panzehiri):** Kimlik kilidi **tasarımı** dondurur (metal rengi, taş, oran,
gravür, doku, montür) ama **ışığı, çevresel yansımayı ve temas gölgesini DONDURMAZ** — bunlar ortamsaldır ve yeni
sahneye uyarlanmalıdır, yoksa ürün sahnenin üstüne "yapıştırılmış" görünür. Eski prompt kimlik kuyruğunda
`and reflections` + `appearance exactly as captured` + kapanışta `do not alter or repose` taşıyordu; bunlar "yeni ışık
yarat" talebiyle çeliştiği için model ürünü donduruyordu. Yeni yapı: **tasarım kilitli, açı korunur (tek yerde, ana
promptta, kod-sahipli — "Farklı açı" edit'iyle çelişmesin diye `system_prompt`'ta DEĞİL), ışık/yansıma/gölge sahneye
entegre.** Açı neden korunur: tek fotoğraftan yeni açı "under-constrained" (görünmeyen yüzey uydurma = kimlik
bozulması); belirgin açı değişimi ayrı "Farklı açı" eylemine bırakılır (§7). Işık tamamen serbest **değil** —
"metalin gerçek rengini koruyan profesyonel kuyum ışığı" kimlik lehine sınırlar; yumuşak/difüz ışık (18/22), doğru
beyaz ayarı (13/22), kontrollü yansıma (16/22) konsensüsü prompt'un varsayılan dilini besler ama sabit çekiliş
dayatmaz. Canlı insan/el, yazı/logo **yasak** (ürün kararı; AI metni bozuk çıkar — "LAGLLLA" vakası).

### 5.5 Yaratıcı yön kataloğu — 10 somut sunum + gizli auto (sahne kataloğunun yerine)

26 katı sahne karosu + 3-seçenekli ışık-modu ekseni + tip-bazlı placement havuzları **kaldırıldı** (çelişen "beş
zar"). İlk Motor v2 (2026-07-24) yerine **8 geniş yaratıcı yön** koydu, ama bu 8'in yarısı **iki farklı dili**
karıştırıyordu: **somut sunum** (Temiz Stüdyo, Doğal & Organik — ürünün üstünde/içinde durduğu gerçek bir
yüzey/kurulum adlandırır) ve **belirsiz ruh hali** (Yumuşak & Romantik, Hediye & Kutlama — yüzey/kurulum adlandırmaz,
yalnız bir his). Sonuç: yüksek-değerli somut bir bakış (hediye kutusunda kuyum) "kutlama" ruh halinin **içine
gömülüydü** — doğrudan seçilemiyordu; Hediye & Kutlama + Yumuşak & Romantik **örtüşüyordu**; ne saf beyaz packshot ne
mermer vardı (ikisi de pazaryeri/2026-trend standardı — Amazon beyaz-zemin şartı, mermer adlandırılmış bir 2026
trendi). **Yaratıcı yön kataloğu yeniden tasarımı** (2026-07-26) bunu düzeltti: her yön artık **somut bir
sunumdur** — gerçek bir yüzey/kurulum adlandırır; ruh hali yönün doğal sıcaklığından + açıklamasından + serbest
metinden gelir, ayrı bir "romantik/festif" karo olarak DEĞİL. **Mekanizma değişmedi** — yön yine gevşek bir dünya
cümlesi + `Avoid`; `ICreativeSetPlanner` yine somut sahneyi içeride icat eder (§5.3). Bu **yalnızca katalog içeriği**
değişikliği:

1. Beyaz Packshot · 2. Yumuşak Stüdyo · 3. Mermer & Taş · 4. Kadife & Kumaş · 5. Hediye Kutusu · 6. Karanlık &
Dramatik · 7. Cesur Renk · 8. Doğal & Botanik · 9. Editoryal · 10. Beni Şaşırt

Örnek — **"Karanlık & Dramatik"** her seferinde aynı siyah zemini üretmez; model bu yön içinde koyu mermer / siyah
cam / kadife / chiaroscuro / metalik gölge / minimal podyum arasından yaratıcı seçim yapar. Kullanıcı yöne bağlı
kalır ama her Üret'te yeni yorum görür — **istenen çeşitlilik tam budur**.

**Kaldırılan 3 yön:** `clean-studio` (Temiz Stüdyo), `soft-romantic` (Yumuşak & Romantik), `gift-celebration`
(Hediye & Kutlama) — eski belirsiz-ruh-hali yönleri katalogdan **tamamen çıkarıldı** (seeder `RemovedKeys` ile
açılışta hard-delete eder; yayın-öncesi, korunacak reproduce provenance'ı yok). Yayın sonrası çıkarmalarda
hard-delete yerine `IsActive=false` pasifleştirme tercih edilir (§5.6).

**Üç durum:** yön seçildi → o dünyada çeşitlenir · hiç seçim yok → gizli `auto` yönü (güvenli otomatik, provenance
her zaman dolu) · "Beni Şaşırt" → bilinçli daha cesur yorum. "10" masa-başı kesin sayı **değil** — ilham seti, gerçek
kullanımdan rafine olur; eski 26 sahnenin bazı fikirleri (sezonluk günler, gradyan sweep, su) artık yalnız yön-içi
`CreativeScenePlan` detayı olarak yaşayabilir, ayrı bir yön DEĞİL (su/yansıtıcı-yüzey ayrı yön olarak bilinçli
elendi — ince otorite, yansıma-güvenilirlik riski; on-body/try-on da bilinçli kapsam dışı, aşağıya bakınız). İki
boşluk analizinin kanıt gövdesi (rakip fiilî katalogları + gerçek dünya/2026 trendleri) §7.3/§7.4'te durur; katalog
rework'ün kendi kanıt/karar defteri `docs/superpowers/specs/2026-07-26-ai-studio-direction-catalog-rework-design.md`'dedir.

**Dürüst kapsam notu:** rakiplerin en yaygın kuyum-özel özelliği **on-model/try-on** (SellerPic, Mokker vd.) — bizde
**bilinçli yasak** (ürün-only kararı); ikamesi büst/stand/dik form + ölçek bağlamıdır. İkinci boşluk: **görselden-sahne-al**
(image reference / çoklu-referans) — bilinçli ertelendi ([AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §12).

### 5.6 Set-seviyesi çeşitlilik + açı + reproduce

**Çeşitlilik stokastikliğe bırakılmaz** — eksik-tanımlı prompt'ta modeller varsayılana çöker
([GRADE](https://arxiv.org/pdf/2410.22592)). Bu yüzden set-seviyesinde **planlanır**: §5.3'teki `ICreativeSetPlanner`
job'un tüm varyasyonlarını kaynak görselle birlikte, tek çağrıda plana döker (eski sabit `VariationIntent` dörtlüsü
yerine — composer artık sıralı dağıtım yapmaz, plan zaten job'a özel çeşitlenmiş gelir). Eski `Explore`/`Consistent`
iki-mod kullanıcı seçici **kaldırıldı** — "Consistent" davranışı artık sonuç kartındaki **"Benzerini üret"** eylemi
(Pebblely'nin "similar vs varied" deseninin sahadaki karşılığı). Varyasyon seed'i `StableSeed($"{jobId}:{i}")` —
model-seed'i değil (o yok, §4.5), **seçim çeşitliliğinin** tohumudur.

**Açı — "çapa, hapishane değil" (kod-sahipli bütçe):** planlayıcı **asla** açıya karar vermez — Normal Üret'in açı
davranışı `AngleFreedom{SourceClose,Subtle}` enum'uyla **kod** tarafından sete dağıtılır (`AngleBudget.Distribute`,
`jobId`'ye göre döndürülen sabit desen — tek varyasyonu tekrar üretmek farklı bir açı-serbestliği dener).
`SourceClose` kaynak görüş açısını olduğu gibi korur; `Subtle` kompozisyonu iyileştirdiğinde ince/inandırıcı bir
yönelim-perspektif ayarına izin verir, aynı ana görünür yüzeyleri korur, görünmeyen yüzey uydurmaz. Bu, eski **mutlak**
açı kilidinden ("Keep the piece's original viewing angle") bilinçli bir yumuşama — 4 kare hep aynı açıda çıkınca
benzerlik artıyordu. **Büyük dönüşüm / arka-yan yüzey üretimi yok** — o, ayrı risk-yönetimli **"Farklı açı"**
sonuç-kartı eylemidir (kimlik-kilitli edit-preset — "biraz soldan", "daha yakın"); tek-görselden yeni açı akademik
olarak under-constrained ([Zero-1-to-3](https://arxiv.org/abs/2303.11328)) → serbest katmanda değil, kaldıraç.
Çoklu-referans (2-4 açı) daha güçlü açı değişimine izin verir = **v-next** (çoklu-görsel plumbing gerekir). **Açı
tek başına çözmez:** kurdeleli kutu 4 kez varsa yüzüğü birkaç derece çevirmek aynı sahnenin varyantını verir —
gerçek çeşitlilik farklı sahne (plan, §5.3) + farklı kompozisyon (plan) + küçük açı (kod) birlikte gelir.

**Recipe-reuse ("bu tarzda üret"):** `RenderRecipe` yön + **`CreativeScenePlan` + `AngleFreedom`** + **kullanıcı
yönünü** saklar (Nightjar Recipe deseni). Reproduce bu boyutları yeni ürüne pinler — plan ürün-bağımsız yaratıcı yön
olduğundan prompt yeni ürünün kimlik kurallarıyla **yeniden derlenir**; kanal/oran yeni job'dan gelir; planlayıcı
**tekrar çağrılmaz** (maliyet/gecikme yok, determinizm korunur). Ham `ComposedPrompt` replay reddedildi (2000-char
truncate + şablon evrimi); JSON tolerant okunur (bozuk/eksik → taze render).

### 5.7 Kanonik hedef görseller (altın test setinin ilk kartları)

> **Kanonik örnek #1 (kullanıcı referans görseli):** pavé yonca kolye, krem kadife kutunun ÜSTÜNE drape, şampanya ipek
> zemin, tek beyaz çiçek, sıcak yumuşak ışık, monokrom krem palet. Eski 12-preset mimarisi bunu **üretemezdi**
> (kutu/çiçek/ipek üç ayrı preset'te kilitliydi); CreativeSetPlanner tek yönle üretir: **"Hediye Kutusu"** (veya
> "Kadife & Kumaş") yönü × planlayıcının o job'a özel ürettiği sahne planı × kullanıcı serbest metni ("kolye
> krem kadife kutu üstüne drape") — somut çiçek/ipek/ışığı **plan** taşır, katı preset kombinasyonu yok.

Altın test seti ayrıca: 5 tip × birkaç yön × 4 varyasyon (plan-güdümlü) — kolye doğal drape, yüzük **kaynak-açıda**
(veya kod-sahipli ince açı sapmasıyla), ölçek makul, floating/canlı insan/yazı yok, 4 varyasyon gerçekten farklı
(en az 3 eksende ayrışan planlar), iki ayrı job aynı yönde farklı üretir, reproduce edilen görselin serbest-metin
öğesi (örn. "palmiye") yeni üründe korunur, prompt kısa ve ürün-sıkı.

---

## 6. Model Tablosu

**Sıra kaynakları (2026-06-27):** **A** = arena.ai Single-Image Edit · **M** = arena.ai Multi-Image Edit ·
**AA** = Artificial Analysis (single-image). Düşük sayı = daha iyi · "—" = listede yok. Fiyat = **2K çıktı**.

> **Dürüstlük notu:** liderlik tabloları **tercih Elo'sudur — kimlik sadakatini ölçmez.** Mücevher materyal/kimlik
> sadakatini ölçen bağımsız benchmark yok (FormaNova). Bu tablo adayları daraltır; **kuyum kazananını kendi
> ürünlerinle yapacağın A/B seçer** (A/B-2: nano-banana vs Seedream, kuyum kimlik testi bizde).

| # | Model | 2K $ | Ref | A | M | AA | Not |
|---|---|--:|--:|--:|--:|--:|---|
| 1 | [Nano Banana 2](https://fal.ai/models/fal-ai/nano-banana-2/edit) | 0.12 | 14 | 6 | **2** | 4 | **Öneri (iki katman).** 1K=$0.08, 4K=$0.16. Seed YOK (§4.5). |
| 2 | [Nano Banana Pro](https://fal.ai/models/fal-ai/nano-banana-pro/edit) | 0.15 | 14 | 5 | 4 | 5 | NB2 ile eş A/B; prim ödemeye değmeyebilir. 4K=$0.30. |
| 3 | [MAI-Image-2.5](https://fal.ai/models/microsoft/mai-image-2.5/edit) | ~.05 | evet | **2** | — | **3** | **Pasif fallback adayı.** Canlı testle iki sert kısıt: `aspect_ratio`'yu yok sayar (yalnız kare↔Square uyar); WebP girdiyi reddeder. Çok-aspect ana yol olamaz. |
| 4 | [GPT Image 2](https://fal.ai/models/fal-ai/gpt-image-2/edit) | 0.078ᵐ | 1+ | **1** | **1** | 2ʰ | Arena #1 (medium); high 2K=$0.234. Renk-sapması riski A/B'de görülür. |
| 5 | [GPT Image 1.5](https://fal.ai/models/fal-ai/gpt-image-1.5/edit) | 0.20 | 1+ | 8 | 6 | **1** | Maks 1536 px → 2K için upscale gerekir. |
| 6 | [Seedream 4.5](https://fal.ai/models/fal-ai/bytedance/seedream/v4.5/edit) | **0.04** | 10 | 15 | 9 | 19 | **A/B adayı: gerçek seed + ucuz.** Kalite NB2'nin altında → draft/A/B değeri. |
| 7 | [Kling Image O1](https://fal.ai/models/fal-ai/kling-image/o1) | **0.028** | 10 | 25 | 15 | 15 | En ucuz çoklu-ref; deneysel. |
| 8 | [Kling 3.0/Omni](https://fal.ai/models/fal-ai/kling-image/o3/image-to-image) | 0.028 | çoklu | — | — | 10/13 | Arena'da bu adla yok → doğrulama gerek. |
| 9 | [Seedream 5.0 Lite](https://fal.ai/models/fal-ai/bytedance/seedream/v5/lite/edit) | **0.035** | 10 | 19 | 13 | 26 | En ucuz "kaliteli", gerçek seed, hep ≥2K. A/B adayı. |
| 10 | [Reve (edit)](https://fal.ai/models/fal-ai/reve/edit) | ~.01 | evet | 9 | 7 | 22 | Fiyat sayfası 404 — doğrulanmadı. |
| 11 | [Seedream 4](https://fal.ai/models/fal-ai/bytedance/seedream/v4/edit) | 0.03 | çoklu | 20 | 23 | 20 | Önceki nesil; 4.5 üstün. |
| 12 | [FLUX.2 Pro](https://fal.ai/models/fal-ai/flux-2-pro/edit) | 0.135 | 9 | 26 | 17 | 24 | Girdi-MP faturalı → pahalı + orta-alt sıra. |
| 13 | [FLUX.2 Max](https://fal.ai/models/fal-ai/flux-2-max/edit) | 0.28 | çoklu | 22 | 16 | 12 | Çok pahalı + orta sıra. |
| 14 | [HunyuanImage 3.0](https://fal.ai/models/fal-ai/hunyuan-image/v3/instruct/edit) | 0.36 | evet | 17 | — | 8 | $0.09/MP → fiyat avantajı yok. |
| 15 | [Qwen Image Edit 2511](https://fal.ai/models/fal-ai/qwen-image-edit-2511) | 0.12 | çoklu | 29 | 26 | 30 | Yazı düzenlemede güçlü; kuyum için niş. Gerçek seed. |
| 16 | [Grok Imagine edit](https://fal.ai/models/xai/grok-imagine-image/edit) | — | çoklu | 12 | — | 11 | Maks 1K → eler. |
| 17 | [Luma Photon modify](https://fal.ai/models/fal-ai/luma-photon/modify) | 0.076 | — | 11 | 8 | 9 | Kuyum sadakati kanıtsız. |
| 18 | [FLUX.1 Kontext Pro](https://fal.ai/models/fal-ai/flux-pro/kontext) | 0.04 | text+ref | 42 | 33 | 52 | Sadece nokta-edit yedeği. |
| 19 | [Nano Banana (orig)](https://fal.ai/models/fal-ai/nano-banana/edit) | 0.039 | çoklu | 18 | 18 | 23 | Eski nesil → kullanma. |

ᵐ medium tier · ʰ high tier. **Per-MP modeller (FLUX/Qwen/Luma/Hunyuan)** girdi MP'sini de sayar → göründüğünden pahalı.

**Rol dağılımı (plan §9):** Render = nano-banana-2 1K/2K · A/B = Seedream v4.5/v5-lite, Qwen, FLUX.2 (gerçek seed +
$0.03-0.04) · Fallback = MAI $0.05 (pasif; yalnız fatura-oluşmamış hata sınıfı; config boşsa yol kapalı) ·
BG = BiRefNet v2 (A/B-1'e tabi) · **Print/4K = SeedVR2 $0.001/MP (4K≈1¢)** veya Topaz $0.08 — **piksel upscale, asla
regenerate** · Classify = ucuz VLM ~$0.001 (opsiyonel).

### Yardımcı Araçlar (üretici değil)
- **Arka plan silme:** [`fal-ai/birefnet/v2`](https://fal.ai/models/fal-ai/birefnet/v2) (mevcut; A/B-1'e tabi) ·
  [`fal-ai/sam-3/image`](https://fal.ai/models/fal-ai/sam-3/image) (promptlu segmentasyon).
- **Upscale:** [`fal-ai/seedvr/upscale/image`](https://fal.ai/models/fal-ai/seedvr/upscale/image) ($0.001/MP) ·
  [`fal-ai/topaz/upscale/image`](https://fal.ai/models/fal-ai/topaz/upscale/image) (en yüksek kalite, $0.08 ≤24MP).

---

## 7. Kaynaklar — TAM URL Listesi (iddia-etiketli)

Her kaynak hangi iddiayı desteklediğiyle etiketli. Format: **Kaynak** — desteklediği iddia.

### 7.1 Fotoğraf otoriteleri (n=22 sayımlarının gövdesi)

- [GIA — Gem Photography](https://www.gia.edu/gem-photography) · [GIA — 6 Tips](https://www.gia.edu/gia-news-research-six-tips-best-gem-photos) · [GIA 4Cs — Phone/Tablet Tips](https://4cs.gia.edu/en-us/blog/jewelry-gem-photography-tips-using-cell-phone-tablet/) — tek tutarlı ışık kaynağı/karışık ışık yasak; taş rengi tabladan dik üstten; açık-ton parça koyu zeminde.
- [Ganoksin — Lighting Jewelry Photography](https://www.ganoksin.com/article/lighting-jewelry-photography/) · [Basic Setup](https://www.ganoksin.com/article/basic-setup-jewelry-photography/) · [Small Object Photography (Lewton-Brain)](https://www.ganoksin.com/article/lighting-jewelry-small-object-photography/) — gradyan sweep zemini; difüz ışık; yansıma yönetimi.
- [JCK — Experts on Jewelry Photography](https://www.jckonline.com/editorial-article/jcks-experts-dish-on-how-to-get-great-jewelry-photography/) — ≤3 parça/kompozisyon; sadelik.
- [Shopify — Jewelry Photography](https://www.shopify.com/blog/jewelry-photography) · [Reflective Products](https://www.shopify.com/blog/76702789-shoot-reflective-products-like-a-pro-with-these-diy-lighting-setups) · [Product Photography Tests](https://www.shopify.com/blog/6-product-photography-tests) · [DIY Guide](https://www.shopify.com/blog/12206313-the-ultimate-diy-guide-to-beautiful-product-photography) — difüz ışık; yansıma; ölçek için el/manken (bizde yasak → ikame).
- [BigCommerce — Product Photography on a Budget](https://www.bigcommerce.com/blog/how-to-rock-product-photography-on-a-budget/) — ışık çadırı/difüzyon konsensüsü.
- [Etsy Seller Handbook — Photographing Jewelry](https://www.etsy.com/seller-handbook/article/150875867017) — küçük satıcı pratiği; doğal ışık + sade zemin.
- [Fstoppers — Jewelry for Catalogs](https://fstoppers.com/commercial/how-photograph-jewelry-catalogs-35913) — katalog standardı; keskinlik/f-stop.
- [PetaPixel — Challenging Products: Eyewear & Jewelry](https://petapixel.com/2025/09/05/how-to-photograph-challenging-products-like-eyewear-and-jewelry/) — düşük-açılı sparkle accent; yanlış WB altını öldürür/iade artırır.
- [SLR Lounge — Jewelry Photography](https://www.slrlounge.com/jewelry-photography/) — glue-dot dik yüzük; ölçek eli.
- [Nikon — Photographing Jewelry](https://www.nikonusa.com/learn-and-explore/c/tips-and-techniques/bright-ideas-tips-and-techniques-for-photographing-jewelry) — opak keskin / şeffaf-yarı-şeffaf alçak açı.
- [Orbitvu — 10 Tips](https://orbitvu.com/blog/how-photograph-jewelry-10-tips-make-your-pictures-pro) — taş için snoot/yönlü spot; set boyunca sıcaklık sabit.
- [PhotoRobot — Jewelry Photography](https://www.photorobot.com/blog/jewelry-photography) — otomasyon/tutarlılık; açı standartları.
- [Ortery — Jewelry Photography Solutions](https://www.ortery.com/industries-using-ortery/jewelry-photography-solutions/) — donanımsal "Sparkle Lights"; hava-emişli dik yüzük tutucu.
- [Tom Crowl — Lighting Techniques](https://tomcrowl.com/lighting-techniques-jewelry-photography/) · [Macro](https://tomcrowl.com/macro-photography/) · [Styling Jewelry](https://tomcrowl.com/styling-jewelry-photography/) — metal-bazlı Kelvin (altın ~3000K / beyaz >5500K — azınlık görüşü (2/22)); taşa nokta ışık; bilezik coiled/yarım-daire; set: parçalar ayrık + göz akışı + her parçaya nefes alanı.
- [picupmedia — 7 Essential Photo Types](https://blog.picupmedia.com/jewelry-product-photography-7-essential-product-photo-types-to-use-on-your-website/) · [Lighting & Backgrounds](https://blog.picupmedia.com/mastering-jewelry-product-photography-lighting-and-backgrounds/) · [Social Media Tips](https://blog.picupmedia.com/five-compelling-jewelry-photography-tips-for-social-media/) · [Props](https://picupmedia.com/blog/props-jewelry-photography/) — kompozisyon rolleri (§5.3) temeli; prop dili.
- [Squareshot — Jewelry Angles](https://www.squareshot.com/post/jewelry-photography-angles-for-clear-detail-rich-shots) · [Close-Up Guide](https://www.squareshot.com/post/close-up-product-photography-guide-master-the-art) · [Lifestyle vs White BG](https://www.squareshot.com/post/lifestyle-shot-vs-white-background-imagery-for-your-brand) — tip-açı matrisi; makro dili; sert gölge trendi.
- [Pixel Retouching — Bracelet Photography Ideas](https://pixelretouching.com/bracelet-photography-ideas) — bileziğe özel: üstten düz-yatık meşru; kadife kutu (lüks) / şeffaf akrilik stand (minimal) / T-bar (stack).

> **Hedefli bilezik/set taraması (2026-07-02):** n=22 gövdesinde bilezik/set pozlaması neredeyse hiç işlenmediği için
> ayrı mini-tarama yapıldı — yukarıdaki Tom Crowl (Styling) ve Pixel Retouching bu taramanın ürünü; n=22 sayımlarına
> DAHİL DEĞİLLER (payda değişmedi). Negatif sonuç da kayıt: Shopify ve Visual Education (Karl Taylor) bilezik/set
> pozlamasında açıkça sessiz. "Kapama görünür" hiçbir kaynakta geçmiyor → çıkarım olarak etiketlendi (§5.2).

### 7.2 Resmî vendor rehberleri (prompt mimarisi §4'ün kaynağı)

- [Google DeepMind — Gemini Image Prompt Guide](https://deepmind.google/models/gemini-image/prompt-guide/) — "sahneyi anlat, listeleme"; drift'te temiz baştan; kanonik koruma kalıbı.
- [Google Developers — Prompting Gemini Flash Image](https://developers.googleblog.com/how-to-prompt-gemini-2-5-flash-image-generation-for-the-best-results/) — güçlü fiille başla; pozitif ifade ("empty street").
- [Google Cloud — Ultimate Nano Banana Prompting Guide](https://cloud.google.com/blog/products/ai-machine-learning/ultimate-prompting-guide-for-nano-banana) — 5-slot yapı; referans-rol tekniği; "Ensure ... remain completely unchanged".
- [ai.google.dev — Image Generation API](https://ai.google.dev/gemini-api/docs/image-generation) — API yüzeyinde seed YOK; çoklu görselde son görselin oranı.
- [Google Cloud Vertex — Deterministic Images](https://docs.cloud.google.com/vertex-ai/generative-ai/docs/image/generate-deterministic-images) + [Google AI Forum — non-determinism raporu](https://discuss.ai.google.dev/t/the-gemini-api-is-exhibiting-non-deterministic-behavior-for-the-gemini-2-5-pro-model-it-is-producing-different-outputs-for-identical-requests-even-when-a-fixed-seed-is-provided-along-with-a-constant-temperature-this-behavior-has-been-reliably-rep/101331) — Gemini determinizm gerçeği (§4.5).
- [OpenAI Cookbook — Image Gen Prompting Guide](https://developers.openai.com/cookbook/examples/multimodal/image-gen-models-prompting-guide) — koruma listesini her turda tekrarla; kısa yasak listesi (aykırı görüş); extract-first akışı.
- [fal — Nano Banana 2 Developer Guide](https://fal.ai/learn/devs/nano-banana-2-api-developer-guide) · [How to Use Nano Banana 2](https://fal.ai/learn/tools/how-to-use-nano-banana-2) — "tatlı nokta 1-3 cümle"; değişecek+korunacak birlikte tarif; maskesiz direkt edit.
- [fal — FLUX.2 Developer Guide](https://fal.ai/learn/devs/flux-2-flash-developer-guide) — FLUX kelime-sırası önceliği; gerçek seed.
- [ByteDance — Seedream 4.5](https://seed.bytedance.com/en/seedream4_5) · [BytePlus ModelArk docs](https://docs.byteplus.com/en/docs/ModelArk/1829186) — Seedream yetenek/parametre gerçeği (gerçek seed).
- [fal — AI Image Editing Tools](https://fal.ai/learn/tools/ai-image-editing-tools) · [docs.fal.ai — errors](https://docs.fal.ai/model-apis/errors) · [webhooks](https://docs.fal.ai/model-apis/model-endpoints/webhooks) — kuyruk API davranışı, hata sınıfları (retry tasarımının temeli).

### 7.3 Sahne-kapsam taraması — rakip katalogları (§5.5'in 1. boşluk analizi)

- [Pebblely — How-to](https://pebblely.com/how-to/) · [Jewelry Ideas](https://pebblely.com/ideas/jewelry-photography/) — "similar vs varied" = Consistent/Explore'un sahadaki karşılığı; 17 tema modeli.
- [CreatorKit — AI Jewelry Photos](https://creatorkit.com/ai-product-photos/jewelry) · [Golden Backdrop](https://creatorkit.com/ai-product-photos/jewelry/golden-photo-backdrop) · [Sand](https://creatorkit.com/ai-product-photos/jewelry/sand-background) — ~22 named sahne (en zengin rakip kataloğu); podyum dominant deseni; kum/solid renk karoları.
- [Mokker — Jewellery](https://mokker.ai/jewellery) + sahne sayfaları ([Nature's Elegance](https://mokker.ai/ai-product-photos/nature-s-elegance), [Pure Allure](https://mokker.ai/ai-product-photos/pure-allure), [Timeless Elegance](https://mokker.ai/ai-product-photos/timeless-elegance), [Hearts Entwined](https://mokker.ai/ai-product-photos/hearts-entwined), [Pristine Purity](https://mokker.ai/ai-product-photos/pristine-purity)) — named-preset yapısı; romantik/doğal sahne aileleri.
- [Photta — Gift Box Photography](https://www.photta.app/resources/jewelry-gift-box-photography) · [Lifestyle](https://www.photta.app/resources/jewelry-lifestyle-photography) · [Macro](https://www.photta.app/resources/jewelry-macro-photography) · [Macro AI Guide](https://www.photta.app/blog/jewelry-macro-photography-ai-guide) · [Best AI Tools & Styles 2026](https://www.photta.app/blog/best-ai-product-photography-tools-styles-2026) · [Traditional vs AI](https://www.photta.app/blog/traditional-vs-ai-jewelry-photography-shopify-etsy) — Hediye Kutusu named sahnesi; levitasyon trendi; golden-hour; sert gölge.
- [SellerPic — Top 10 Background Trends](https://www.sellerpic.ai/blog/top-10-jewelry-photography-background-trends) · [Try-on Jewelry](https://www.sellerpic.ai/tools/virtual-try-on-jewelry) · [Ring Try-on](https://www.sellerpic.ai/tools/virtual-ring-try-on) · [BG Replacer](https://www.sellerpic.ai/tools/background-replacer) — duotone gradyan; ayna/akrilik; yeşillik-bokeh; on-model/try-on rakip standardı (bizde yasak — dürüst not).
- [FormaNova — AI Jewelry Benchmark](https://formanova.ai/blog/2026-06-13-ai-jewelry-photography-benchmark/) · [AI Comparison](https://formanova.ai/blog/ai-jewelry-photography-comparison/) — hata taksonomisi (ölçek %27/sadakat %21/kimlik %16); "az ama kuyum-doğrulanmış" katalog felsefesi; floating-kolye anti-pattern.
- [Photoroom — Jewelry Product Photography](https://www.photoroom.com/blog/jewelry-product-photography) · [Jewelry Ecommerce](https://www.photoroom.com/blog/jewelry-photography-ecommerce) · [Backgrounds](https://www.photoroom.com/blog/product-photography-backgrounds) · [AI Prompts](https://www.photoroom.com/blog/create-ai-prompts) · [Batch Edit Help](https://help.photoroom.com/en/articles/8037837-batch-edit-with-ai-backgrounds-and-ai-shadows-on-the-web) — 1000+ satıcı pratiği; AI gölge/zemin araç deseni.
- [Flair — Jewelry Features](https://flair.ai/product-category-features/jewelry) — şablon-tabanlı rakip deseni.
- [Claid — AI Product Photo Tools](https://claid.ai/blog/article/ai-product-photo-tools) · [Jewelry Photos](https://claid.ai/blog/article/jewelry-photos) — podyum/kaide; araç karşılaştırması.
- [Mintly — AI Jewelry Images](https://www.trymintly.com/blogs/using-ai-to-generate-jewelry-images) — kuyum-dikey rakip.
- [ZMO — Background](https://www.zmo.ai/imgcreator/background) — genel arka plan aracı kataloğu.
- [Pixelcut — 9 Jewelry Props](https://www.pixelcut.ai/learn/9-jewelry-photography-props-you-need-to-try) — prop havuzu dili (seramik tabak, kitap, kadife).

### 7.4 Sahne-kapsam taraması — gerçek dünya & 2026 trendleri (§5.5'in 2. boşluk analizi)

- [Felix Gaertner — Luxury Product Photography Trends 2026](https://felixgaertner.com/luxury-product-photography-trends-2026/) — sert yönlü ışık + açısal gölge (#1 trend); bilinçli levitasyon/akrilik riser; traverten/plaster.
- [Dreamstime — 2026 Background Trends](https://www.dreamstime.com/blog/trends-background-stock-photography-minimalism-texture-color-2026-76941) — mat taş/traverten dokusu; minimalizm.
- [Color Experts — Product Photography Trends](https://www.colorexpertsbd.com/blog/product-photography-trends/) — cesur renk/jel; sert gölge editoryal.
- [BrandVM — Tiffany Blue Box Marketing](https://www.brandvm.com/post/the-marketing-tiffany-blue-box) · [Wallpaper — Tiffany Campaign](https://www.wallpaper.com/watches-jewellery/tiffany-and-co-campaign-nods-to-theatrical-history) — marka-rengi color-drench deseni (Cesur Renk Bloğu karosunun gerekçesi).
- [GemFind — Jewelry Photography Tips](https://gemfind.com/blogs/digital-marketing/jewelry-product-photography-tips) — kuru botanik/lavanta prop; golden-hour.
- [ProductAI — 9 Jewelry Props](https://www.productai.photo/blog/9-jewelry-photography-props-you-need-to-try-for-cleaner-more-premium-images) · [Lifestyle Jewelry Guide](https://www.productai.photo/blog/lifestyle-jewelry-photography-the-ultimate-guide-to-creating-stunning-visual-stories-that-sell) — seramik tabak/vanity ritüeli; levitasyon.
- [PhotoTechnoLabs — Props for Beginners](https://www.phototechnolabs.com/jewelry-photography-props-for-beginners/) — tabak/vanity prop havuzu.

### 7.5 Prompt/varyasyon/araç-tasarımı desenleri

- [Nightjar — Prompt Patterns](https://nightjar.so/blog/prompt-patterns-realistic-ai-product-photos) · [Consistent AI Guide](https://nightjar.so/blog/consistent-ai-product-photography-guide) · [Photography Styles / Brand Aesthetic](https://nightjar.so/blog/photography-styles-build-consistent-brand-aesthetic-with-ai) · [A/B Testing Images](https://nightjar.so/blog/how-to-ab-test-product-images-and-what-weve-learned) · [Ultimate Guide](https://nightjar.so/blog/ultimate-guide-ai-product-photography) — Recipe nesnesi (Custom Directions dahil) saklama deseni; seed "kırılgan"; Consistent-mod tasarımı.
- [rephrase-it — Best Prompts for AI Product Photography](https://rephrase-it.com/blog/best-prompts-for-ai-product-photography-packshots-lifestyle-) — packshot/lifestyle prompt kalıpları.
- [Masonry — AI Jewelry Product Photography](https://masonry.so/blog/ai-jewelry-product-photography) — GIGO (girdi kalitesi tavanı).
- [LightX — Jewelry Ad Prompt Ideas](https://www.lightxeditor.com/blog/jewelry-ad-prompt-ideas/) · [Visual Watermark — 8 Creative Ideas](https://www.visualwatermark.com/blog/8-creative-jewelry-photography-ideas/) — sahne fikri havuzu (ikincil).

### 7.6 Model sıralama & kanal spesifikasyonları

- [arena.ai — Single-Image Edit](https://arena.ai/leaderboard/image-edit) · [Multi-Image Edit](https://arena.ai/leaderboard/image-edit/multi-image-edit) · [Artificial Analysis — Editing](https://artificialanalysis.ai/image/leaderboard/editing) — §6 sıraları (tercih Elo'su — kimlik DEĞİL).
- fal model sayfaları — §6 tablosundaki her satırın canlı fiyat/spec linki (tabloda inline).
- [digitalapplied — Social Media Sizes 2026](https://www.digitalapplied.com/blog/social-media-image-sizes-2026-every-platform) · [Buffer — Instagram Sizes](https://buffer.com/resources/instagram-image-size/) · [Hootsuite — Image Sizes](https://blog.hootsuite.com/social-media-image-sizes-guide/) — 4:5 feed default; Story 1080×1920 güvenli merkez; kare düşüşte.

### 7.7 Girdi-çekim tamamlayıcıları (eski listeden doğrulananlar)

- [COLBOR — Lighting Guide](https://www.colborlight.com/blogs/articles/jewelry-photography-lighting-guide) · [Photigy — 3 Lighting Setups](https://www.photigy.com/school/jewelry-photography-3-lighting-setups-for-your-inspiration/) · [prontoshoot — Macro Guide](https://prontoshoot.com/blog/jewelry-macro-photography-guide-2026) · [B&H — Macro Tips](https://www.bhphotovideo.com/explora/photography/tips-and-solutions/macro-week-tips-for-photographing-jewelry) · [lenflash — Ecommerce Jewelry](https://lenflash.com/blog/ecommerce_jewelry_photography.html) · [Adorama — How to Photograph Jewelry](https://www.adorama.com/alc/how-to-photograph-jewelry/) — §3 çekim tekniği detayları (f-stop, focus stacking, softbox kurulumları).

---

### 7.8 Katalog v2 kanıt turu (2026-07-06 — poz/sahne-kartı havuzlarının kaynağı)

Üç turlu tarama (tam döküm + 25 incelenen Pexels karesinin ID listesi:
`docs/superpowers/specs/2026-07-06-scene-catalog-v2-evidence.md`):
- Squareshot (tip-başına açılar) · Photta gift-box (18 kutu düzeni) · Photta flat-lay · Photta 2026 ideas ·
  Photoroom 1000+ satıcı anketi (%82 karma stil; alıcı 8-12 görsel) · SellerPic necklace · Picsera rings/earrings
  (PDP dik-düzgün konvansiyonu) · Ganoksin posing-rings · Welpix styling · Shopify (PDP'de prop minimal) ·
  Felix Gaertner 2026 · LenFlash kampanya analizi (Georg Jensen monokrom/chiaroscuro) · Chrono24 (saat — kuyum
  genellemesi YAPILMAZ, 2. turda düzeltildi).
- Güzellik kanıtı (3. tur): Timothy Hogan styling rehberi (5 amatörlük hatası → kart yazım kuralları) ·
  ImageExpert/Cartier ("yansımalı siyahta bileklik, sıfır prop") · Katerina Perez (editoryal bağlam).
- Rakip envanterleri: CreatorKit 22 adlı sahne · Pebblely 12 örnek/40+ tema.

## 8. Bakım Kuralları

- **Çeyreklik model/fiyat denetimi:** sıra otoritesi = bağımsız arenalar (A/M/AA); fal sayfası = fiyat/spec gerçeği.
  Üretici blogu tek başına kanıt değil. Her fal linki açılıp 200 teyit edilir; her fiyat canlı fal sayfasından
  KuyumSmart I/O ölçüsünde yazılır.
- **Kanıt disiplini korunur:** yeni yaratıcı kural `(n/22)` sayımına yeni kaynak ekleyerek ya da `(kaynak)` etiketiyle
  girer; etiketsiz kural kabul edilmez.
- **Yaratıcı kararlar kendi feedback verimizle doğrulanır** (favori/indir/ürüne-bağla + kazanan-varyasyon istatistiği);
  dış kaynak yalnız başlangıç gerekçesidir.
- **Ne zaman güncellenir:** yeni model · fal fiyat değişimi · arena sıra kayması · feedback'in gösterdiği yeni desen ·
  A/B-1 (cutout) ve A/B-2 (model) sonuçları.

### Kavram Sözlüğü
- **Fidelity (sadakat):** AI çıktısının yüklenen gerçek ürüne bağlılığı. Düşük = "benzer ama farklı" ürün (iade sebebi).
- **Reference-guided edit:** Ürünü referans + prompt verip modele tüm görseli yeniden render ettirme.
- **CreativeBrief:** Prompt'tan önce gelen yapılandırılmış yaratıcı karar — yön + planlar (`CreativeScenePlan[]`) + kanal + tip + **metal rengi** + kullanıcı yönü (§5.1). Prompt bunun render'ı.
- **CreativeDirection (yaratıcı yön):** Modelin her üretimde yeniden yorumladığı gevşek "dünya" cümlesi — donmuş sahne değil, ama her zaman **somut bir sunumu** adlandırır (§5.5; 10 yön + gizli auto).
- **`ICreativeSetPlanner` / `CreativeScenePlan`:** Job başına tek çağrıda tüm varyasyonları kaynak görselle birlikte planlayan vision LLM seam'i (Claude Haiku 4.5) + ürettiği yapılandırılmış yaratıcı katman (concept/surface/composition/lighting/colorRelation/propApproach) — set-seviyesi çeşitliliğin kaynağı (§5.3; eski sabit `VariationIntent` — Commercial/Editorial/AlternativeComposition/Bold — 2026-07-25'te bununla değiştirildi, kamera dikte etmez). Aynı çağrı, aynı gün eklenen **planlayıcı v2** ile ürünün `jewelryType`'ını ve `metalColour`'ını da tespit eder (§5.2).
- **`MetalColour`:** Ürünün metal ton ailesi (`YellowGold`/`WhiteGold`/`RoseGold`/`TwoTone`/`Other`/`Unknown`) — planlayıcının tespit ettiği, `system_prompt`'a pozitif bir kilit olarak eklenen, hiç saklanmayan (transient) bir alan (§5.2).
- **`AngleFreedom`:** Açı için kod-sahipli bütçe (`SourceClose`/`Subtle`) — planlayıcı değil, kod atar; "çapa, hapishane değil" (§5.6).
- **RenderRecipe:** Bir varyasyonun saklanan "görünümü" — yön anahtarı + `CreativeScenePlan` + `AngleFreedom` + **kullanıcı yönü** (reproduce'in kaynağı; §5.6).
- **Ground truth:** Korunması gereken asıl veri = yüklenen ürün fotoğrafı.
- **MP / 1K-2K-4K:** 1K≈1024px (~1 MP), 2K≈2048px (~4 MP), 4K≈4096px (~8 MP).

### İlgili Dokümanlar
[AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) · [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md)
