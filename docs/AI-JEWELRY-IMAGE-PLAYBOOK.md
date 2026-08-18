# AI Kuyum Görsel Üretim Playbook'u

> **Ne bu doküman:** AI Studio'nun ürettiği görselin **standardı** — sistem buna göre kurulur, her değişiklik
> buna göre yargılanır. Kanıt tabanı, girdi çekimi, vendor prompt reçetesi, yaratıcı standart ve model seçimi.
> **İmplementasyon:** [AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) (kredi, pipeline, entity, composer, config).
> **Bugünkü model:** **Nano Banana 2** (`fal-ai/nano-banana-2/edit`, sosyal + premium) — gerekçe §6.
> **Son güncelleme:** 2026-08-16. Tarihçe git log'unda; burada yalnız bugünkü standart yazılıdır.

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

**Fiyat gerçeği:** Pebblely perakendesi $19/ay 200 görsel (≈$0.095/görsel). Bu rakam bizim fal
**COGS'umuza** ($0.08 1K / $0.12 2K) yakın, ama karşılaştırma perakende↔perakende yapılmalı: bizim kredi
perakendemiz Social ≈$0.60-0.75/görsel → **brüt marj ~%85-90.** Rekabet stratejisi fiyat değil, dikey
değer. Fiyat baskısı gelirse maliyet kaldıraçları hazır: Social tier'ı Seedream v5-lite'a A/B ($0.035),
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

**Cutout (arka plan silme) varsayılan KAPALI** (`SkipBackgroundRemoval=true` → doğrudan-gönder). Karar
A/B-1'e (5 gerçek ürün × 2 yol, aynı prompt+seed, tek fark cutout) ve sektör kanıtına dayanıyor: 4 temiz
çiftte kalite **başa baş**; en dağınık fotoğrafta iki yol da kurtaramadı (direkt yol üretimi reddetti,
cutout yanlış kesti). NB2 in-context editing ürünü zaten yerinde korur ve cutout ince zincir/tırnak/
şeffaf-taş kenarını yanlış kesip **kendisi bozulma sebebi** olabiliyor. Kod duruyor, `false` ile opt-in
yedek. **Asıl ders: girdi kalitesi belirleyici** (§3).

**Girdinin sahnelemesi plana sızıyordu — planner kuralı 11 (2026-08-17).** Ölçüm: tek bir kolye, kuyumcunun
yeşil süet dükkân büstünde çekilmiş; 3 job / 5 varyasyonun **3'ünde** plan büst ya da kaide istedi
(`"...vignette with display bust"`, `"low-profile suede bust only"`, `"minimal pedestal bust display"`), ve
biri paleti de kopyaladı (`"desaturated greens"`) — konsept, aksesuar **ve** renk, fotoğrafın çekildiği
tezgâhtan aktarılmış. Render'lar planlara sadıktı; **kusur plandaydı.** Bu doğrudan §1'in kendi kanıtını
çiğniyor: kolyede doğal drape 5/22, büst 2/22 → **büst opsiyon, default değil.** Düzeltme kaynağı silmek
değil (cutout kararı yukarıda duruyor): `CreativePlannerContract` kuralı 11, girdideki büst/stand/tepsi/
el/kumaş/tezgâhı **çekim aksesuarı** ilan edip plana taşınmasını yasaklıyor. **Büst yasak değil** — yönün ve
takı tipinin seçimi olarak kalıyor (on-model yasağının ikamesi, §5.5), yalnız kaynağın yankısı olarak değil.
Doğrulama: aynı kaynakla birkaç job koşup `RecipeJson`'daki `concept`/`propApproach` dağılımına bakmak;
taban 5/3.

