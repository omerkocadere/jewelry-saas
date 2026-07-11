# AI Kuyum Görsel Üretim Playbook'u

> **Ne bu doküman:** KuyumSmart AI Studio'nun ürettiği görselin **standardı** — sistem buna göre kurulur, her değişiklik
> buna göre yargılanır. Kanıt tabanı, girdi çekimi, vendor prompt reçetesi, yaratıcı standart (ürün tipi, kompozisyon
> rolleri, sahne kataloğu, iki-mod varyasyon, kimlik-kilit) ve model seçimi tek referansta toplanır.
> **İmplementasyon:** [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) (kredi, pipeline, entity, composer sınıfları, config).
> **Bugünkü model önerisi:** **Nano Banana 2** (sosyal + premium). Gerekçe: §6 tablosu.
> **Son güncelleme:** 2026-07-09 (sahne-sahipli yerleşim havuzu — Levitasyon/Su tip yerleşimi yerine kendi
> yerleşim kartlarını taşır, §5.5; temas-gölgesi cümlesi ışık-nötr. **v2** kanıt tabanı: 2026-07-02, sıfırdan kuruldu).

Bölümler: **0** Kanıt tabanı nasıl kuruldu · **1** Fotoğraf konsensüsü (n=22) · **2** Nasıl çalışıyor ·
**3** Girdi: kuyumcunun fotoğrafı · **4** Vendor prompt reçetesi · **5** Yaratıcı standart v2 ·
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
| **Yansıma kontrolü** | **16/22** | Kuyum fotoğrafının **1 numaralı zorluğu**; "controlled reflections" her prompt'ta |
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

Arka planı silinmiş ürün **tek referans** olarak modele verilir + sahne prompt'u; model **tüm görseli (ürün dahil)
yeniden render eder.** Ürün yeniden render edildiği için sahnenin yansımasını üstüne alır — güzelliğin kaynağı da,
kimlik riskinin kaynağı da bu. Kod: [FalAiImageProvider.cs](../src/backend/Infrastructure/Services/AiStudio/FalAiImageProvider.cs),
model-başına istek profilleri [FalEditModels.cs](../src/backend/Infrastructure/Services/AiStudio/FalEditModels.cs).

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
**Karar: BiRefNet kalır** — temiz girdide zararsız, dağınık girdide direkt yolun sert kırılganlığına karşı sigorta;
kaldırmak tek config anahtarı (`SkipBackgroundRemoval`), yeni veri gelirse anında dönülür. Asıl ders **girdi
kalitesi belirleyici** (§3 girdi rehberi + Faz 4 upload-kırpma önerisi + Faz 5 VLM cutout-QA).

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
şablonu (§5.4) satır satır buradan türetilmiştir.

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

## 5. Yaratıcı Standart v2

Çekirdek ilke değişmedi: **önce yapılandırılmış sahne kararı (SceneBrief), sonra prompt.** Prompt string merkezde
değildir; SceneBrief'in deterministik render'ıdır ve karar asset provenance'ında saklanır (feedback analizi için).

### 5.1 SceneBrief v2

```json
{
  "jewelryType": "Necklace",
  "channel": "InstagramFeed",
  "mode": "Explore",
  "sceneFamily": "gift-box",
  "role": "Main",
  "recipe": { "scene": "gift-box",
              "placement": "draped over the edge of a raised element of the scene",
              "lighting": "soft, diffused studio light … (çekilen ışık cümlesi aynen)",
              "palette": "in a champagne-and-ivory palette",
              "props": "styled with a single white flower resting beside the box",
              "userDirection": null },
  "userDirection": null
}
```

> Recipe alanları **RecipeV2 ile birebir aynıdır** (scene + placement + lighting + palette + props +
> userDirection — §5.6); ışık ayrı bir istek alanı değil, recipe'ye çekilip pinlenen cümledir (katalog v2).

### 5.2 Ürün tipi belirleyicidir

`JewelryType` = **Ring · Necklace · Earring · Bracelet · Set** (+ `Unknown` fallback — tip bilinmiyorsa tip-nötr
güvenli prompt). Ürün yolunda Category-map bedava; upload'da opsiyonel ucuz VLM classify. Tip başına bilgi:

Poz havuzları katalog v2'de (2026-07-06) üç turlu kanıt taramasıyla yeniden yazıldı — kanıt raporu:
`docs/superpowers/specs/2026-07-06-scene-catalog-v2-evidence.md` §1. Kural: **her satır ayrı bir fotoğraf**,
açı/sıfat varyantı ikinci satır olamaz. Kanal nüansı (kanıt §7.1): beyaz-stüdyo/PDP dünyasında dik-düzgün poz
konvansiyondur, yaşam-tarzı/editoryal karelerde yatık/yaslı/drape hâkimdir — havuz iki dünyayı da taşır.

| Tip | Poz havuzu (v2) | Koruma listesi eki |
|---|---|---|
| **Ring** (6) | yatık (taş okunur) · dik 3/4 · alçağa 45° yaslı · dik elemana yaslı (editoryal) · profil · tam tepeden tabla | prong yapısı, band form/kalınlık |
| **Necklace** (5) | S-kıvrımı serili · yükseltiden drape (zincir akar) · tam çember pandantif merkez · asılı · büst | zincir baklası, kapama, pandantif form |
| **Earring** (4) | simetrik çift · asılı çift (hareket) · asimetrik (biri dik, eşi yatık) · risere yaslı çift | çift aynılığı, post/kanca |
| **Bracelet** (4) | doğal oval (kapama okunur) · açık serili (düz/hafif kavis) · kenarında dik daire · forma drape | halka deseni, en/kalınlık profili |
| **Set** (4) | dengeli üçgen · temiz sıra · çember-çerçeve (kolye çember, parçalar içinde) · kademeli (kolye yükseltiden sarkar) | her parçanın kendi kimliği |

Eski "anti-pattern: tamamen düz-yatık (yüzük)" hükmü v2 kanıtıyla ÇÜRÜDÜ — yatık yüzük, yaşam-tarzı karelerinin
ana pozudur (görsel kanıt 4/8 yüzük karesi); dik-düzgün poz PDP bağlamına özgüdür. Sahneye-özel pozlar (kutu
yastığında, kapta toplanmış) poz havuzuna değil ilgili karonun sahne kartlarına gömülüdür.

### 5.3 Kompozisyon rolleri (Framing'in yerine)

Eski `JewelryFraming` ekseni (Hero/FlatLay/Macro/Floating) kaldırıldı — **Floating üretimden çıktı** (bağlamsız
süzülme = "floating jewelry syndrome"; bilinçli Levitasyon yalnız kullanıcı-seçimli sahne karosu, §5.5). Yerine
**kompozisyon rolleri** (picupmedia 7-tür + GIA/Nikon açı nüansları):

