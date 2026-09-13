# AI Kuyum Görsel Üretim Playbook'u

> **Ne bu doküman:** AI Studio'nun ürettiği görselin **standardı** — sistem buna göre kurulur, her değişiklik
> buna göre yargılanır. Kanıt tabanı, girdi çekimi, vendor prompt reçetesi, yaratıcı standart ve model seçimi.
> **İmplementasyon:** [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) (kredi, pipeline, entity, composer, config).
> **Bugünkü model:** **Nano Banana 2** (`fal-ai/nano-banana-2/edit`, sosyal + premium) — gerekçe §6.
> **Son güncelleme:** 2026-08-17. Tarihçe git log'unda; burada yalnız bugünkü standart yazılıdır.

**Kanıt disiplini:** fotoğraf kuralları `(n/22)` etiketiyle (22 bağımsız fotoğraf kaynağındaki görülme
sayısı), diğer iddialar `(kaynak)` etiketiyle yazılır. **Etiketsiz yaratıcı kural bu dokümana giremez.**
Disiplin iki yönde de çalışır — çürüyen iddialar da kayıtlıdır (örn. "kolyede büst standarttır" düştü:
drape 5/22, büst 2/22 → büst yalnız *opsiyon*).

Bölümler: **0** Rakip haritası & fiyat · **1** Fotoğraf konsensüsü (n=22) · **2** Nasıl çalışıyor ·
**3** Girdi · **4** Vendor prompt reçetesi · **5** Yaratıcı standart · **6** Model tablosu ·
**7** Kaynaklar · **8** Bakım.

---

## 0. Rakip Haritası & Fiyat Gerçeği