**Kumaş kat kat biniyor — tek yönün derdi, motorun değil (ölçüm 2026-08-17).** Prod'da 116 plan, yalnız
planın kendi dilimi sayıldı (prompt yön cümlesini birebir taşıdığı için tüm prompt üzerinden sayım
**totoloji** verir — `fabric-silk`'in "%100 kumaş"ı böyle bir yanılgıydı). Plan başına tekstil ifadesi:

| Yön | Plan | 0 | 1 | 2 | 3+ | Ort. |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `fabric-silk` | 14 | 1 | 0 | 4 | **9** | **3.00** |
| `gift-box` | 4 | 0 | 1 | 2 | 1 | 2.00 |
| `dark-luxury` | 22 | 1 | 3 | 17 | 1 | 1.82 |
| `soft-studio` | 35 | 13 | 17 | 1 | 4 | 0.94 |
| `marble-stone` | 14 | 12 | 1 | 1 | 0 | 0.21 |
| `white-packshot` · `bold-color` · `editorial` · `natural-organic` | 17 | 17 | 0 | 0 | 0 | 0.00 |

Örnek plan (asset 305): `"elegant silk drape cradle, staged on smooth silk sweep, … styled with low-profile
silk cushion"` — tek sahnede **üç ayrı ipek nesne**, her biri başka eksenden
(`concept`/`surface`/`propApproach`). Kural 4 bunu yakalayamaz: o bir set İÇİNDEKİ planlar arası tekrarı
yasaklıyor, tek planın EKSENLERİ arası tekrarını değil. Kod ayrıca prop'u zorunlu kılıyor — *"the planned
props **belong in frame**"* — yani `propApproach` kumaş dediğinde model onu sessizce atlayamıyor.

**Ve üstüne yön cümlesinin MENÜSÜ biniyor — asıl kusur bu.** `fabric-silk`'in cümlesi aynen:
*"softly draped **silk, satin or velvet** fabric in warm neutral tones"*. Yazan "biri" demek istedi, ama bu
cümle prompt'a birebir giriyor ve **görüntü modeli "or" işletmiyor** — gördüğü üç malzeme adını sahneye
koyuyor. Bu, §5.4'teki negatif-liste dersinin aynı sınıfı: modelin negatif vektörü yok, *"Avoid ribbons"*
kurdeleyi sahneye **sokuyordu**; aynı şekilde **menü, alışveriş listesine dönüyor**. Asset 305 bunu kanıtlıyor:
plan üç eksende de **tek** malzeme (ipek) seçmiş, kararsız değil — ama karede saten ve kadife **de** var,
yani fazladan malzemeler planın değil, cümlenin.

Aynı "or menüsü" kusuru şu cümlelerde de duruyor (**henüz dokunulmadı**, sıra `fabric-silk` düzelip ölçülünce):
`dark-luxury` = *black stone, glass **or** velvet* · `gift-box` = *suede **or** velvet* + ikinci bir menü
(*on its lid, beside the box, **or** set inside it* — açık ve kapalı kutuyu aynı anda sipariş edebilir) ·
`marble-stone` = *marble **or** natural stone* · `natural-organic` = *wood, greenery **or** raw stone*.

Render'lar planlara sadıktı; **kusur plan + cümlede.**

**Ama çözüm planner sözleşmesi DEĞİL.** Sahne başına tek-tekstil kuralı yazıldı ve **bilerek geri alındı**:
11 yönü bağlayıp 1 yönün derdini çözüyor, ve iki doğru şeyi bozuyordu — `gift-box` süet kutuyu kumaş masada
tutamazdı, `dark-luxury` kadife fonun yanına kadife bir not koyamazdı. 11 yönün 7'si zaten 0.0–0.2 bandında.
Sebep de yerel: diğer her yönün cümlesi bir **nesne** adlandırıyor (`"polished marble slab"`,
`"premium suede or velvet jewelry box"`, `"bold single-colour sweep"`), bu yüzden eksenlere farklı şeyler
kalıyor. `fabric-silk`'in cümlesi yalnız bir **malzeme** adlandırıyor — o zaman ipek hem `surface`'in hem
`concept`'in hem `propApproach`'ın en bariz cevabı oluyor. Düzeltmenin yeri o yönün **kendi cümlesi**; paylaşılan
altyapıya özel durum koymak yanlış kat.

**Planlanan düzeltme** (tek satır, tek yön, `CreativeDirections` satırı): menüyü cümleden çıkar, malzeme
seçimini plana bırak — *"one soft fall of draped textile in warm neutral tones"*. Görüntü modeli tek kumaş
görür; hangisi olduğunu planın `surface` ekseni söyler ve o eksen varyasyon başına zaten ayrışmak zorunda
(sözleşme kuralı 2). Çeşitlilik kaybolmaz, **katmanın içinden kareler arasına** taşınır. Doğrulama: aynı
kaynakla bir job koşup plan başına tekstil sayısını ölçmek; **taban 3.0**.

> Bu, ürünün karedeki payıyla (`SubjectScale`) da karıştırılmamalı: şikâyet "ürün küçük" değil, "kumaş çok
> katlı"ydı. `ShotBalanced`'a bilerek dokunulmadı.

### Aynı sınıfın ikinci kusuru: cümlenin YANLIŞ ŞEYİ adlandırması — `editorial`

`fabric-silk`'te cümle doğru şeyi (bir dünyayı) yanlış biçimde (menü olarak) adlandırıyordu.
`editorial`'de cümle **yanlış şeyi** adlandırıyordu, iki kez. İlk hâli bir **kompozisyon** yazıyordu
(*"a styled editorial composition with generous negative space"*) — o planner'ın kendi ekseni, bir yer değil,
yani görüntü modeline kuracak bir mekân verilmiyordu. Düzeltilmiş hâli bir yer yazdı ama **yanlış yeri**:
*"a spare, gallery-like set — one clean surface under a wide open field of light"* = `soft-studio`'nun dünyası,
daha geniş kenar boşluğuyla. İki cümle yan yana konduğunda aralarındaki tek fark `SubjectScale` kalıyordu —
"Editoryal" seçen kuyumcu, uzaklaşmış Soft Studio satın alıyordu.

**Ölçüm — 2026-08-17'nin 6 üretim planı (asset 322-327, job 178-180):**

- **6 planın 4'ü zaten "no props" demiş** (323, 324, 326, 327). Yani composer'ın `SceneStyling` maddesinin bu
  yöne aksesuar dayattığı şüphesi **yanlıştı**; planner burada doğru davranıyor, paylaşılan hiçbir maddeye
  dokunmak gerekmedi.
- Yükseltilmiş blok görüntüsü planın `surface` ekseninde **tek kelimeden** geldi: **"slab"**. 326'da
  (*matte white acrylic slab*) ve 327'de (*pale honed marble slab*) **yükseltilmiş blok**, 323'te
  (*pale polished concrete slab*) **düz zemin** oldu — "sweep" diyen iki plan (322, 324) ise düz geldi.
- **Ama fail planlayıcı değil.** Sözleşme kuralı 10 geçerli düzlemler arasında *"a slab"*ı zaten sayıyor ve iki
  planın ikisi de `propApproach = "no props"` demiş, yani **kaide sipariş etmemiş**. Bloğu **görüntü modeli
  uydurdu**. Bu yüzden çözüm, görüntü modelinin okuduğu **cümlede** (*"broad… across it"* = geniş bir düzlem);
  yalnız planlayıcının okuduğu `Avoid`'da **değil**. İlk taslak kaideyi orada yasaklıyordu — planlayıcıyı
  işlemediği bir kusurdan cezalandırmak olurdu.
- **Kaide düşman değil:** kural 10 kaideyi açıkça meşru sayıyor, yeter ki `surface` **onun üstünde durduğu şeyi**
  adlandırsın. Asset **325** bunun kanıtı: cilalı taş masa + üstünde krem kutu, düzgün zeminlenmiş bir editoryal
  kare. 326/327'nin kusuru, yükseltilmiş şeyin **bütün dünya** olması, altında hiçbir şey olmamasıydı.
- 326'nın planı **akrilik** istemiş ve kare 3D render gibi çıktı: akriliğin, yandan gelen ışığın yakalayacağı
  dokusu yok. Yüzey malzemesini planlayıcı seçtiği için bu yasak `Avoid`'da doğru yerde.
- 322, planının sipariş etmediği bir cam levha ile bir taş üretti (planı *tek* alçak kaide demişti).

**Kök sebep:** editoryalin sattığı şey **hava**, taşıyıcısı da **ışık** — alçak, tek yönden, şekli olan bir
gölge bırakan. Boşluk, mecranın yan etkisi (dergi başlığı oraya biner), vaadin kendisi değil. Boşlukla
başlayan cümle her seferinde katalog karesi üretti.

**Düzeltme** (tek satır, tek yön): cümle artık *"a **broad** matte surface of raw hand-finished material, under
one low raking light from a single side that throws a long soft-edged shadow across it"*. **Malzeme menüsü yok**
— `fabric-silk` deseni: kategori cümlede, somut malzeme planın `surface` ekseninde, o eksen varyasyon başına
ayrışmak zorunda olduğu için malzeme **kareler arasında** değişiyor.

`Avoid` yalnız **planlayıcının sahip olduğu eksenlerdeki** ölçülmüş yanlış cevapları taşıyor: akrilik/parlak
makine yüzeyi, gölgesiz düz dolgu ışığı, ürünün üstüne düşen gölge, ve "clutter" olarak yazılmış kalabalık
maddesi (çıplak `props` jetonu asla, `gift-box` ölçümü). Görüntü modelinin uydurduğu kusurlar buraya
**girmiyor** — kanal ayrımı bu listenin tek disiplini.
`CreativeDirectionCatalogTests` artık iki şeyi birlikte tutuyor: `editorial` ile `soft-studio` ışık ekseninde
ayrı, ve `Avoid` içine kaide yasağı geri sızmıyor.

**`Scale` bilerek `Airy` kaldı:** etkisi cümlenin etkisini okunamaz hale getirecek tek koldu, ayrıca bir katalog
testi `Airy`'yi bu satıra ayırıyor. Ama 327 izlenmeli — orada `Airy` ürünü karenin ~1/5'ine indirdi ve boncuk
kesimleri yumuşamaya başladı. Tekrarlarsa **sıradaki kol `Scale`**, tek başına.

**Bilerek yapılmayan:** editoryalin diğer yarısı **ölçek zıtlığı** (geniş karenin yanında makro kare) ve
**tek tarafa yığılmış** boşluk. İkisi de paylaşılan composer maddelerinde — açı bütçesi her kareyi ürünün
kendi fotoğrafına çakıyor, `Reframe` ise "her kenarda eşit boşluk" emrediyor. Değiştirmek, 1 yönü düzeltmek
için 11 yönü bağlamak olurdu: yukarıda geri alınan tekstil kuralıyla aynı yanlış kat.

**1. tur ölçümü — asset 332-337 (job 183-185), yeni cümleyle:** yönlü ışık planlayan **6/6** (önce 0/6),
yükseltilmiş blok **0/6** (önce 2/6), akrilik **0** (önce 1), düz/yayılmış ışık **0/6**. Altı planın altısında
zemin `hand-` ile başlıyor (alçı ↔ meşe kareler arasında dönüyor), yani kategori deseni tuttu. `Airy` taşmadı.
**"slab" kelimesi 2/6'da hâlâ var ve ikisi de düz zemin olarak render oldu** — kelime masumdu, kusur cümledeydi;
`Avoid`'a kaide yasağı koymamak doğru karardı.

### 2. tur: desenli gölge — "havalı ürün fotoğrafı" ile editoryal arasındaki fark

332-337 teknik olarak istediğini verdi ama kuyumcunun altı kare için verdiği hüküm **"sade"** oldu. Sebep
cümlenin kendi kelimesiydi: *"a long **soft-edged** shadow"*. Yönlü ışık geldi, ama ortaya çıkan şey ürünün
kendi tek gölgesi — dram yok.

Editoryal still-life'ın nasıl kurulduğuna dair kaynak taraması (§7.6) listenin başına **gobo**'yu koyuyor:
ışıkla sahne arasına konan herhangi bir şeyin zemine **desen** düşürmesi (panjur çizgisi, pencere kafesi,
yaprak). Eksik listemizde 10 araçtan 8'i yoktu; ama **desenli gölge, hem eksik hem yalnızca editoryale ait
hem de bizim yapabileceğimiz tek araç**:

| Eksik araç | Neden bu satıra eklenmiyor |
| ---------- | -------------------------- |
| Renk kararı (jel, monokrom) | `bold-color`'ın **bütün vaadi** bu — eklemek, editoryali soft-studio'ya benzetme hatasının bold-color sürümü |
| Malzeme gerilimi (kum, çakıl, kırık karo) | `natural-organic` + `marble-stone` alanı, ayrıca ölçülmüş menü tuzağı |
| Makro / ölçek zıtlığı | Açı bütçesi her kareyi ürünün fotoğrafına çakıyor — paylaşılan kod |
| Tek tarafa yığılmış boşluk | `Reframe` "her kenarda eşit boşluk" emrediyor — paylaşılan kod |
| Su, ayna, kasıtlı kusur | Her biri ayrı bir yön olacak büyüklükte |

**Yeni cümle:** *"a broad surface of raw hand-finished material under a single hard low raking light, **filtered
through something just out of frame so its pattern falls in crisp-edged shadow across the plane**"*. Somut gobo
adlandırılmıyor — "panjur, pencere ya da yaprak" üç deseni tek kareye yığardı; kategori cümlede, somut desen
planın `lighting` ekseninde, o eksen varyasyon başına ayrıştığı için **desen kareler arasında değişiyor.**

`Avoid`'a tek ekleme: desenin **ürünün üstüne düşüp onu karartması**. Çizgi bilekliğin üstünden geçerse
boncukları gizler ve üç renkli bir parçayı ikiye düşürür — desen zeminde kalmalı, ürün temiz ışıkta.

**Doğrulama bekliyor:** yeni bir `editorial` job'ı — (1) zeminde gerçekten **desen** var mı, (2) desen ürünün
üstünden geçmiyor mu, (3) kuyumcu artık "sade" diyor mu.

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

**Girdi arka planı atılacaktır** — estetikle işi yok, tek görevi ürünü **temiz ve renk-nötr kesmek.**
Kaçın: desenli yüzey, renkli zemin (metale renk sıçratır), parlak/yansıtıcı yüzey.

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
serbest metni + **planlayıcının ürettiği `CreativeScenePlan[]`** (§5.3) + **kod-sahipli `AngleFreedom`**
bütçesi (§5.6). Somut sahne (prop / palet / ışık / kompozisyon) **prompt'a elle yazılmaz — plan LLM'den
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
  "angle": "Subtle",
  "userDirection": null
}
```

> `RenderRecipe` yalnız yön anahtarı + plan + açı + kullanıcı yönü taşır (reproduce'in kaynağı); kanal
> saklanmaz, yeni job'dan gelir.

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

Metal rengi **hiç saklanmaz** — yalnız o job'un promptuna akar; reproduce vision'ı tekrar çağırmadığından
her zaman `Unknown`/genel kilit kullanır, eski ürünün rengi yeni ürüne asla sızmaz.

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
`colorRelation` · `propApproach`. **Kimlik/geometri/açı planın parçası DEĞİL** (açı bütçesi kod-sahiplidir,
§5.6). Planlayıcının sabit kuralları: (1) tüm planlar aynı yön ruhunda kalır, (2) planlar birbirinden **en
az 3 eksende** ayrışır, (3) aynı baskın sahne/prop düzeni sette **tekrar etmez** (4 hediye karesi 4 kez
kutu-kurdele olamaz), (4) ürün tipine uygun sunum, (5) kimlik/geometri/açıya **asla dokunmaz**, (6) yalnız
yapılandırılmış JSON, (7) `colorRelation` **yalnız sahne/prop paletini** tarif eder — ürünün metal rengini
asla adlandıramaz.

**Model:** Claude **Haiku 4.5** (vision + zorlanmış tool-call), config ile OpenAI gpt-5-mini'ye
çevrilebilir. Anthropic/OpenAI yeni **alt-işleyicilerdir**; tenant ürün görselleri fal.ai'nin yanında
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
serbest metin + "Farklı açı" / "Daha sade" sonuç-kartı eylemleriyle karşılanır. "true real-world size"
güvencesi her prompt'ta cümle olarak yaşar; canlı insan/el yasak.

### 5.4 Prompt şablonu

Kısa ve yapılandırılmış (fal: 1-3 cümle tatlı noktası; Google: sahneyi anlat). Somut sahne **plandan**
gelir — donmuş havuz da yok, serbest model-doldurma da yok:

Etiketli parçalar (`Scene: … Lighting: …`) bilinçle **bırakıldı** — Google'ın kendi rehberi "anahtar kelime
listesi yetmez, sahneyi anlatı olarak betimle" diyor. Aynı altı plan ekseni, aynı önem sırası, yalnız gramer
değişti; planlayıcı sözleşmesi aynı kaldı.

```
ANA PROMPT (yaratıcı — fal'ın "prompt" alanı):
1. AÇILIŞ+KADRAJ: "Using the provided photograph of the jewelry piece, restage it as a
                 photorealistic [SubjectScale çekim tipi], for a premium jewelry campaign."
                 (sahne referanslı iş → Google'ın çoklu-görsel kalıbı, §4.4)
2. YÖN:          "The setting is [yönün dünya cümlesi]."
3. SAHNE (plan):  "The scene is [concept], staged on [surface], framed [composition], in a
                 palette of [colorRelation], styled with [propApproach], lit by [lighting]."
4. ENTEGRASYON:   "Integrate the piece into the scene as a fully styled campaign shot rather
                 than a bare object on an empty background: the planned props belong in
                 frame, arranged with intent and always secondary to the piece."
5. YÜZEY (kod):   SurfaceMode → Grounded / Seamless / ConceptLed, üçü birbirini dışlar
                 (hiçbir prompt temas gölgesini aynı anda emredip yasaklayamaz).
6. IŞIK (kod):    "Hold one consistent white balance so the metal keeps its true colour."
                 ← ışığın şekli/sertliği/yönü burada YOK; o planın ekseni (3). Kod yalnız
                 beyaz ayarını tutar, çünkü o yaratıcı bir tercih değil KİMLİK meselesidir.
7. AÇI (kod):     SourceClose → "Use the piece's own photograph as the geometric anchor; keep
                 its original viewing perspective, and do not reveal or invent geometry of
                 the piece that this photograph does not show."
                 Subtle → "...you may make a subtle, plausible adjustment to its orientation
                 or viewing perspective when it improves the composition..."
8. KAMERA (kod):  "Shoot it on a 100mm macro lens at f/8 on a tripod, holding the whole piece
                 sharp from front to back."
9. KADRAJ (kod):  "Compose the frame fresh for this scene instead of inheriting the crop of
                 the piece's photograph..."
10. [USER]:      sanitize edilmiş serbest metin (varsa)

SYSTEM PROMPT (kimlik/koruma — fal'ın ayrı "system_prompt" alanı, deterministik kod):
11. SAHNE-REF:   [yalnız ikinci görsel varken, EN ÖNDE] "Take the jewelry only from the first
                 image..."
12. TASARIM KİLİDİ: "Keep the jewelry's design unchanged — preserve its exact metal colour,
                 stone count and layout, proportions, engraving and texture,
                 [tip-özel kuyruk §5.2]."
13. METAL RENGİ: "[tespit edildiyse] The piece is yellow gold — keep the metal a warm
                 yellow-gold hue; do not shift it toward rose, copper, or white/silver."
14. KISA KAPANIŞ: "Do not add text, letters, logos, watermarks, people or hands; keep every
                 prop secondary, never covering or cutting across the piece; do not redraw
                 the piece's geometry."
```

**En/boy oranı prompt'ta bilerek YOK** — her iki vendor'ın edit profili de onu modelin kendi `aspect_ratio`
alanında yolluyor; prompt'ta tekrarlamak gürültü.

> **Düşen ifadeler** (regresyon koruması `DirectionComposerTests.MeasuredHarmful`): `restrained styling`
> (sahneyi boşaltıyordu, planın aksesuarları çizilmiyordu) · `of the frame's long edge` (kesirli boyut
> emri; model her seferinde ~%50 döndü) · `Avoid ` (çıplak olumsuz isim listesi — modelin negatif vektörü
> yok, isimleri sahneye sokuyor) · `softbox` (kod ışığın şeklini emrediyordu ve planın `lighting` eksenini
> eziyordu — bkz. §2).

**İki kanalın ayrılışı bilinçli:** kimlik dili yaratıcı prompt'a hiç karışmaz — set içindeki her varyasyon
aynı `system_prompt`'u paylaşır (yön-agnostik), yalnız ana prompt planla değişir. Bu, planlayıcının dilinin
kilit-dilini asla görmemesini garanti eder (enjeksiyon savunması).

> **Kritik ayrım — yapıştırılmış-görüntü panzehiri.** Kimlik kilidi **tasarımı** dondurur (metal rengi,
> taş, oran, gravür, doku, montür) ama **ışığı, çevresel yansımayı ve temas gölgesini DONDURMAZ** — bunlar
> ortamsaldır ve yeni sahneye uyarlanmalıdır, yoksa ürün sahnenin üstüne "yapıştırılmış" görünür. Eski
> prompt kilit kuyruğunda `and reflections` + `appearance exactly as captured` taşıyordu; bu "yeni ışık
> yarat" talebiyle çeliştiği için model ürünü donduruyordu. Yeni yapı: **tasarım kilitli · açı korunur
> (tek yerde, ana promptta, kod-sahipli — "Farklı açı" edit'iyle çelişmesin diye `system_prompt`'ta
> DEĞİL) · ışık/yansıma/gölge sahneye entegre.**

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

1. Beyaz Packshot · 2. Yumuşak Stüdyo · 3. Mermer & Taş · 4. Kadife & Kumaş · 5. Hediye Kutusu ·
6. Karanlık & Dramatik · 7. Cesur Renk · 8. Doğal & Botanik · 9. Editoryal · 10. Beni Şaşırt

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

**Açı — "çapa, hapishane değil".** Planlayıcı **asla** açıya karar vermez; `AngleFreedom{SourceClose,
Subtle}` bütçesi **kod** tarafından sete dağıtılır. `SourceClose` kaynak görüş açısını olduğu gibi korur;
`Subtle` kompozisyonu iyileştirdiğinde ince/inandırıcı bir yönelim ayarına izin verir, aynı ana görünür
yüzeyleri korur, görünmeyen yüzey uydurmaz. **Büyük dönüşüm / arka-yan yüzey üretimi yok** — o, ayrı
risk-yönetimli **"Farklı açı"** sonuç-kartı eylemidir; tek-görselden yeni açı akademik olarak
under-constrained ([Zero-1-to-3](https://arxiv.org/abs/2303.11328)). Çoklu-referans (2-4 açı) daha güçlü
açı değişimine izin verir = **v-next**.

> **Açı tek başına çözmez:** kurdeleli kutu 4 kez varsa yüzüğü birkaç derece çevirmek aynı sahnenin
> varyantını verir. Gerçek çeşitlilik farklı sahne (plan) + farklı kompozisyon (plan) + küçük açı (kod)
> birlikte gelir.

**Recipe-reuse ("bu tarzda üret"):** `RenderRecipe` yön + plan + açı + **kullanıcı yönünü** saklar.
Reproduce bu boyutları yeni ürüne pinler — plan ürün-bağımsız yaratıcı yön olduğundan prompt yeni ürünün
kimlik kurallarıyla **yeniden derlenir**; kanal/oran yeni job'dan gelir; planlayıcı **tekrar çağrılmaz**.
Ham `ComposedPrompt` replay reddedildi (2000-char truncate + şablon evrimi); JSON tolerant okunur.

Tarifin **ikinci kaynağı** küratörlü İlham Galerisi'dir (`SourceInspirationId`) ve orada kullanıcı yönü bir
kalite özelliği olmaktan çıkıp **ifşa yoluna** dönüşür — kaynak kuyumcunun serbest metni her diğer
kiracının prompt'una uygulanırdı. Mekanizma ve promote akışı:
[AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) §6.1.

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
| 3 | [MAI-Image-2.5](https://fal.ai/models/microsoft/mai-image-2.5/edit) | ~.05 | evet | **2** | — | **3** | **Pasif fallback adayı.** İki sert kısıt: `aspect_ratio`'yu yok sayar; WebP girdiyi reddeder. Çok-aspect ana yol olamaz. |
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
Fallback = MAI $0.05 (pasif; yalnız fatura-oluşmamış hata sınıfı) · BG = BiRefNet v2 ·
**Print/4K = SeedVR2 $0.001/MP (4K≈1¢)** veya Topaz $0.08 — **piksel upscale, asla regenerate.**

**Yardımcı araçlar:** arka plan silme
[`fal-ai/birefnet/v2`](https://fal.ai/models/fal-ai/birefnet/v2) ·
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
- **`AngleFreedom`:** Açı için kod-sahipli bütçe (`SourceClose`/`Subtle`) — planlayıcı değil kod atar;
  "çapa, hapishane değil" (§5.6).
- **RenderRecipe:** Bir varyasyonun saklanan "görünümü" — yön anahtarı + plan + açı + kullanıcı yönü;
  reproduce'in kaynağı (§5.6).
- **Ground truth:** Korunması gereken asıl veri = yüklenen ürün fotoğrafı.
- **MP / 1K-2K-4K:** 1K≈1024px (~1 MP), 2K≈2048px (~4 MP), 4K≈4096px (~8 MP).

### İlgili Dokümanlar

[AI-STUDIO-SYSTEM.md](AI-STUDIO-SYSTEM.md) · [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md)