| Rol | Ne | Optik dili |
|---|---|---|
| **Main** | Ana satış karesi — tip-default sunum | "85mm, f/4", ürün kadranın %50-70'i |
| **Detail** | Taş/işçilik makrosu | "100mm macro, f/8"; taşlıysa sparkle aksanı (3/22) |
| **Styled** | Sahne/prop ağırlıklı editoryal | geniş kadraj, negatif alan, ≤3 prop (JCK) |
| **TopDown** | Boyutlu tepeden flat-lay (v2, kanıt §2: adanmış rehberler + 25 karenin 5'i) | tam tepeden; yükselti + doku + kontrollü gölgeyle BOYUTLU — düz-cansız seriliş yasak (Hogan) |

**Scale v2'de emekli edildi** (2026-07-06): Main'in %90 kopyasıydı; "true real-world size" güvencesi zaten her
prompt'ta cümle olarak yaşıyor. Auto dağılımı kanala göre (satış yüzeyleri Main+Detail önde, sosyal Styled önde,
TopDown sosyal/e-ticarette orta sırada, 9:16 Story'de sonda); kullanıcı rolü pinleyebilir.

### 5.4 Prompt şablonu — vendor-hizalı (3-5 cümle)

```
1. FİİL+SAHNE:   "Replace the background/scene behind the [type] with
                  [SceneFamily'nin somut sahne cümlesi + recipe çekilişleri]."
2. KORUMA (ÖNde): "Keep the [type] completely unchanged — preserve its exact metal
                  colour, stone count and layout, prong/clasp structure, proportions,
                  thickness, engraving, texture and reflections." (+tip eki, §5.2)
3. YERLEŞİM+ÖLÇEK: tip-default sunum + "at its true real-world size" + temas gölgesi
                  + opak keskin / şeffaf alçak-açı [Nikon]
4. IŞIK+KAMERA:  "soft diffused studio light [18/22], the metal's true colour
                  preserved [13/22], controlled reflections [16/22]"
                  + taşlıysa "a small directed accent light adding crisp sparkle
                  to the stones" [3/22] + rol optiği (§5.3) + kanal kompozisyonu
5. [USER]:       sanitize edilmiş serbest metin (varsa)
6. KISA TEKRAR:  "Do not add text, logos, people or hands; do not alter the product."
```

Canlı insan/el **yasak** (ürün kararı); büst/stand/tabak **serbest** (placement opsiyonu). Yazı/logo yasağı kanıtlı:
AI'ın ürettiği metin bozuk çıkar ("LAGLLLA" vakası — referans görsel incelemesi).

### 5.5 Sahne kataloğu — 2 eksen + placement

Katalog iki boşluk analizinden geçti: **rakip fiilî katalogları** (8 aracın shipped sahneleri; en zengini CreatorKit
~22 named, podyum-ağırlıklı; FormaNova felsefesi "az ama kuyum-doğrulanmış") + **gerçek dünya** (maison/DTC/Etsy +
2026 trendleri). Yapısal ders: **zemin ≠ ışık-ruhu** → iki ayrı eksen. Atılan: Buz (0/8 araç, 0 gerçek-dünya).

**Eksen 1 — Sahne karoları (26, DÜZ grid; her zaman görünür serbest metin kutusu yanında).** Düz karo grid + serbest
metin evrenseldir — incelenen hiçbir araçta nested grup yok. Her karo bir **SceneFamily**dir:
`{Key, ad, somut sahne cümlesi, prop havuzu, palet, kısa avoid, önerilen kanallar, uyumlu ışık modları,
opsiyonel sahne-sahipli yerleşim havuzu}` — DB-driven.

| Grup | Karolar (kanıt) |
|---|---|
| *Stüdyo/renk* | Beyaz Stüdyo (8/8 araç) · Gradyan Sweep (nötr gri + duotone: navy→gümüş, rose-gold→krem) (Ganoksin; SellerPic) · Siyah/Koyu Kontrast (4-6/8; GIA açık-ton-koyu-zemin) · **Cesur Renk Bloğu** (doygun jewel-tone; marka-rengi girişiyle Tiffany-Blue color-drench deseni) (CreatorKit 7 solid; BrandVM/Wallpaper) · Pastel Renk (3/8) |
| *Premium yüzey* | Mermer (6/8) · **Podyum/Kaide** (CreatorKit dominant desen; Claid) · Kadife (siyah/bordo/gece mavisi) (4/8) · İpek/Saten (3/8) · **Traverten/Plaster mat taş** (2026 trendi: Dreamstime, Felix Gaertner) · Ayna/Siyah Akrilik Yansıma (SellerPic; CreatorKit) |
| *Doğal* | Ahşap (6/8) · Mat Taş/Kaya (3/8) · Kum/Bej (2/8; CreatorKit sand) · Yeşillik/Bokeh (2/8; SellerPic) · Taze Çiçek (2/8 + 4 metin kaynağı) · Kuru Botanik (GemFind lavanta) · Su Dalgası (Pebblely; Photta) |
| *Bağlam (insansız)* | **Hediye Kutusu** (5 metin kaynağı; Photta named; hediye bağlamı ödeme istekliliğini artırır) · Seramik Tabak/Vanity ritüeli (ProductAI; PhotoTechnoLabs) · Vitrin/Butik cam rafı (CreatorKit shopwindow) · **Levitasyon/Akrilik Riser** (sert gölgeli editoryal — kullanıcı SEÇER, default asla) (2026 trendi: Photta, Felix Gaertner, ProductAI) |
| *Sezonluk* | Sevgililer · Yılbaşı/Kış · Anneler Günü (bahar-çiçeği görsel dili) · Düğün/Gelin — **rakipsiz farklılaşma:** hiçbir rakip bunları named preset sunmuyor (0/8); Türk kuyum satış takvimi için first-class |

**Eksen 2 — Işık Modu (sahne üstü modifier, 3 seçenek):**
- **Yumuşak Stüdyo** (default) (18/22)
- **Sert Gölge editoryal** (2026'nın 1 numaralı trendi — Photta, Squareshot, Color Experts)
- **Golden Hour sıcak** (Photta; GemFind)

**Placement (tip-bazlı):** büst / stand / dik / drape / tabak — §5.2 default'ları, kullanıcı değiştirebilir.
İstisna: yerleşimi sahnenin KENDİSİ olan karolar (Levitasyon = süzülme, Su = suyun üstünde kuru taş sahne)
kendi **sahne-sahipli yerleşim havuzunu** taşır ve tip havuzunun yerine o geçer — tip havuzunun "zeminde düz"
pozu bu sahnelerin cümlesiyle çelişirdi; temas-gölgesi cümlesi de bu karolarda yerleşim kartına bırakılır (2026-07-09).

**Dürüst kapsam notu:** rakiplerin en yaygın kuyum-özel özelliği **on-model/try-on** (SellerPic, Mokker vd.) — bizde
**bilinçli yasak** (ürün-only kararı); ikamesi büst/stand/dik form + ölçek bağlamıdır. İkinci boşluk: **görselden-sahne-al**
(image reference) — bilinçli ertelendi ([AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §12).

### 5.6 İki-mod varyasyon + job-bazlı çekiliş

Bir karo tek sahne değil, **sahne ailesidir** — içindeki havuzlardan (prop, palet, ışık, yerleşim) her
job'da farklı kombinasyon çekilir:

| | **Consistent** (katalog) | **Explore** (sosyal / keşif — default) |
|---|---|---|
| Sabit | sahne, ışık, palet, prop | ürün kimliği + ailenin çekirdek konsepti |
| Değişir | yalnız açı/kırpma | prop / kamera mesafesi / palet — **distinct-draw**, varyasyon başına somut tek fark |
| Amaç | ürünü karşılaştır, seri tutarlılığı | dikkat çek, feed tekdüzeleşmesin |

Recipe örnekleme tohumu **job-bazlıdır**: `StableSeed($"{scene.Key}:{job.Id}") + i`. Bu model-seed'i değil (o yok, §4.5),
**SEÇİM çeşitliliğinin** tohumudur — eski sistemin "tohum preset adına kilitli → herkes sonsuza dek aynı kombinasyon"
hatasını kökten çözer. Pebblely'nin "similar vs varied" ikilisi bu modelin sahadaki karşılığıdır.

**Recipe-reuse ("bu tarzda üret"):** RecipeV2, **UserDirection dahil** her anlamlı boyutu saklar
(scene+placement+lighting+palette+props+userDirection+version) (Nightjar Recipe deseni). Reproduce bu boyutları pinler;
kanal/rol yeni job'dan gelir. Ham `ComposedPrompt` replay reddedildi (2000-char truncate + şablon evrimi); v1 JSON
geriye-uyumlu okunur.

### 5.7 Kanonik hedef görseller (altın test setinin ilk kartları)

> **Kanonik örnek #1 (kullanıcı referans görseli):** pavé yonca kolye, krem kadife kutunun ÜSTÜNE drape, şampanya ipek
> zemin, tek beyaz çiçek, sıcak yumuşak ışık, monokrom krem palet. Eski 12-preset mimarisi bunu **üretemezdi**
> (kutu/çiçek/ipek üç ayrı preset'te kilitliydi); yeni modelde tek karo üretir: **Hediye Kutusu** ailesi (ipek zemin +
> çiçek prop havuzdan) × Yumuşak Stüdyo ışık × "kolye kutu üstüne drape" placement.

Altın test seti ayrıca: 5 tip × 4 sahne × 2 mod — kolye doğal drape, yüzük açılı, ölçek makul, floating/canlı insan/yazı
yok, 4 varyasyon gerçekten farklı, iki ayrı job aynı sahnede farklı üretir, reproduce edilen görselin serbest-metin
öğesi (örn. "palmiye") yeni üründe korunur, prompt 3-5 cümle bandında.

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
- **SceneBrief:** Prompt'tan önce gelen yapılandırılmış sahne kararı (§5.1). Prompt bunun render'ı.
- **SceneFamily:** Sahne ailesi karosu — somut sahne cümlesi + prop/palet/mesafe havuzları (§5.5).
- **Kompozisyon rolü:** Main/Detail/Styled/TopDown — bir varyasyonun işlevi (§5.3; Scale v2'de emekli).
- **Consistent / Explore:** İki-mod varyasyon — sabit estetik vs sahne-ekseni keşfi (§5.6).
- **RecipeV2:** Bir varyasyonun saklanan tam tarifi (scene+placement+lighting+palette+props+**userDirection**+version).
- **Ground truth:** Korunması gereken asıl veri = yüklenen ürün fotoğrafı.
- **Distinct-draw:** Explore'da varyasyonlar arası çekilişlerin çakışmamasını garanti eden örnekleme.
- **MP / 1K-2K-4K:** 1K≈1024px (~1 MP), 2K≈2048px (~4 MP), 4K≈4096px (~8 MP).

### İlgili Dokümanlar
[AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) · [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md)