**Kuyum-dikey (doğrudan rakip):** [FormaNova](https://formanova.ai/) (tek kamuya açık kuyum benchmark'ı;
"az ama kuyum-doğrulanmış" katalog felsefesi) · [Mintly](https://www.trymintly.com/) ·
[Photta](https://www.photta.app/).

**Genel ürün-foto AI'ları, kuyum kategorisi olan:** [Pebblely](https://pebblely.com/) ·
[CreatorKit](https://creatorkit.com/) (~22 named sahne, en zengin katalog) · [Mokker](https://mokker.ai/) ·
[SellerPic](https://www.sellerpic.ai/) (try-on ağırlıklı) · [Photoroom](https://www.photoroom.com/) ·
[Flair](https://flair.ai/) · [Claid](https://claid.ai/) · [ZMO](https://www.zmo.ai/) ·
[Pixelcut](https://www.pixelcut.ai/).

**Konum farkımız:** (1) görsel aracı değil, kuyum mağaza SaaS'ının **içine gömülü** modül — görsel
envanterdeki üründen tek tıkla üretilip ürüne bağlanır; (2) **kimlik sadakati disiplini** (jenerik
araçların en büyük hata sınıfı — FormaNova: ölçek+sadakat+kimlik = talep hatalarının ~%64'ü);
(3) **sezonluk Türk kuyum takvimi** (0/8 rakipte named preset yok); (4) ürün-only, try-on yarışına
girmiyoruz.

**Fiyat gerçeği:** COGS **$0.06/görsel** — canlı sağlayıcı **kie.ai** (`Provider: KieAi`), 1000 kie kredisi
$5, 2K nano-banana-2 render 12 kredi. Ölçüm de bunu doğruluyor: `AiStudioJob.VendorCredits` üzerinden 57 iş
ortalama 11.3 kie kredisi/kredi. Yukarıdaki tablonun $0.12'si **fal.ai** 2K fiyatıdır — fal canlı değil,
maliyet hesabında kullanılmaz. Kredi perakendemiz $0.20 / $0.15 / $0.12 → **brüt marj %70 / %60 / %50**; ağırlıklı marj ~%55-60 varsayılmalı, alıcı giriş basamağını seçmiyor.
Depolama ve planner bugün sıfır fatura üretiyor; hacimde üretecekler, bu marjların bıraktığı pay odur.
Pebblely perakendesi $19/ay 200 görsel (≈$0.095) — artık COGS'umuzun *üstünde*, yani fiyat rekabeti
mümkün; yine de strateji dikey değer. Maliyet kaldıraçları duruyor: Seedream v5-lite A/B ($0.035),
cutout'un kalkması, print için upscale-asla-regenerate.

---

## 1. Fotoğraf Konsensüsü — n=22

Profesyonel kuyum fotoğrafçılığının 22 bağımsız kaynağından çıkan konsensüs; prompt şablonunun
ışık/kompozisyon dilini bu belirler.

| Kural | Kanıt | Not |
|---|---|---|
| **Yumuşak/difüz ana ışık** | **18/22** | Softbox/ışık çadırı dili; prompt default'u |
| **Yansıma kontrolü** | **16/22** | Kuyum fotoğrafının **1 numaralı zorluğu**; prompt yansımayı yeni sahneye uyarlar, kaynak yansımayı dondurmaz |
| **Doğru beyaz ayarı → metalin GERÇEK rengi** | **13/22** | PetaPixel: "fazla turuncu/soluk altın güveni anında yıkar"; GIA: karışık ışık yasak, TEK tutarlı kaynak |
| Yüzük açılı/dik sunum | 6/22 | Ortery hava-emişli tutucu, SLR Lounge glue-dot |
| Kolye doğal drape/asılı | 5/22 | Büst yalnız 2/22 → büst OPSİYON, default değil |
| Küpe asılı | 4/22 | Çift-düz 2/22 — ikisi de sunulur |
| Temas gölgesi | 4/22 | "floating jewelry syndrome"un panzehiri |
| **Sparkle accent** (taşlı üründe yumuşak-ana + küçük yönlü aksan) | 3/22 | **Kural değil, pro tekniği** |
| Metal-bazlı Kelvin (altın ~3000K / beyaz >5500K) | 2/22 | Azınlık; birincil dil "metalin gerçek rengini koru" (13/22) |

**Tekil-otorite nüansları** (tek kaynaklı ama otorite konunun sahibi):

- Opak parça baştan-sona keskin; şeffaf/yarı-şeffaf taş alçak açıdan aydınlatılır (Nikon).
- Taş **rengi** en iyi tabla dik üstten görünür; açık-tonlu parça koyu zeminde daha iyi okunur (GIA).
- Kompozisyonda **≤3 parça/prop** (JCK).
- Beyazdan-siyaha **gradyan sweep** klasik kuyum zeminidir (Ganoksin).
- Ölçek algısı için el/kısmi manken kullanılır (Shopify, SLR Lounge) — **bizde canlı insan/el yasak**
  (ürün kararı) → ölçek prompt dili ("at its true real-world size") + bağlam nesnesiyle verilir.

---

## 2. Nasıl Çalışıyor

Üç olası teknik var; biz **reference-guided edit** kullanıyoruz:

| Teknik | Ürün pikselleri | Sahne yansıması ürüne işler mi? | Kimlik riski |
|---|---|---|---|
| Compositing (montaj) | %100 kilitli | Hayır → yapay durur | Yok |
| Inpainting (maske) | Çoğunlukla kilitli | Çok az | Düşük |
| **Reference-guided edit** ← bizim | Yeniden render | **Evet** | **Orta** |

Kaynak fotoğraf **tek referans** olarak modele verilir + yön prompt'u; model **tüm görseli (ürün dahil)
yeniden render eder.** Ürün yeniden render edildiği için sahnenin yansımasını üstüne alır — güzelliğin de,
kimlik riskinin de kaynağı bu.

**Kimlik ↔ yansıma dengesinin kaldıraçları** (öncelik sırasıyla): (1) prompt koruma listesi — vendor'ların
kanonik kalıbı, ÖNde + sonda kısa tekrar (§4); (2) referans-rol tekniği (§4.4); (3) kimliği koruyan model
seçimi — liderlik tabloları bunu ölçmez (§6); (4) **girdi kalitesi** — çıktı girdiden iyi olamaz (§3).

**Cutout (arka plan silme) varsayılan KAPALI** (`SkipBackgroundRemoval=true` → doğrudan-gönder). Kapatılma
sebebi **gereksiz görünmesiydi**: A/B-1'de (5 gerçek ürün × 2 yol, aynı prompt+seed, tek fark cutout) 4 temiz
çiftte kalite başa baştı (en dağınık fotoğrafı iki yol da kurtaramadı), yani fazladan bir model çağrısı,
gecikme ve bir hata noktası hiçbir şey kazandırmıyordu. Kod duruyor; gerçekten ihtiyaç doğarsa `false` ile
açılır. **Asıl ders: girdi kalitesi belirleyici** (§3).

**2026-09-13 — cutout'un ihtiyacı sınandı, ihtiyaç çıkmadı; tersine zarar ölçüldü.** Standın render'a
sızması (aşağıda) cutout'la kesilir mi diye A/B edildi: 3 prod kaynağı (halo yüzük + beş taşlı yüzük standda,
üç renkli bilezik masada) × 2 yol × 2 varyasyon; gerçek planlayıcı, NB2, cutout aynı `fal-ai/birefnet/v2`.
Cutout standı sildi ama **standın yarığına giren bandı da götürdü: model 4 yüzük görselinin 3'ünde bandı açık,
kopuk bir halka olarak çizdi**; bilezikte üç ton soldu. Aynı kaynaklarda doğrudan yol + yeni açılış cümlesi
6 görselin hiçbirinde sızıntı vermedi. Kuyumcu ürünü standda çeker; cutout bu yüzden kapalı kalır.

**Girdinin sahnelemesi plana sızıyordu — planner kuralı 11.** Ölçüm: tek kaynak, kuyumcunun kendi tezgâhında
çekilmiş; 3 job / 5 varyasyonun 3'ünde plan kaynağın büst/kaide/paletini kopyaladı — bu doğrudan §1'in kendi
kanıtını çiğniyordu (kolyede doğal drape 5/22, büst 2/22 → büst opsiyon, default değil). Düzeltme kaynağı
silmek değil: `CreativePlannerContract` kuralı 11, girdideki büst/stand/tepsi/el/kumaş/tezgâhı **çekim
aksesuarı** ilan edip plana taşınmasını yasaklıyor — büst yasak değil, yalnız kaynağın yankısı olmaktan çıkıyor.

**Girdinin sahnelemesi görüntüye de sızıyordu — açılış cümlesi.** Kural 11 yalnız planı korur; görsel model
standı pikselden görür. Prod ölçümü (2026-09-10): standlı kaynaklardan üretilen 6 beyaz packshot'un 4'ünde
standın bej zemini ürünün altına gri-bej bir ufuk bandı olarak geldi (469-471, 477 — 469'da standı tutan
parmak bile sol altta leke olarak kaldı); mermer sahnede stand krem kadife bir yastığa dönüştü, yüzük ona
yaslandı ve yastığa göre ölçeklendiği için dev göründü (474-476). Plan 474 da standı "small velvet riser …
cream accents" diye yazmıştı, yani kural 11 o işte tutmadı. Düzeltme açılış cümlesinde, Google'ın edit
kalıbıyla ("Using the provided image of [subject], please remove [element]"): **neyin kaldırılacağı
söylenir** — *"remove whatever the piece was displayed on or held by and the background behind it"* — ve
isim sayılmaz: stand, büst, kart ve el aynı ifadeye girer, sahneye geri çağrılacak bir isim de kalmaz.

**"Or" menüsü cümlede alışveriş listesine dönüyor — görüntü modeli mantıksal OR işletmiyor.** Bir yön cümlesi
*"silk, satin **or** velvet"* gibi bir malzeme menüsü yazınca model üçünü birden sahneye koyuyor (asset 305:
planın üç ekseni de tek malzeme — ipek — seçmişti, karede saten ve kadife **de** vardı). Düzeltme deseni:
kategori cümlede kalır, somut malzeme planın `surface` ekseninde seçilir — o eksen varyasyon başına zaten
ayrışmak zorunda (sözleşme kuralı 2), çeşitlilik katmandan karelere taşınır. `fabric-silk` düzeltildi (bugünkü
cümle: *"one soft fall of draped textile in warm neutral tones"*). Aynı kusur `dark-luxury` (*black stone,
glass or velvet*), `gift-box` (*suede or velvet* + *on its lid, beside the box, or set inside it*),
`marble-stone` (*marble or natural stone*), `natural-organic` (*wood, greenery or raw stone*) cümlelerinde
**hâlâ duruyor** — sıra bunlara henüz gelmedi. Paylaşılan bir kuralla (sahne başına tek-tekstil) düzeltmek
denendi ve **bilerek geri alındı**: 11 yönün 7'si zaten tek-malzemeli, kuralı hepsine bağlamak `gift-box`'ın
süet kutuyu kumaş masada tutmasını, `dark-luxury`'nin kadife fon yanına kadife not koymasını bozardı —
düzeltmenin yeri her yönün **kendi cümlesi**, paylaşılan altyapı değil.

**Cümle bir DEVICE LIST değil bir DÜNYA anlatmalı.** `editorial` satırı dört kez yeniden yazıldı; dördü de
ayrı bir kural bıraktı — yeni bir yön cümlesi yazan bunları okusun:

- **Kompozisyon cümleye yazılmaz** — o planın kendi eksenidir, ve cümle bir *yer* vermezse görüntü
  modelinin kuracak bir şeyi olmaz.
- **Başka bir yönün dünyasını yazma.** İki satır yalnız `SubjectScale`'de ayrılıyorsa biri fazladır.
- **Cihaz üstüne cihaz yığma.** Her biri ölçülmüş bir kusuru tek başına düzeltir, ama toplamları
  planlayıcıya ayrışacak eksen bırakmaz: set dört sahne değil aynı karenin dört çekimi olur.
- **Bir türün tamamını adlandıran kelime modeli o türün merkezine çeker.** "still life" sektörde
  paketshot'u da kapsayan üst kategoridir; "page" mecrayı adlandırır.

Bugünkü cümle: *"a fashion magazine's editorial page under hard raking light"*. "raking" `editorial`'i
`soft-studio`'dan ayıran ölçülmüş tek eksendir — `CreativeDirectionCatalogTests` onu burada, "diffused"i
`soft-studio`'da kilitler. Desenli gölge (gobo, §7.6) cümleden **`Avoid`'a taşındı**, koşullu koruma
olarak: `Avoid` yalnız planlayıcıya görünür, görüntü modeline asla (`DirectionComposerTests` kilitler),
yani koşullu negatif orada güvenlidir — `Sentence`'ta olsaydı model deseni her karede zorunlu sanırdı.

**Scale bilerek `Airy` kaldı** — bir katalog testi onu bu satıra ayırıyor, ama asset 327'de ürünü karenin
~1/5'ine küçültüp boncuk kesimini yumuşatmıştı; tekrarlarsa sıradaki kol tek başına `Scale`.

**Tek tarafa yığılmış boşluk artık mümkün** — `Reframe`'in marj emri kalktı (cümlenin tamamı 2026-09'da silindi, §5.4) ve yerine zıt bir emir
**konmadı**: dergi sayfası ortalanmış da olur bankalanmış da, seçim planın `composition` ekseninindir.
Emrin kalkması 11 yönü bağlamadı, çünkü ifade silinmedi **taşındı** — `ShotBalanced`'a, yani `Balanced`
ölçekli 9 yön modele birebir aynı metni okuyor. `white-packshot` o 9'un içinde **değil**: ölçeği
`Fill`, dolayısıyla `ShotFill`'e gidiyor (bir katalog testi bunu tek başına ona sabitliyor). Onun için
değişen şey bir kayıp değil bir düzelme — eskiden `Reframe`'in "clear even margin on every side" emrini
`ShotFill`'in "only a slim even margin"ıyla birlikte alıyor, yani iki zıt marj emri okuyordu; artık
yalnız kendi ölçeğininkini okuyor. Ölçek zıtlığı (editoryalin diğer yarısı) hâlâ **bilerek
eklenmedi**: onu tutan, her kareyi fotoğrafın bakış açısında tutan açılış cümlesi ve gevşetmek gerçekten 11
yönü birden bağlar.

Render'lar her turda planlara sadıktı — **kusur plan + cümledeydi, planlayıcı motorunda değil.** Doğrulama
bekliyor: henüz dokunulmamış yönlerin (`dark-luxury`, `gift-box`, `marble-stone`, `natural-organic`) aynı
"menü değil dünya" düzeltmesini alması + `editorial` setinin kareleri artık gerçekten farklı kompozisyonda
gelip gelmediği (marj emri kalktığından beri).

**Determinizm gerçeği:** Gemini/Nano Banana ailesinde **seed mimari olarak yoktur** (autoregressive üretim;
Google'ın kendi forumunda sabit-seed'in bile non-deterministik olduğu raporlu). Aynı prompt iki kez
üretilse aynı görüntü çıkmaz. Tutarlılık ihtiyacı **saklı Recipe** (§5.6) + referans-rol tekniğiyle
karşılanır; gerçek seed isteyen A/B adayları Seedream / FLUX.2 / Qwen'dir.

**Drift çaresi:** zincirleme edit'te kimlik bozulursa yama prompt değil **temiz baştan** başlanır (Google
DeepMind) — iterate-edit tasarımının temel deseni.

**Boyut:** girdi **2048 uzun kenar** (`WebpEncoding.SourceMaxDimension`). Çıktı: **tek master üret, kanala
göre bedava küçült** — 4K üretme; baskı gerekirse **piksel upscale** (SeedVR2 ≈1¢, §6), asla yeniden
üretme. Çoklu görsel verilirse model **SON görselin oranını benimser** (Google).

Kod: [QueuedImageProvider.cs](../src/backend/Infrastructure/Services/AiStudio/Providers/QueuedImageProvider.cs)
+ satıcı lehçeleri (`FalAi/`, `KieAi/`) + model profilleri (`IImageModelProfile.cs`).

---

## 3. Girdi: Kuyumcunun Fotoğrafı = Kalite Tavanı

Reference-guided edit'te yüklenen fotoğraf **"ground truth"**tur. **Çıktı girdiden daha iyi olamaz**; eksik
detayı model *uydurur*. Kuyumcu kanal başına ayrı çekim yapmaz — **tek kusursuz master kare** çeker.

Sık kuyum hataları (FormaNova benchmark, 200+ kodlanmış talep): **ölçek %27 · fidelity (benzer ama farklı
ürün) %21 · kimlik %16.** Jenerik modeller geometride kayar — hendeğimiz kısıt sistemi + doğrulama, model
değil.

### 3.1 Kusursuz karenin 7 kuralı

> [!IMPORTANT]
> **Cilalı metal bir AYNADIR.** Kendi rengi yoktur; çevresinde ne varsa onu geri verir. Yani ürünü değil,
> **ürünün gördüğü her şeyi** aydınlatıyorsun. Aşağıdaki 2. ve 3. kurallar bunun sonucu, ve bu ikisi
> zeminden daha belirleyici.

| Kural | Neden | Nasıl |
|---|---|---|
| **Keskin & net** | Bulanık girdi → model prong/taş sayısını uydurur | f/8–f/11, tripod, ISO 100–200; master için focus-stacking |
| **Yumuşak/difüz ana ışık** (18/22) | Sert parlama kimliğe bulaşır | Softbox/ışık çadırı veya tül perdeli pencere, 45°; V-flat ile gölge doldur |
| **Aydan-siyaha TONAL GEÇİŞ** | Difüz ışık tek başına yetmez: **düz** ışık + **düz** zemin = ayna düz bir ton görür, metal gri macuna döner. Metalin parlak görünmesi için görebileceği bir **aydınlık bölge + karanlık bölge** şart | Ürünün bir yanına yakın mesafede **beyaz kart** (geçişi o yaratır), diğer yanına kare dışında **siyah kart/flag** (kenar keskinliğini o geri verir). Telefonla da olur: bir A4 beyaz + bir koyu karton |
| **Taşlıysa küçük yönlü aksan** (3/22 pro) | Metal difüzü sever, taş fire/sparkle için nokta ışık ister | Ana difüzün yanında düşük-açılı vurgu; polarize filtre yansımayı keser |
| **Doğru beyaz dengesi** (13/22) | Yanlış WB → model metal tonunu kaydırır | Tek tutarlı kaynak, karışık ışık yasak; gri kart |
| **Temiz ürün & METALE GÖRE zemin** | Parmak izi/toz çıktıya taşar; **zemin ürünle aynı tonda olursa parça kaybolur** | Ürünü parlat; mat, tek renk, yansımasız zemin — tonu metale göre seç (tablo aşağıda) |
| **Kadrajı DOLDUR** | 2048 uzun-kenar tavanını doldur; ürün karenin küçük bir parçasıysa detay hiç doğmaz | Ürün karenin **ağırlığını** kaplasın, kenarda sadece reframe payı kalsın |

**Zeminin tonu metalin rengine bağlıdır — tek doğru cevap yok:**

Sınır **renk adı değil, doygunluk ve ton.** Açık ve soluk her yüzey geçerlidir — beyaz, kırık beyaz, bej,
kum, açık gri. Yasak olan iki şey var: **canlı/doygun renk** (ayna metale o rengi geçirir ve o renk render'ın
tamamına kilitlenir) ve **parlak/yansıtıcı yüzey**. Kuyumcuyu belirli bir renk aramaya zorlamak yanlış.

| Metal | Zemin | Neden |
|---|---|---|
| **Sarı / rose altın** | Açık ve soluk, beyaz dahil | Sarı altın beyazdan koyu ve sıcak; açık zeminde kendiliğinden ayrışır |
| **Beyaz altın · gümüş · rodyum · platin** | Açık ama **bir tık koyu** — açık grinin koyu ucu | Parlak gümüş, kâğıt beyazının **aynı ton değerinde** — üstünde kenarları ve zincir kaybolur |
| **Karışık / üç renkli** | Nötr açık-orta gri | Hiçbir metale renk sıçratmaz, üçüne de ton farkı bırakır |

> [!IMPORTANT]
> **Antrasit/siyah zemin yalnızca beyaz kartla birlikte önerilir.** Bir kartın gradyanı yoksa koyu zemin
> telefonu pozlamayı açmaya zorlar ve metal patlamış beyaz lekeye döner — ölçülmüş: gün ışığında siyah üstüne
> gümüş. Ve tek başına koyu zemin çamurlaşır, yansımalar karanlıkta kaybolur. Yani koyu zemin **profesyonel
> kurulumun** cevabı, telefonun değil. Uygulama içi rehber (`ai-studio-guide`) bu yüzden kuyumcuya siyahı hiç
> önermiyor: kartı olmayan bir kullanıcıya doğru cevap "açık ve soluk, beyaz altında bir tık koyu"dur.

**Girdi arka planı render'da yerini sahneye bırakır — ama kesilerek değil.** Cutout varsayılan kapalı
(§2), yani kare modele olduğu gibi gider ve zeminin rengiyle parlaklığı çıktıya sızabilir. Zeminin tek
görevi ürünü **temiz ve renk-nötr** vermek; güzel olması gerekmez. Kaçın: desenli yüzey, renkli zemin
(metale renk sıçratır), parlak/yansıtıcı yüzey.

> [!WARNING]
> **Ölçülmüş hata — beyaz altın kar tanesi kolye, açık gri zemin, düz ışık.** Sonuç: metal gri macun,
> zincir zeminde kaybolmuş, mil grain boncukları yumuşak, ürün karenin ~%10'u. Dört kural birden ihlal:
> tonal geçiş yok (3), zemin metalle aynı tonda (6), kadraj boş (7), asılı çekimde salınım netliği
> düşürmüş (§3.2). Zemini koyulaştırmak tek başına **yetmezdi** — asıl eksik beyaz karttı.

### 3.2 Ürün tipine göre en iyi çekim açısı

| Tip | En iyi girdi açısı | Kanıt |
|---|---|---|
| **Yüzük** | Hafif üstten / açılı 45°; düz desen için top-down | (6/22) |
| **Kolye** | Doğal drape ya da düz karşıdan; pandantif 3/4 | (5/22) |
| **Küpe** | Asılı (tek ince telle) ya da simetrik çift-düz | (4/22 · 2/22) |
| **Bilezik/kelepçe** | Doğal kavis/yarım-daire ya da top-down düz kavis | (hedefli tarama) |
| **Evrensel hero** | **45°** — derinlik + en iyi yansıma/sparkle | (çıkarım) |

> [!NOTE]
> **Bu tablo öneridir, kural değil — ve kuyumcuya kural olarak sunulmamalı.** Dik çekilmiş bir yüzük tek taşın
> klasik hero karesidir; taşı ve montürü tam karşıdan verir, karşılığında gövdeyi göstermez. Asılı kolye de
> meşru ve yaygın bir karedir. Hiçbir açı boru hattını bozmaz.
>
> Kuyumcunun bilmesi gereken **tek** şey, açının **kalıcı** olduğu: composer her kareyi ürünün kendi
> fotoğrafına çapalar ve fotoğrafın göstermediği tarafı uydurmaz, yani seçilen açı o ürünün bütün
> görsellerinde aynı kalır ve bir yeri gizleyen açı gizli kalır. Uygulama içi rehber (`ai-studio-guide`) bu
> yüzden tip bazında açı **yazmıyor**: sonucu söylüyor, seçimi kuyumcuya bırakıyor, 45°'yi yalnızca fikri
> olmayan için varsayılan olarak öneriyor.
>
> Asılı çekimin tek pratik riski netlik ve kadraj: salınan parça yumuşar, zincir kareyi boydan boya bölerek
> ürüne kalan alanı yer. Çaresi "asma" değil — **durmasını bekle ve yakın çek.**

**Kanal başına ayrı çekim gerekmez.** Tek master → AI aspect + bedava küçültme her kanalı üretir.
**4:5 dikey Instagram default'udur**; Story/Reels 1080×1920, güvenli merkez 1080×1350. Master'ı **merkezli
ve kenarda payla** çek — 9:16 ↔ 16:9 reframe için nefes alanı gerekir.

---

## 4. Vendor Prompt Reçetesi

Kullandığımız modellerin **üreticilerinin kendi dokümanları** — prompt mimarisinde en yüksek otorite.
Composer'ın şablonu (§5.4) satır satır buradan türetilmiştir.

**4.1 Uzunluk & anlatım.** fal: "tatlı nokta **1-3 açıklayıcı cümle**; aşırı uzun prompt öğeleri
deprioritize eder." Google: "sahneyi **ANLAT**, kelime listeleme"; edit'e **güçlü fiille başla**; 5-slot
yapı (Subject / Action / Setting / Composition / Style). Bizim hedef: **3-5 cümle**.

**4.2 Kimlik koruması — kanonik kalıp.** Google: *"Ensure that the features of (X) remain completely
unchanged"* + neyi aynen koruyacağını **açıkça** söyle. fal: neyi değiştireceğini VE koruyacağını
**birlikte** tarif et. OpenAI: koruma listesini **her turda tekrarla**. Sıra mutabakatı (FLUX "önce gelen
önemli" + OpenAI "sonda ama tekrarlı") → **bizim düzen: fiil → koruma listesi ÖNde → sonda kısa tekrar.**

**4.3 Negatif ifade.** Gemini/FLUX **pozitif ifade** ister ("no cars" değil "empty street"); OpenAI aykırı
olarak kısa yasak listesi önerir. Motorumuz Gemini ailesi → **pozitif çerçeve ana kaldıraç** + tek kısa
"Do not..." cümlesi düşük-riskli ek.

**4.4 Referans-rol tekniği.** Üründen isim/rolle bahset: *"the ring in the first image"*. Gemini 3.1 Flash
referans bütçesi: 10 obje + 4 karakter + 3 stil referansı.

**4.5 Seed gerçeği.** `seed` alanı fal'ın nano-banana-2/edit **şemasında VAR** — gönderilmesi geçersiz
değil, kod göndermeye devam ediyor (provenance + best-effort). Ama altta yatan Gemini ailesi determinizm
**garantisi vermez** → bu motorda determinizm YOK sayılır; "kırılgan seed" yerine **yapılandırılmış
Recipe** tutarlılığın tek mekanizmasıdır.

---

## 5. Yaratıcı Standart

Çekirdek ilke: **önce yapılandırılmış yaratıcı karar (yön + plan), sonra prompt.** Prompt string merkezde
değildir; `CreativeBrief`'in deterministik render'ıdır ve karar asset provenance'ında saklanır.
İmplementasyon: [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §5.

### 5.1 Karar nesnesi — `CreativeBrief` + `RenderRecipe`

Composer'ın okuduğu karar: **yaratıcı yön** (gevşek dünya cümlesi + avoid) + kanal + ürün tipi + kullanıcı
serbest metni + **planlayıcının ürettiği `CreativeScenePlan[]`** (§5.3). Bakış açısı karar nesnesinde yok — her
render'da fotoğrafınkidir (§5.6). Somut sahne (prop / palet / ışık / kompozisyon) **prompt'a elle yazılmaz — plan LLM'den
gelir, kompozisyona kod çevirir.** Saklanan görünüm (`RenderRecipe`):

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
  "userDirection": null
}
```

> `RenderRecipe` yalnız yön anahtarı + plan + kullanıcı yönü taşır (reproduce'in kaynağı); kanal saklanmaz,
> yeni job'dan gelir. 2026-09 öncesi reçetelerde bir de `"angle"` alanı vardır (kaldırılan açı bütçesi);
> okurken yok sayılır, geçmiş olarak JSON'da kalır.

### 5.2 Ürün tipi + metal rengi belirleyicidir

`JewelryType` = **Ring · Necklace · Earring · Bracelet · Set** (+ `Unknown` fallback → tip-nötr güvenli
kilit). **Kullanıcı elle seçmez** — tip **kategori-öncelikli** çözülür: ürün yolunda Category-map bedava
(`JewelryTypeResolver.FromCategoryCode`); upload yolunda `Unknown` başlar ve planlayıcının **tek vision
çağrısının** kendi tespitiyle geri-doldurulur (ayrı bir sınıflandırma çağrısı değil).

Tip **poz havuzu değil** — kimlik-kilidinin **tip-özel kuyruğunu** sürer, yani neyin aynen korunacağını
söyler:

| Tip | `IdentityLock` eki |
|---|---|
| **Ring** | prong yapısı + band form/kalınlık |
| **Necklace** | zincir baklası + kapama + pandantif form |
| **Earring** | çift aynılığı |
| **Bracelet** | kapama + baklalar |
| **Set** | her parçanın kendi kimliği |

Poz **dikte edilmez:** Normal Üret kaynak ürünün görüş açısını korur (§5.6); tip yalnız neyin korunacağını
söyler, ürünü nasıl pozlayacağını değil.

**`MetalColour` — pozitif metal-renk kilidi.** Ürünün ton ailesi (`YellowGold · WhiteGold · RoseGold ·
TwoTone · Other`, + `Unknown`; beyaz altın/platin/gümüş tek ailede birleşir, fotoğraftan ayırt
edilemezler) **aynı vision çağrısında** tespit edilir ve `system_prompt`'a genel "gerçek metal rengini
koru" cümlesinin **üstüne** somut, pozitif bir kilit olarak eklenir (sarı altın → *"keep the metal a warm
yellow-gold hue; do not shift it toward rose, copper, or white/silver"*).

> **Kanıt (bakır bug'ı):** canlı bir sarı-altın yüzük bakır çıktı. Kök neden planlayıcının metal tonunu
> **sahne** alanına (`colorRelation`: "rose gold with pastel confetti") yazması ve genel kilidin somut bir
> sahne metal-adına karşı yeterince güçlü olmamasıydı. Çözüm iki parçalı: `colorRelation` artık kuralla
> metal rengini adlandıramaz (§5.3) **VE** bu pozitif kilit gerçek tonu isim vererek savunur.

Metal rengi **hiç saklanmaz** — yalnız o job'un promptuna akar. **Reproduce'de de taze tespit edilir**:
reçete başka bir parçanındır, tip ve metal rengi ise **yeni** ürünü tarif eder. Reproduce'de planlar atılır
ama tespit atılamaz — atlandığı dönemde tek bir iki-tonlu yüzüğün üç reproduce'u üç farklı metal renginde
döndü.

### 5.3 `ICreativeSetPlanner` — plan-güdümlü set çeşitliliği

**Karar:** yapılandırılmış hibrit bir **planlayıcı** — serbest bir "LLM prompt yazarı" DEĞİL. Job başına
**tek çağrıda**, kaynak görseli (vision) görerek, seçilen yönün ruhunda ama birbirinden gerçekten farklı
`CreativeScenePlan[]` üretir — **ve aynı çağrıda** ürünün `jewelryType`'ını ve `metalColour`'ını da tespit
eder (§5.2); ikisi `plans` dizisinin **üstünde** duran set-seviyesi, katı-enum alanlardır.

> **Neden.** Önceki tasarım 4 varyasyonu sabit bir niyet dörtlüsüyle çeşitlendiriyordu ve canlı üretimde 4
> karenin promptunun **%95'i birebir aynı** çıktı: tek değişen soyut niyet sıfatıydı, somut sahne
> dördünde de aynıydı ve dört fal çağrısı birbirini görmüyordu. Kök neden — çeşitlilik soyut bir sıfattan
> geliyordu, somut sahne tasarımından değil.

| Katman | Sahibi | İçerik |
|---|---|---|
| Yaratıcı (sahne, kompozisyon, ışık atmosferi, prop yaklaşımı) | **LLM planlayıcı** | Değişken, yön-ruhuna bağlı |
| Güvenlik / kimlik / açı / entegrasyon / assembly | **Deterministik kod** | Sabit, kelimesi kelimesine, LLM ezemez |

**`CreativeScenePlan`** altı kısa alan taşır: `concept` · `surface` · `composition` · `lighting` ·
`colorRelation` · `propApproach`. **Kimlik/geometri/açı/boyut planın parçası DEĞİL** (açı §5.6; parçanın kareyi
ne kadar doldurduğu `SubjectScale`, §5.4 — `composition` yalnız parçanın karede **nerede** durduğunu söyler). Planlayıcının sabit kuralları (`CreativePlannerContract`): (1) tüm planlar aynı yön ruhunda kalır,
(2) planlar birbirinden **en az 3 eksende** ayrışır, (3) aynı baskın sahne/prop düzeni sette **tekrar
etmez** (4 hediye karesi 4 kez kutu-kurdele olamaz), (4) ürün tipine uygun sunum, (5) kimlik/geometri/açı/boyuta
**asla dokunmaz**, (6) yalnız yapılandırılmış JSON, (7) her alan **kısa bir öbek** — cümle değil, 100
karakter tavanı, (8) `colorRelation` **yalnız sahne/prop paletini** tarif eder — ürünün metal rengini asla
adlandıramaz, (9) yönün `Avoid` listesine uyar (prop yasaklıyorsa her planın `propApproach`'ı "no props"
olmak zorunda), (10) `surface` sahnenin **durduğu düzlemdir** — kutu/tepsi/kaide varsa onun içi değil
**altındaki** düzlem, (11) kaynak fotoğrafın kendi çekim aksesuarını (büst/stand/tepsi/el/kumaş/tezgâh)
**asla plana taşımaz** (§2'nin planner kuralı 11 ölçümü).

**Model:** iki client de her zaman kayıtlıdır ve `AiStudio:Planner:Provider` seçer — **kod default'u yok,
alan `[Required]`**, yani değeri olmayan bir dağıtım açılışta patlar. Commit'li değer **OpenAI gpt-5-mini**
(strict `json_schema`); alternatif Claude **Haiku 4.5** (vision + zorlanmış tool-call).
Anthropic/OpenAI yeni **alt-işleyicilerdir**; tenant ürün görselleri fal.ai'nin yanında
seçili sağlayıcıya da gider (kullanıcı bilerek kabul etti). **`system_prompt` bir garanti DEĞİLDİR** —
fal'da "yüksek öncelikli talimat kanalı" olarak tanımlanır; asıl savunma kimlik kilidinin prompt'a
zorlanması + iyi kaynak görsel + `safety_tolerance`.

**Doğrulama + enjeksiyon hiyerarşisi:** plan JSON'u şema-doğrulanır ve sanitize edilir — boş/aşırı-uzun
alanlar ve enjeksiyon riski taşıyan ifadeler (açı komutları, insan/el referansları, "ignore"/"disregard"
gibi talimat-ezme dili) reddedilir. Planlayıcının system-instruction'ı otoritedir; kullanıcının serbest
metni yalnız **yaratıcı tercih** girdisidir. Kimlik kuralları zaten planlayıcı tarafından yazılmaz, bu
yüzden enjeksiyon kimlik katmanına ulaşamaz.

**Fallback varsayılan KAPALI** — planlama hatası işi düşürür ve krediyi iade eder. Gerekçe: sessizce
jenerikleşen bir görsel "başarı" değildir; başarısız render tekrar denenebilir, sessizce zayıflatılmış olan
geri alınamaz. Açıkça istenirse (`ThrowOnFailure=false`) yön-agnostik dört sabit yapısal kompozisyon
devreye girer.

Kullanıcıya artık ne niyet adı ne rol/kadraj seçici gösterilir — "1 görsel + yakın plan" gibi ihtiyaçlar
serbest metin + sonuç kartındaki **Düzenle** eylemiyle karşılanır. "true real-world size" güvencesi her
prompt'ta, yerleşim cümlesinde yaşar; canlı insan/el yasak.

### 5.4 Prompt şablonu

Kısa ve yapılandırılmış (fal: 1-3 cümle tatlı noktası; Google: sahneyi anlat). Somut sahne **plandan**
gelir — donmuş havuz da yok, serbest model-doldurma da yok:

Etiketli parçalar (`Scene: … Lighting: …`) bilinçle **bırakıldı** — Google'ın kendi rehberi "anahtar kelime
listesi yetmez, sahneyi anlatı olarak betimle" diyor. Aynı altı plan ekseni, aynı önem sırası, yalnız gramer
değişti; planlayıcı sözleşmesi aynı kaldı.

```
ANA PROMPT (yaratıcı — fal'ın "prompt" alanı; kie'de system bloğunun arkasına eklenir):
1. AÇILIŞ (kod):  "Using the provided photograph of [PieceDescription], remove whatever the piece was
                 displayed on or held by and the background behind it, then photograph the piece
                 alone from that photograph's own viewpoint — the same side facing the lens, at the
                 same tilt — as a photorealistic [SubjectScale çekim tipi], for a premium jewelry
                 campaign."
                 (sahne referanslı iş → "Take [piece] from the first image, without whatever it was
                 displayed on or held by there, and photograph it from that image's own viewpoint …
                 in the setting shown in the second image …" + koruma cümlesi, §4.4)
2. YÖN:          "The setting is [yönün dünya cümlesi]."
3. SAHNE (plan):  "The scene is [concept], staged on [surface], framed [composition], in a
                 palette of [colorRelation], styled with [propApproach], lit by [lighting]."
4. YERLEŞİM (kod): SurfaceMode → Grounded / Seamless / ConceptLed, üçü birbirini dışlar; üçü de
                 "at its true real-world size" taşır.
5. KAMERA (kod):  "Shoot it on a 100mm macro lens at f/8 on a tripod, under one consistent white
                 balance, so the whole piece stays sharp and its metal keeps its true colour."
6. [USER]:       sanitize edilmiş serbest metin (varsa)

SYSTEM PROMPT (kimlik/koruma — fal'ın ayrı "system_prompt" alanı, deterministik kod):
7. SAHNE-REF:    [yalnız ikinci görsel varken, EN ÖNDE] "Take the jewelry only from the first
                 image..."
8. TASARIM KİLİDİ: "Keep the jewelry's design unchanged — preserve its exact metal colour,
                 stone count and layout, proportions, engraving and texture,
                 [tip-özel kuyruk §5.2]."
9. METAL RENGİ:  "[tespit edildiyse] The piece is yellow gold — keep the metal a warm
                 yellow-gold hue; do not shift it toward rose, copper, or white/silver."
10. KISA KAPANIŞ: "Do not add text, letters, logos, watermarks, people or hands; keep every
                 prop secondary, never covering or cutting across the piece; do not redraw
                 the piece's geometry."
```

**Her değişkenin tek sahibi var — şablonun kuralı bu.** Aksesuar, yüzey malzemesi, palet ve ışığın şekli
planındır — `composition` yalnız parçanın karede nerede durduğunu söyler; zemine temas `SurfaceMode`'undur; parçanın
kareyi ne kadar doldurduğu `SubjectScale`'indir; bakış
açısı, lens ve beyaz ayarı kodundur. Bir kusur o değişkenin sahibinin cümlesi yeniden yazılarak düzeltilir —
aynı değişken hakkında **ikinci bir cümle eklenerek asla**. Eski şablon 9 cümleye bu yolla çıkmıştı ve
kendi kendisiyle çelişiyordu (asset 477'nin prompt'u, 2026-09-10):

- *"styled with no props"* planın hemen ardından *"the planned props belong in frame"* (`SceneStyling`) ve
  onun ardından *"nothing beneath it, no pedestal"* — üç cümlede üç ayrı emir. Silindi: aksesuar planındır.
- *"keep its original viewing perspective"* ve en sonda *"compose the frame fresh instead of inheriting the
  crop of the piece's photograph"* (`Reframe`) — sonda gelen kazandı, yüzük önden çizildi. Silindi: bakış
  açısı artık açılışta, kadraj çekim tipinde; ikisi ayrı değişken.
- `ShotFill`'in *"— the marketplace listing standard"* kuyruğu bir ölçü değil bir standart adlandırıyordu ve
  o standardın kanonik önden pozunu çağırıyordu. Silindi; Fill'in gerekçesi (Amazon %85) katalogda duruyor.
- `Seamless`: *"a clean cutout … no contact shadow and no environmental reflections"* + yönün kendi
  *"floating … crisp e-commerce cutout"* cümlesi = kırpılmış bir 3D render'ın tarifi; iki görsel de öyle
  geldi (477/478). Yeni cümle beyaz fonu kenardan kenara beyaz tutar ve yalnız hafif bir gölge bırakır.

Aynı kural planlayıcı tarafında da eksikti: kural 5 `composition`'ın boyut konuşmasını yasaklamıyordu ve 434 prod
planının 182'si (beyaz packshot'ta 36'nın 25'i) orada boyut adlandırıyordu — *"off-center with negative space"*
planı, *"tight product close-up, the piece filling the frame"* emriyle aynı prompt'a giriyordu. Kural 5 artık
"nerede"yi plana, "ne kadar büyük"ü koda bırakır; yedek planlar da aynı sınıra çekildi. Planlayıcıyla ölçüldü
(2026-09-13): mermer/dergi/sade stüdyoda 12 planın hiçbiri boyut adlandırmadı, ama beyaz packshot'ta 4 planın 3'ü
hâlâ adlandırdı — sahnesi olmayan yönde planlayıcının oynatabileceği tek şey kadraj. Bu yüzden `Fill` ölçekli
yönde (`white-packshot`) planın `composition`'ı prompt'a **hiç girmez**: bir listeleme karesinin yeri de boyutu da
standardın kendisidir (ortalı, dolu) ve `ShotFill` ikisini de söyler.

Yeni şablon 5 cümle (~900 karakter; eskisi 9 cümle, ~1.400).

**En/boy oranı prompt'ta bilerek YOK** — her iki vendor'ın edit profili de onu modelin kendi `aspect_ratio`
alanında yolluyor; prompt'ta tekrarlamak gürültü.

> **Düşen ifadeler** (regresyon koruması `DirectionComposerTests.MeasuredHarmful`): `restrained styling`
> (sahneyi boşaltıyordu) · `of the frame's long edge` (kesirli boyut emri; model her seferinde ~%50 döndü) ·
> `Avoid ` (çıplak olumsuz isim listesi) · `softbox` (planın `lighting` eksenini eziyordu) · `restage`
> (özneyi yeniden render ettiriyordu; yüzük stok katalog yüzüğü olarak döndü) · `compose the frame fresh`
> (bakış açısı cümlesini eziyordu) · `planned props belong in frame` (aksesuarsız planlarla çelişiyordu) ·
> `no environmental reflections` (gölgesiz + yansımasız beyaz = 3D render).

**İki kanalın ayrılışı bilinçli:** kimlik dili yaratıcı prompt'a hiç karışmaz — set içindeki her varyasyon
aynı `system_prompt`'u paylaşır (yön-agnostik), yalnız ana prompt planla değişir. Bu, planlayıcının dilinin
kilit-dilini asla görmemesini garanti eder (enjeksiyon savunması).

> **Kritik ayrım — yapıştırılmış-görüntü panzehiri.** Kimlik kilidi **tasarımı** dondurur (metal rengi,
> taş, oran, gravür, doku, montür) ama **ışığı, çevresel yansımayı ve temas gölgesini DONDURMAZ** — bunlar
> ortamsaldır ve yeni sahneye uyarlanmalıdır, yoksa ürün sahnenin üstüne "yapıştırılmış" görünür. Yapı:
> **tasarım kilitli · bakış açısı korunur (açılış cümlesinde, kod-sahipli — edit aynı `system_prompt`'u
> paylaştığı için orada DEĞİL) · ışık/yansıma/gölge sahneye entegre.**

**Işıkta iş bölümü:** ışığın *şekli, sertliği, yönü, kontrastı* planın işi (`lighting` ekseni — set içinde
ayrışması gereken altı eksenden biri, ve Google'ın şablonunda ışığın **tek** yeri). Kodun tuttuğu tek şey
**beyaz ayarı** — çünkü o yaratıcı bir tercih değil, kimlik meselesi: karışık/yanlış ayar metalin tonunu
kaydırır ("fazla turuncu/soluk altın", 13/22), ve kuyumcunun affetmediği tek ışık hatası budur.

Eskiden bu sabit ana ışığı da emrediyordu ("large diffused softbox key with soft fill") — planın kendi ışık
cümlesinin bir satır altında. Tek değişken üzerinde iki otorite, ve pozisyon kazandırıyordu: ne planlanırsa
planlansın her render aynı ışığı alıyordu (§2).

> **Bilerek eklenmedi:** "metal mat değil parlak okunsun, formu boyunca koşan specular" cümlesi. Düz/ölü
> altın gerçek bir gözlem, ama **eski yığın altında** ölçüldü — yön cümlesi, plan ve bu sabit, üçü birden
> yumuşak ışık emrediyordu. Değişiklik bu sabitin kalkması; kalan ikisi metali hâlâ düzleştiriyor mu, önce
> **gözlenecek**, doğrulanmamış bir iddiayla peşinen kapatılmayacak. Sürerse eklenir — tek başına, ki cevap
> okunabilsin.

Canlı insan/el, yazı/logo **yasak** (AI metni bozuk çıkar).

### 5.5 Yaratıcı yön kataloğu — 10 somut sunum + gizli auto

Her yön **somut bir sunumdur** — gerçek bir yüzey/kurulum adlandırır; ruh hali yönün doğal sıcaklığından +
açıklamasından + serbest metinden gelir, ayrı bir "romantik/festif" karo olarak DEĞİL. Bu, belirsiz
ruh-hali karolarının (Yumuşak & Romantik, Hediye & Kutlama) yarattığı iki sorunu kapatır: yüksek-değerli
somut bir bakış (hediye kutusunda kuyum) bir ruh halinin içine gömülü kalıyor ve iki yön örtüşüyordu.

Yönlerin kendisi `CreativeDirectionSeeder.Catalog()`'ta, kuyumcuya görünen adları
`AppTranslations.*.json`'daki `AiStudio.Direction.{key}.DisplayName` anahtarlarında — buraya kopyalanmaz.

Örnek — **"Karanlık & Dramatik"** her seferinde aynı siyah zemini üretmez; model bu yön içinde koyu mermer
/ siyah cam / kadife / chiaroscuro / metalik gölge / minimal podyum arasından yaratıcı seçim yapar.
Kullanıcı yöne bağlı kalır ama her Üret'te yeni yorum görür — **istenen çeşitlilik tam budur.**

**Üç durum:** yön seçildi → o dünyada çeşitlenir · hiç seçim yok → gizli `auto` (güvenli otomatik,
provenance her zaman dolu) · "Beni Şaşırt" → bilinçli daha cesur yorum.

"10" masa-başı kesin sayı **değil** — ilham seti, gerçek kullanımdan rafine olur; bazı fikirler (sezonluk
günler, gradyan sweep, su) ayrı bir yön değil yön-içi `CreativeScenePlan` detayı olarak yaşar. Su/yansıtıcı
yüzey ayrı yön olarak bilinçli elendi (ince otorite + yansıma-güvenilirlik riski).

> **Dürüst kapsam notu:** rakiplerin en yaygın kuyum-özel özelliği **on-model/try-on** — bizde bilinçli
> yasak (ürün-only kararı); ikamesi büst/stand/dik form + ölçek bağlamıdır. İkinci boşluk
> **görselden-sahne-al** (image reference) — bilinçli ertelendi
> ([AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §12).

### 5.6 Set çeşitliliği + açı + reproduce

**Çeşitlilik stokastikliğe bırakılmaz** — eksik-tanımlı prompt'ta modeller varsayılana çöker
([GRADE](https://arxiv.org/pdf/2410.22592)). Bu yüzden set-seviyesinde **planlanır** (§5.3). Eski
`Explore`/`Consistent` iki-mod seçici kaldırıldı — "Consistent" davranışı artık sonuç kartındaki
**"Benzerini üret"** eylemidir. Varyasyon seed'i `StableSeed($"{jobId}:{i}")` — model-seed'i değil (o yok),
seçim çeşitliliğinin tohumu.

**Bakış açısı — fotoğrafınki, her varyasyonda.** Planlayıcı açıya karar vermez; açı açılış cümlesinde kod
tarafından emredilir (*"from that photograph's own viewpoint — the same side facing the lens, at the same
tilt"*). Tek-görselden yeni açı akademik olarak under-constrained
([Zero-1-to-3](https://arxiv.org/abs/2303.11328)); çoklu-referans (2-4 açı) = **v-next**.

Eskiden `AngleFreedom{SourceClose, Subtle}` bütçesi her ikinci varyasyona "kompozisyonu iyileştirirse
açıyı hafifçe değiştir" izni veriyordu. 2026-09'da kaldırıldı: §3.2 ve uygulama içi rehber kuyumcuya
"çıktının açısı çektiğin açıdır" diye söz veriyordu ve bütçe bu sözü her çift varyasyonda bozuyordu; kendi
gerekçesi de yeniden açılamanın sade parçalarda sadakati düşürdüğünü kabul ediyordu. Çeşitlilik yalnız
plandan gelir — farklı sahne + farklı kompozisyon + farklı ışık.

> [!WARNING]
> **Açık sorun (2026-09-13).** Standın yarığında **eğik** duran halo yüzüğün beyaz packshot'ında açı hâlâ
> tutmadı: 3 render'ın 2'si parçayı önden/yandan dengeli bir pozda çizdi (aynı testte standdaki beş taşlı
> yüzük 2/2 tuttu). Hipotez: stand kalkınca o eğimde kendi başına duramayan parçayı model fiziksel olarak
> dengeli bir poza oturtuyor. **Ölçülmedi** — test sırasında kie ve fal bakiyeleri bitti; sıradaki ölçüm bu.

**Recipe-reuse ("bu tarzda üret"):** `RenderRecipe` yön + plan + **kullanıcı yönünü** saklar.
Reproduce bu boyutları yeni ürüne pinler — plan ürün-bağımsız yaratıcı yön olduğundan prompt yeni ürünün
kimlik kurallarıyla **yeniden derlenir**; kanal/oran yeni job'dan gelir. Planlayıcı yine de çağrılır —
planları atılır ama **tip ve metal rengi tespiti atılamaz** (§5.2).
Ham `ComposedPrompt` replay reddedildi (2000-char truncate + şablon evrimi); JSON tolerant okunur.

Tarifin **ikinci kaynağı** küratörlü İlham Galerisi'dir (`SourceInspirationId`). Kullanıcı yönü orada da
kalite özelliğidir ve taşınır; platform çapına çıkmasını güvenli kılan şey promote'un tek bir tenant'a
(`ShowcaseTenantId`) kapatılmış olmasıdır — metin başkasının değil bizimdir ve küratör onu düzenleyebilir.
Mekanizma ve promote akışı: [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §6.1.

### 5.7 Kanonik hedef görseller

> **Kanonik örnek #1 (kullanıcı referans görseli):** pavé yonca kolye, krem kadife kutunun ÜSTÜNE drape,
> şampanya ipek zemin, tek beyaz çiçek, sıcak yumuşak ışık, monokrom krem palet. Eski preset mimarisi bunu
> **üretemezdi** (kutu/çiçek/ipek üç ayrı preset'te kilitliydi); bugün tek yönle üretilir: "Hediye Kutusu"
> (veya "Kadife & Kumaş") × planlayıcının o job'a özel sahnesi × kullanıcı serbest metni.

Altın test seti ayrıca: 5 tip × birkaç yön × 4 varyasyon — kolye doğal drape, yüzük kaynak-açıda, ölçek
makul, floating/canlı insan/yazı yok, 4 varyasyon gerçekten farklı (en az 3 eksende ayrışan planlar), iki
ayrı job aynı yönde farklı üretir, reproduce edilen görselin serbest-metin öğesi yeni üründe korunur,
prompt kısa ve ürün-sıkı.

---

## 6. Model Tablosu

**Sıra kaynakları (2026-06-27):** **A** = arena.ai Single-Image Edit · **M** = arena.ai Multi-Image Edit ·
**AA** = Artificial Analysis. Düşük sayı = daha iyi · "—" = listede yok. Fiyat = **2K çıktı**.

> **Dürüstlük notu:** liderlik tabloları **tercih Elo'sudur — kimlik sadakatini ölçmez.** Mücevher
> materyal/kimlik sadakatini ölçen bağımsız benchmark yok. Bu tablo adayları daraltır; **kuyum kazananını
> kendi ürünlerinle yapacağın A/B seçer.**

| # | Model | 2K $ | Ref | A | M | AA | Not |
|---|---|--:|--:|--:|--:|--:|---|
| 1 | [Nano Banana 2](https://fal.ai/models/fal-ai/nano-banana-2/edit) | 0.12 | 14 | 6 | **2** | 4 | **Öneri (iki katman).** 1K=$0.08, 4K=$0.16. Seed YOK (§4.5). |
| 2 | [Nano Banana Pro](https://fal.ai/models/fal-ai/nano-banana-pro/edit) | 0.15 | 14 | 5 | 4 | 5 | NB2 ile eş A/B; prim ödemeye değmeyebilir. |
| 3 | [MAI-Image-2.5](https://fal.ai/models/microsoft/mai-image-2.5/edit) | ~.05 | evet | **2** | — | **3** | **Fallback adayı, DI'a kayıtlı değil (aktif değil).** İki sert kısıt: `aspect_ratio`'yu yok sayar; WebP girdiyi reddeder. Çok-aspect ana yol olamaz. |
| 4 | [GPT Image 2](https://fal.ai/models/fal-ai/gpt-image-2/edit) | 0.078ᵐ | 1+ | **1** | **1** | 2ʰ | Arena #1 (medium); high 2K=$0.234. Renk-sapması riski. |
| 5 | [GPT Image 1.5](https://fal.ai/models/fal-ai/gpt-image-1.5/edit) | 0.20 | 1+ | 8 | 6 | **1** | Maks 1536 px → 2K için upscale gerekir. |
| 6 | [Seedream 4.5](https://fal.ai/models/fal-ai/bytedance/seedream/v4.5/edit) | **0.04** | 10 | 15 | 9 | 19 | **A/B adayı: gerçek seed + ucuz.** Kalite NB2'nin altında. |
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

ᵐ medium tier · ʰ high tier. **Per-MP modeller (FLUX/Qwen/Luma/Hunyuan)** girdi MP'sini de sayar →
göründüğünden pahalı.

**Rol dağılımı:** Render = nano-banana-2 1K/2K · A/B = Seedream v4.5/v5-lite, Qwen, FLUX.2 (gerçek seed) ·
Fallback adayı = MAI $0.05 (şema doğrulanmış, sınıf olarak duruyor ama **DI'a kayıtlı değil** — bugün aktif
fallback YOK, bkz. [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §12) · BG = BiRefNet v2 ·
**Print/4K = SeedVR2 $0.001/MP (4K≈1¢)** veya Topaz $0.08 — **piksel upscale, asla regenerate.**

**Yardımcı araçlar:** arka plan silme için yapılandırılmış ama **varsayılan olarak kapalı** (§2)
[`fal-ai/birefnet/v2`](https://fal.ai/models/fal-ai/birefnet/v2); henüz hiçbir yerde bağlanmamış aday
[`fal-ai/sam-3/image`](https://fal.ai/models/fal-ai/sam-3/image); upscale
[`fal-ai/seedvr/upscale/image`](https://fal.ai/models/fal-ai/seedvr/upscale/image) ($0.001/MP) ·
[`fal-ai/topaz/upscale/image`](https://fal.ai/models/fal-ai/topaz/upscale/image) (en yüksek kalite,
$0.08 ≤24MP).

---

## 7. Kaynaklar

### 7.1 Fotoğraf otoriteleri — n=22 sayımlarının gövdesi

- **GIA** ([Gem Photography](https://www.gia.edu/gem-photography) ·
  [6 Tips](https://www.gia.edu/gia-news-research-six-tips-best-gem-photos) ·
  [4Cs Phone Tips](https://4cs.gia.edu/en-us/blog/jewelry-gem-photography-tips-using-cell-phone-tablet/)) —
  tek tutarlı ışık kaynağı; taş rengi tabladan dik üstten; açık-ton parça koyu zeminde.
- **Ganoksin** ([Lighting](https://www.ganoksin.com/article/lighting-jewelry-photography/) ·
  [Basic Setup](https://www.ganoksin.com/article/basic-setup-jewelry-photography/) ·
  [Small Object](https://www.ganoksin.com/article/lighting-jewelry-small-object-photography/)) — gradyan
  sweep zemini; difüz ışık; yansıma yönetimi.
- [**JCK**](https://www.jckonline.com/editorial-article/jcks-experts-dish-on-how-to-get-great-jewelry-photography/) — ≤3 parça/kompozisyon.
- **Shopify** ([Jewelry](https://www.shopify.com/blog/jewelry-photography) ·
  [Reflective Products](https://www.shopify.com/blog/76702789-shoot-reflective-products-like-a-pro-with-these-diy-lighting-setups)) ·
  [**BigCommerce**](https://www.bigcommerce.com/blog/how-to-rock-product-photography-on-a-budget/) ·
  [**Etsy**](https://www.etsy.com/seller-handbook/article/150875867017) — difüz ışık, yansıma, sade zemin.
- [**Fstoppers**](https://fstoppers.com/commercial/how-photograph-jewelry-catalogs-35913) — katalog
  standardı, keskinlik/f-stop.
- [**PetaPixel**](https://petapixel.com/2025/09/05/how-to-photograph-challenging-products-like-eyewear-and-jewelry/) —
  düşük-açılı sparkle accent; yanlış WB altını öldürür.
- [**SLR Lounge**](https://www.slrlounge.com/jewelry-photography/) — glue-dot dik yüzük; ölçek eli.
- [**Nikon**](https://www.nikonusa.com/learn-and-explore/c/tips-and-techniques/bright-ideas-tips-and-techniques-for-photographing-jewelry) —
  opak keskin / şeffaf alçak açı.
- [**Orbitvu**](https://orbitvu.com/blog/how-photograph-jewelry-10-tips-make-your-pictures-pro) ·
  [**Ortery**](https://www.ortery.com/industries-using-ortery/jewelry-photography-solutions/) ·
  [**PhotoRobot**](https://www.photorobot.com/blog/jewelry-photography) — taşa snoot/yönlü spot; set
  boyunca sıcaklık sabit; hava-emişli tutucu; otomasyon/tutarlılık.
- [**Tom Crowl**](https://tomcrowl.com/lighting-techniques-jewelry-photography/) ·
  [Styling](https://tomcrowl.com/styling-jewelry-photography/) — metal-bazlı Kelvin (azınlık, 2/22);
  bilezik coiled/yarım-daire; sette parçalar ayrık.
- **picupmedia** ([7 Photo Types](https://blog.picupmedia.com/jewelry-product-photography-7-essential-product-photo-types-to-use-on-your-website/) ·
  [Props](https://picupmedia.com/blog/props-jewelry-photography/)) ·
  **Squareshot** ([Angles](https://www.squareshot.com/post/jewelry-photography-angles-for-clear-detail-rich-shots) ·
  [Close-Up](https://www.squareshot.com/post/close-up-product-photography-guide-master-the-art)) —
  tip-açı matrisi; prop dili; makro.
- [**Pixel Retouching**](https://pixelretouching.com/bracelet-photography-ideas) — bileziğe özel: üstten
  düz-yatık meşru; kadife kutu / akrilik stand / T-bar.

> **Bilezik/set mini-taraması:** n=22 gövdesinde bilezik/set pozlaması neredeyse hiç işlenmediği için ayrı
> tarama yapıldı (Tom Crowl Styling + Pixel Retouching bu taramanın ürünü, **n=22'ye dahil değiller** —
> payda değişmedi). Negatif sonuç da kayıt: Shopify ve Karl Taylor bu konuda sessiz; "kapama görünür"
> hiçbir kaynakta geçmiyor → çıkarım olarak etiketlendi.

### 7.2 Resmî vendor rehberleri — §4'ün kaynağı

- [Google DeepMind — Gemini Image Prompt Guide](https://deepmind.google/models/gemini-image/prompt-guide/) —
  "sahneyi anlat"; drift'te temiz baştan; kanonik koruma kalıbı.
- [Google Developers — Prompting Gemini Flash Image](https://developers.googleblog.com/how-to-prompt-gemini-2-5-flash-image-generation-for-the-best-results/) —
  güçlü fiille başla; pozitif ifade.
- [Google Cloud — Nano Banana Prompting Guide](https://cloud.google.com/blog/products/ai-machine-learning/ultimate-prompting-guide-for-nano-banana) —
  5-slot yapı; referans-rol tekniği.
- [ai.google.dev — Image Generation API](https://ai.google.dev/gemini-api/docs/image-generation) +
  [Vertex Deterministic Images](https://docs.cloud.google.com/vertex-ai/generative-ai/docs/image/generate-deterministic-images) +
  [AI Forum non-determinism raporu](https://discuss.ai.google.dev/t/the-gemini-api-is-exhibiting-non-deterministic-behavior-for-the-gemini-2-5-pro-model-it-is-producing-different-outputs-for-identical-requests-even-when-a-fixed-seed-is-provided-along-with-a-constant-temperature-this-behavior-has-been-reliably-rep/101331) —
  seed YOK; determinizm gerçeği (§4.5).
- [OpenAI Cookbook — Image Gen Prompting](https://developers.openai.com/cookbook/examples/multimodal/image-gen-models-prompting-guide) —
  koruma listesini her turda tekrarla; extract-first akışı.
- [fal — Nano Banana 2 Developer Guide](https://fal.ai/learn/devs/nano-banana-2-api-developer-guide) ·
  [FLUX.2 Guide](https://fal.ai/learn/devs/flux-2-flash-developer-guide) ·
  [docs.fal.ai errors](https://docs.fal.ai/model-apis/errors) — 1-3 cümle tatlı noktası; maskesiz direkt
  edit; kuyruk API hata sınıfları (retry tasarımının temeli).
- [ByteDance — Seedream 4.5](https://seed.bytedance.com/en/seedream4_5) — gerçek seed.

### 7.3 Sahne-kapsam taraması — rakip katalogları & 2026 trendleri

- [Pebblely how-to](https://pebblely.com/how-to/) — "similar vs varied" deseni; 17 tema.
- [CreatorKit jewelry](https://creatorkit.com/ai-product-photos/jewelry) — ~22 named sahne, podyum dominant.
- [Mokker jewellery](https://mokker.ai/jewellery) — named-preset yapısı; romantik/doğal sahne aileleri.
- [Photta gift-box](https://www.photta.app/resources/jewelry-gift-box-photography) ·
  [2026 styles](https://www.photta.app/blog/best-ai-product-photography-tools-styles-2026) — Hediye Kutusu
  named sahnesi; levitasyon; golden-hour; sert gölge.
- [SellerPic — background trends](https://www.sellerpic.ai/blog/top-10-jewelry-photography-background-trends) —
  duotone gradyan; ayna/akrilik; on-model rakip standardı (bizde yasak).
- [FormaNova benchmark](https://formanova.ai/blog/2026-06-13-ai-jewelry-photography-benchmark/) — hata
  taksonomisi (ölçek %27 / sadakat %21 / kimlik %16); floating-kolye anti-pattern.
- [Photoroom jewelry](https://www.photoroom.com/blog/jewelry-product-photography) · [Claid](https://claid.ai/blog/article/jewelry-photos) ·
  [Flair](https://flair.ai/product-category-features/jewelry) · [Pixelcut props](https://www.pixelcut.ai/learn/9-jewelry-photography-props-you-need-to-try) —
  satıcı pratiği; podyum/kaide; prop havuzu dili.
- [Felix Gaertner — 2026 trends](https://felixgaertner.com/luxury-product-photography-trends-2026/) ·
  [Dreamstime backgrounds](https://www.dreamstime.com/blog/trends-background-stock-photography-minimalism-texture-color-2026-76941) —
  sert yönlü ışık + açısal gölge (#1 trend); mat taş/traverten; minimalizm.
- [Tiffany Blue Box](https://www.brandvm.com/post/the-marketing-tiffany-blue-box) — marka-rengi
  color-drench deseni (Cesur Renk'in gerekçesi).
- [GemFind](https://gemfind.com/blogs/digital-marketing/jewelry-product-photography-tips) ·
  [ProductAI](https://www.productai.photo/blog/9-jewelry-photography-props-you-need-to-try-for-cleaner-more-premium-images) —
  kuru botanik/lavanta; seramik tabak/vanity ritüeli.

### 7.4 Prompt/varyasyon desenleri, sıralama & kanal spec'leri

- [Nightjar prompt patterns](https://nightjar.so/blog/prompt-patterns-realistic-ai-product-photos) ·
  [consistent AI guide](https://nightjar.so/blog/consistent-ai-product-photography-guide) — **Recipe nesnesi
  saklama deseni**; seed "kırılgan"; Consistent-mod tasarımı.
- [Masonry](https://masonry.so/blog/ai-jewelry-product-photography) — GIGO (girdi kalitesi tavanı).
- [arena.ai single](https://arena.ai/leaderboard/image-edit) ·
  [multi](https://arena.ai/leaderboard/image-edit/multi-image-edit) ·
  [Artificial Analysis](https://artificialanalysis.ai/image/leaderboard/editing) — §6 sıraları (tercih
  Elo'su, kimlik DEĞİL). fal model sayfaları §6 tablosunda inline.
- [digitalapplied — social sizes 2026](https://www.digitalapplied.com/blog/social-media-image-sizes-2026-every-platform) ·
  [Buffer](https://buffer.com/resources/instagram-image-size/) — 4:5 feed default; Story güvenli merkez.
- Çekim tekniği tamamlayıcıları: [COLBOR](https://www.colborlight.com/blogs/articles/jewelry-photography-lighting-guide) ·
  [Photigy](https://www.photigy.com/school/jewelry-photography-3-lighting-setups-for-your-inspiration/) ·
  [B&H macro](https://www.bhphotovideo.com/explora/photography/tips-and-solutions/macro-week-tips-for-photographing-jewelry) ·
  [Adorama](https://www.adorama.com/alc/how-to-photograph-jewelry/) — f-stop, focus stacking, softbox.

### 7.5 Yansıtıcı metal & zemin tonu — §3.1'in gövdesi

Bu tarama, beyaz altın bir pandantifin açık gri zeminde "gri macun" çıkması üzerine yapıldı — rehber o an
gümüş parça için "orta-gri" diyordu ve yetmedi.

- [Nightjar — yansıtıcı ürünleri yansımaları öldürmeden çekmek](https://nightjar.so/blog/how-to-photograph-glossy-and-reflective-products-without-killing-reflections) ·
  [Replica Surfaces — yansıtıcı/metal ürünler](https://www.replicasurfaces.com/blogs/q-as/how-do-i-photograph-products-that-are-highly-reflective-like-metals) ·
  [Photigy — kuyum ışık kurulumu](https://www.photigy.com/school/photographing-jewelry-the-lighting-setup-tips-and-tricks-plus-bonus-video/) —
  **"Cilalı metal bir aynadır; açı ailesinin tamamını lense geri verir."** Yansıtıcı yüzeyde ürünü değil
  **ürünün gördüğü her şeyi** aydınlatıyorsun. Çözüm: geniş yumuşak beyaz düzlem + dışındaki her şey
  kontrollü siyah = beyazdan siyaha **tonal geçiş**; kenar keskinliğini kare dışındaki **siyah flag** verir.
  §3.1'in 3. kuralının kaynağı.
- [Picup Media — siyah zeminde kuyum](https://blog.picupmedia.com/how-to-photograph-jewelry-on-a-black-background/) ·
  [Grasigner — zemin karşılaştırması](https://grasigner.com/10-best-background-for-jewelry-photography/) ·
  [PictureCorrect — gümüş çekmek](https://www.picturecorrect.com/jewellery-photography-taking-photos-of-silver/) ·
  [Orbitvu](https://orbitvu.com/blog/how-photograph-jewelry-10-tips-make-your-pictures-pro) — **zemin ürünle
  aynı ton değerindeyse parça kaybolur**; gümüş/platin beyazda ve açık gride erir. Koyu zeminin tuzağı
  "çamurlaşma", çaresi kenar dolgusu. §3.1'deki metal→zemin tablosunun kaynağı.

### 7.6 Editoryal still-life sözlüğü — §2'deki "desenli gölge" kararının gövdesi

Bu tarama, `editorial` yönünün ürettiği kareler "sade" bulunduğunda yapıldı: editoryal still-life'ı katalog
karesinden ayıran araçların gerçekte neler olduğunu bulmak için.

- [V-Flat World — gobo ile gölge desenleri](https://vflatworld.com/blogs/behind-the-scenes/creative-shadow-patterns-using-light-gobos-food-photography-hudi-greenberger) ·
  [DIY Photography — sert vs yumuşak ışık, still-life](https://www.diyphotography.net/hard-light-vs-soft-light-and-how-it-applies-to-still-life-food-and-product-photography/) ·
  [Click Love Grow — sert ışıkla 10 still-life fikri](https://clicklovegrow.com/10-still-life-photo-ideas/) —
  **gobo = listenin 1 numarası**; sert ışık dokuyu ve dramı taşıyan şey. §2'deki cümle değişikliğinin kaynağı.
- [Great Big Photography World — 2026 trendleri](https://greatbigphotographyworld.com/photography-trends/) —
  stüdyoda jel+gobo ile "altın saat"; direct flash; hiper-gerçek makro.
- [Timothy Hogan Studio — kuyum fotoğrafının geleceği](https://www.timothy-hogan.com/resources/future-of-jewelry-photography) —
  **ne YAPILMAMALI:** aşırı cilalı/steril görüntü. "Altın altın gibi, elmas elmas gibi okunsun"; el emeğinin izi
  kalsın. Kuzey yıldızımızla birebir örtüşüyor.
- [Lenflash](https://lenflash.com/blog/creative-jewelry-photography-ideas.html) ·
  [Welpix](https://welpix.com/creative-jewellery-photography-ideas/) ·
  [Clipping Path Zone](https://clippingpathzone.com/creative-jewelry-photography-ideas-you-must-try-now/) ·
  [Photta — atmosferik editoryal](https://www.photta.app/resources/jewelry-lifestyle-photography) — malzeme
  gerilimi (cilalı metal ↔ kum/beton/kırık karo/arduvaz), ayna, kontrollü su/buz, **mat kumaş — saten asla**.
  Bunların hiçbiri `editorial` satırına girmedi; gerekçesi §2'deki tabloda (başka yönlerin alanı ya da açı
  kilidi).

---

## 8. Bakım Kuralları

- **Çeyreklik model/fiyat denetimi:** sıra otoritesi = bağımsız arenalar (A/M/AA); fal sayfası =
  fiyat/spec gerçeği. Üretici blogu tek başına kanıt değil. Her fal linki açılıp 200 teyit edilir; her
  fiyat canlı sayfadan KuyumSmart I/O ölçüsünde yazılır.
- **Kanıt disiplini korunur:** yeni yaratıcı kural `(n/22)` sayımına yeni kaynak ekleyerek ya da
  `(kaynak)` etiketiyle girer; etiketsiz kural kabul edilmez.
- **Yaratıcı kararlar kendi feedback verimizle doğrulanır** (favori/indir/ürüne-bağla +
  kazanan-varyasyon istatistiği); dış kaynak yalnız başlangıç gerekçesidir.
- **Ne zaman güncellenir:** yeni model · fal fiyat değişimi · arena sıra kayması · feedback'in gösterdiği
  yeni desen · A/B sonuçları.

### Kavram Sözlüğü

- **Fidelity (sadakat):** AI çıktısının yüklenen gerçek ürüne bağlılığı. Düşük = "benzer ama farklı" ürün.
- **Reference-guided edit:** Ürünü referans + prompt verip modele tüm görseli yeniden render ettirme.
- **CreativeBrief:** Prompt'tan önce gelen yapılandırılmış yaratıcı karar — yön + planlar + kanal + tip +
  metal rengi + kullanıcı yönü (§5.1). Prompt bunun render'ı.
- **CreativeDirection:** Modelin her üretimde yeniden yorumladığı gevşek "dünya" cümlesi — donmuş sahne
  değil, ama her zaman **somut bir sunumu** adlandırır (§5.5).
- **`ICreativeSetPlanner` / `CreativeScenePlan`:** Job başına tek çağrıda tüm varyasyonları kaynak görselle
  birlikte planlayan vision LLM seam'i + ürettiği yapılandırılmış yaratıcı katman
  (concept/surface/composition/lighting/colorRelation/propApproach). Aynı çağrı `jewelryType` ve
  `metalColour`'ı da tespit eder (§5.2/§5.3).
- **`MetalColour`:** Ürünün metal ton ailesi — `system_prompt`'a pozitif kilit olarak eklenen, hiç
  saklanmayan (transient) alan (§5.2).
- **Bakış açısı:** Her render'da kaynak fotoğrafınki — açılış cümlesinde kod emreder, planlayıcı karar
  vermez (§5.6).
- **RenderRecipe:** Bir varyasyonun saklanan "görünümü" — yön anahtarı + plan + kullanıcı yönü;
  reproduce'in kaynağı (§5.6).
- **Ground truth:** Korunması gereken asıl veri = yüklenen ürün fotoğrafı.
- **MP / 1K-2K-4K:** 1K≈1024px (~1 MP), 2K≈2048px (~4 MP), 4K≈4096px (~8 MP).

### İlgili Dokümanlar

[AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) · [IMAGE-MANAGEMENT.md](../platform/IMAGE-MANAGEMENT.md)
