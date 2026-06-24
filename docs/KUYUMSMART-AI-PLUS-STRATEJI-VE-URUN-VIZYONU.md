# KuyumSmart AI+ — Strateji, Ürün Vizyonu ve AI Studio Ürün Spesifikasyonu

**Son Güncelleme:** June 1, 2026

Bu belge, KuyumSmart AI+ için stratejik yönü, ürün konumlandırmasını, ilk teslim edilecek modülü, teknik kararları ve ticari modeli tek yerde toplar.

Bu belge, AI Studio ve ilgili AI kararları için referans doküman olarak okunmalıdır.

İlgili mevcut sistem belgeleri:

- Depolama ve görsel erişim mimarisi: [CLOUDFRONT-SIGNED-URLS.md](CLOUDFRONT-SIGNED-URLS.md)
- Abonelik ve modül kurgusu: [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md)
- Genel ürün bağlamı: [KUYUMSMART-AI-CONTEXT.md](KUYUMSMART-AI-CONTEXT.md)

---

## 1. Ürün Mimarisi ve İsimlendirme

### 1.1 Ana Çatı Ürün

**KuyumSmart AI+**, KuyumSmart içindeki tüm yapay zeka destekli içerik, görsel, kampanya ve medya üretim kabiliyetlerinin ticari ve ürünsel çatı adıdır.

Bu isim korunmalıdır çünkü:

- modüler genişlemeye uygundur
- pazarlama dilinde güçlüdür
- gelecekte birden fazla AI modülünü tek başlık altında toplar
- “tek feature” değil “ürün ailesi” hissi verir

### 1.2 İlk Teslim Edilecek Modül

İlk modülün adı:

> **AI Studio**

AI Studio, tek ürün fotoğrafından premium sosyal medya, katalog, kampanya ve e-ticaret görselleri üretmeye odaklanan ilk modüldür.

Bu ayrım bilinçlidir:

- **KuyumSmart AI+** satılan üst seviye değerdir
- **AI Studio** ise kullanıcıların ilk kullandığı somut üründür

### 1.3 Gelecekte Aynı Çatı Altına Girecek Modüller

| Modül                | Durum  | Amaç                                      |
| -------------------- | ------ | ----------------------------------------- |
| AI Studio            | Faz 1  | Görsel üretim, varyasyon, export          |
| AI Content Assistant | Faz 2  | Caption, hashtag, post metni, story metni |
| AI Campaign Engine   | Faz 3  | Sezon bazlı kampanya paketleri            |
| AI Brand Kit         | Faz 4  | Marka dili, renk, font, görsel tutarlılık |
| AI Reel Engine       | Faz 5+ | Video ve reel üretimi                     |

---

## 2. Vizyon

KuyumSmart AI+’ın amacı:

> Kuyumcuların ürün fotoğrafı, sosyal medya içeriği, kampanya görselleri ve dijital pazarlama süreçlerini birkaç tıklamayla profesyonel seviyeye taşımak.

Bu sistem yalnızca görsel üreten bir AI aracı olmayacaktır.

Uzun vadeli amaçlar:

- kuyumcuların dijital vitrini olmak
- sosyal medya ekiplerini küçültmek
- profesyonel çekim maliyetlerini azaltmak
- günlük içerik üretimini otomatikleştirmek
- AI destekli satış ve pazarlama asistanına dönüşmek

Uzun vadede KuyumSmart AI+, kuyum sektörü için Shopify + Canva + AI creative stack + campaign assistant birleşimine dönüşebilir.

---

## 3. Neden Bu Fikir Güçlü?

Kuyum sektörü:

- yüksek görsel kaliteye ihtiyaç duyar
- premium algıyla çalışır
- sosyal medyaya bağımlıdır
- profesyonel çekim maliyetleri yüksektir
- sürekli içerik üretmek zorundadır

## 4. İlk Kullanım Alanları

AI Studio ilk fazda en hızlı değeri şu içerik yüzeylerinde üretir:

- sosyal medya post görselleri
- kampanya görselleri
- ürün lansman görselleri
- katalog görselleri
- e-ticaret ürün görselleri
- WhatsApp / DM paylaşım görselleri

## 5. MVP Yaklaşımı

İlk fazda amaç geniş bir feature seti değil, dar ama güvenilir bir AI Studio üretim akışını doğrulamaktır.

### 5.1 MVP’de Olmaması Gerekenler

İlk sürümde şu özellikler yer almamalıdır:

- video üretimi
- reels generation
- gelişmiş katmanlı editör
- PSD export
- tam serbest custom preset builder
- ekip içi approval workflow sistemi
- ileri seviye fine-tune paneli

Önce ürün doğrulanmalıdır.

## 6. Girdi ve Referans Stratejisi

### 6.1 Girdi Stratejisi

V1 için önerilen karar nettir:

- 1 adet zorunlu ürün fotoğrafı
- ek referans fotoğrafı yok

Bunun nedeni şudur:

- mevcut seçilen ana model akışı, tek güçlü referansla daha sade ve anlaşılır ilerliyor
- birden fazla giriş fotoğrafı, UX karmaşıklığı getiriyor ama V1 değerini belirleyen ana unsur değil
- asıl değer, temiz ürün referansı + doğru preset + doğrudan kaliteli varyasyon üretiminde oluşuyor

Eğer ileride birden fazla ürün fotoğrafı gerçekten birinci sınıf ihtiyaç haline gelirse, bu ayrı bir advanced workflow olarak değerlendirilmelidir; V1 varsayımı olmamalıdır.

### 6.2 Çoklu Referans Görseli — Değerlendirme Notu

FLUX.2 [max] resmi dökümantasyonunda açıkça belirtilir: model, birden fazla referans görsel ile çalışırken bile "ürün kimliğini, oranları ve görsel tutarlılığı" koruyabilmektedir. Bu özelliğin kuyum sektörü için spesifik bir değeri vardır:

- Takının tek fotoğrafı genellikle tek açıyı gösterir; taş dizilimi, pençe yapısı, gravür ve bant kalınlığı gibi 3D geometri eksik kalır.
- İkinci bir referans görsel (örneğin makro detay çekimi ya da yan profil) modelin ürünü daha doğru anlamasını ve sahnelerken kimliği korumasını sağlayabilir.
- FLUX.2 [max] bu senaryoda daha az "hallüsinasyon" ve daha güçlü form sadakati sunma potansiyeline sahiptir.

**V1 kararı değişmez:** Tek referans görseli sade, anlaşılır ve düşük onboarding sürtünmeli bir akış sağlar; değer doğrulaması önce bu zeminde yapılmalıdır.

**V1.1 için güçlü aday:** Opsiyonel ikinci referans görsel (makro / detay çekimi) — zorunlu değil, isteğe bağlı. Bu, UX karmaşıklığını minimumda tutarken 3D form korumasını artırır.

**V2 için değerlendirme:** 2-3 açıdan çekilmiş referans seti ile yönlendirmeli çekim akışı (guided capture) — yüksek hacimli profesyonel kullanıcılar için ayrı bir workflow olarak düşünülebilir.

---

## 7. AI Studio Kullanıcı Akışı

### 7.1 Ana Akış

1. Kullanıcı ürün fotoğrafını yükler.
2. Sistem yükleme limitini, format kurallarını ve normalizasyon akışını uygular.
3. Backend render için kullanılacak referans görseli hazırlar.
4. Sistem kalite analizi yapar.
5. Sistem gerekirse ürünü arka plandan ayırır ve temiz referans görsel hazırlar.
6. Kullanıcı preset seçer.
7. Kullanıcı dropdown'dan üretilecek varyasyon adedini seçer.
8. Sistem seçilen adede göre varyasyon üretir.
9. Başarılı çıktılar tenant kütüphanesine kaydedilir.
10. Kullanıcı beğendiği varyasyonu seçer.
11. Kullanıcı isterse indirme boyutunu seçer.
12. Çıktıyı indirir veya ürün kaydına bağlar.

### 7.2 Varyasyon Sayısı Nasıl Seçilmeli?

Varyasyon sayısı kullanıcıya bırakılmalıdır; çünkü doğrudan kredi tüketir.

V1'de kullanıcı belirli paketlere zorlanmamalıdır. Doğru yaklaşım şudur:

- kullanıcı en az 1 varyasyon seçebilmelidir
- kullanıcı en fazla 4 varyasyon seçebilmelidir
- seçim serbest sayı girişiyle değil dropdown üzerinden yapılmalıdır
- dropdown seçenekleri 1, 2, 3 ve 4 olmalıdır
- varsayılan seçim 1 olmalıdır
- arayüz üretimden önce toplam kredi maliyetini açıkça göstermelidir
- sistem bu üst sınırı doğrudan ürün kuralı olarak uygular

Yani ürün mantığı şu olmalıdır:

- 1 kredi varsa 1 varyasyon üretebilmeli
- 2 kredi varsa 2 varyasyon üretebilmeli
- 4 kredi varsa 4 varyasyon üretebilmeli

Zorunlu paket mantığı yoktur; ancak tek işte maksimum 4 varyasyon sınırı vardır.

### 7.3 Render İş Yaşam Döngüsü

| Durum           | Açıklama                                                      |
| --------------- | ------------------------------------------------------------- |
| Uploaded        | Dosya yüklendi                                                |
| Validating      | Dosya tipi, çözünürlük, kalite ve güvenlik kontrolü yapılıyor |
| Rejected        | Girdi kabul edilmedi                                          |
| Cleaning        | Ürün ayırma ve referans temizleme adımı çalışıyor             |
| Rendering       | Çoklu varyasyon üretimi kuyruğa alındı                        |
| VariationsReady | Varyasyonlar hazır                                            |
| Completed       | Varyasyonlar kütüphaneye kaydedildi ve çıktı hazır            |
| Failed          | İş hata ile sonlandı                                          |
| NeedsReview     | Tutarlılık riski veya kalite şüphesi var                      |

### 7.4 Hata ve Uyarı Senaryoları

Belgede açıkça tanımlanmalıdır:

- düşük çözünürlüklü fotoğraf
- blur veya out-of-focus fotoğraf
- aşırı patlamış ışık
- ürünün kadraj dışında kalması
- background removal hatası
- queue gecikmesi
- model timeout
- ürün tutarlılığı riski
- yetersiz kredi

Kullanıcı “iş başarısız oldu” gibi genel hata değil, anlaşılır yönlendirici hata görmelidir.

### 7.5 Varyasyon, Kütüphane ve İndirme Mantığı

Bu belgedeki kredi ve ürün akışı şu mantıkla okunmalıdır:

- varyasyon: kullanıcıya doğrudan gösterilen aday görsellerdir
- seçilen varyasyon: kullanıcının indirmeyi veya ürün kaydına bağlamayı tercih ettiği çıktıdır
- indirme: seçilen varyasyonun farklı boyutlarda hazırlanmış kopyasıdır

Kredi tüketilerek üretilen tüm başarılı varyasyonlar tenant’ın AI Studio kütüphanesinde saklanmalıdır.

Bu sayede:

- kullanıcı ödediği görselleri daha sonra tekrar görebilir
- indirmese bile çıktılar kaybolmaz
- görseller ürün kaydına sonradan bağlanabilir
- tenant tarafında görsel geçmişi oluşur

Varsayılan ürün akışında indirme seçeneği, yeni render üretimi değildir.

Eğer kullanıcı tamamen başka bir kullanım amacı istiyorsa, yeni preset ile yeni akış çalıştırmalıdır.

Kritik ayrım şudur:

- preset, sahnenin ve görsel karakterin ne olacağını belirler
- indirme boyutu, seçilen varyasyonun hangi ölçüde teslim edileceğini belirler

Yani kullanıcı sosyal medya preset'i seçip onu ana e-ticaret görseline çevirmemelidir. E-ticaret istiyorsa e-ticaret preset'i, sosyal medya istiyorsa sosyal medya preset'i seçmelidir.

V1 için en sade karar şudur:

- kullanıcı preset seçer
- kullanıcı dropdown'dan üretilecek varyasyon adedini seçer
- sistem seçilen preset'e uygun oran ve kompozisyonda seçilen sayıda varyasyon üretir
- kullanıcı varyasyon seçer ve indirir
- bambaşka kullanım amacı isteniyorsa yeni preset ile yeni akış başlatılır

---

## 8. Varyasyon, Kütüphane ve Export Stratejisi

### 8.1 Varyasyon Stratejisi

V1'de düşük kaliteli preview aşaması yoktur. Amaç:

- kullanıcıya tek seferde satışa yakın kaliteli seçenek göstermek
- ürün kimliğini daha ilk ekranda bozmamak
- farklı modele geçişten doğacak drift riskini ortadan kaldırmak
- kullanıcıyı ikinci bir final bekleme adımına zorlamamak

### 8.2 Seed ve Yeniden Üretim Notu

Seed, farklı modeller arasında aynı görüntüyü korumaz. Bu nedenle V1'de ucuz bir modelden üretip sonra başka bir modele aynı kompozisyonu birebir taşıma mantığı kabul edilmemelidir.

Seed'in pratik ve güvenli kullanım alanı, aynı model içinde kontrollü iterasyondur.

Örneğin aynı FLUX.2 Pro edit akışında, aynı ürün referansı ve aynı seed ile yalnızca arka plan veya sahne materyali gibi sınırlı prompt değişiklikleri denenebilir. Bu, kompozisyonu tamamen sabitlemez; ancak aynı model içinde daha tutarlı tekrar üretim denemeleri yapmaya yarar.

Bu yüzden V1 kuralı şudur:

- modelden modele geçişte seed'e güvenilmez
- seçilen varyasyonu sonradan başka modelde birebir yeniden üretme vaadi verilmez
- seed, ileride aynı model içinde kontrollü reroll veya arka plan varyasyonu için yardımcı sinyal olarak değerlendirilebilir

### 8.3 AI Studio Kütüphane Mantığı

AI Studio kütüphanesi, üretilen görsellerin tenant bazlı kalıcı varlık katmanı olmalıdır.

Kütüphanede en az şu bilgiler tutulmalıdır:

- görsel URL'si
- tenant kimliği
- bağlı ürün kimliği varsa ilişkisi
- preset bilgisi
- kullanılan model bilgisi
- istenen varyasyon adedi
- seed bilgisi varsa metadata olarak
- üretim zamanı

Kütüphane davranışı şu şekilde olmalıdır:

- başarılı tüm üretilen varyasyonlar saklanır
- kullanıcı sonradan filtreleyebilir, indirebilir, ürüne bağlayabilir veya silebilir
- seçilen ve seçilmeyen varyasyonlar aynı işin çıktısı olarak birlikte görülebilir

### 8.4 İlk Faz İndirme Formatları

| Kullanım Alanı     | Format    | Not                                   |
| ------------------ | --------- | ------------------------------------- |
| Instagram Feed     | 1080x1350 | Ana sosyal medya formatı              |
| Instagram Square   | 1080x1080 | Çok amaçlı paylaşım                   |
| Story / Reel Cover | 1080x1920 | Dikey kullanım                        |
| WhatsApp Catalog   | 1080x1080 | Hızlı paylaşım                        |
| E-ticaret PDP      | 1600x1600 | Beyaz veya soft gri güvenli arka plan |
| Marketplace Safe   | 1500x1500 | Temiz arka plan, düşük yaratıcılık    |

---

## 9. Preset Sistemi

Presetler kullanıcıya prompt yazdırmak için değil, yüksek kaliteyi standartlaştırmak için vardır.

### 9.1 Kullanıcıya Nasıl Görünmeli?

Her preset kartında şu bilgiler görünmelidir:

- preset adı
- ne hissi verdiği
- hangi ürünlere uygun olduğu
- hangi kullanım alanında daha iyi sonuç verdiği
- yaratıcılık seviyesi: düşük / orta / yüksek

### 9.2 V1 Preset Kararı

İlk fazda kullanıcıya ek kavram çıkarılmamalıdır. Kullanıcı sadece preset görmelidir.

Sistem tarafında presetler hedef kullanım alanına göre etiketlenir:

| Grup                | Amaç                                              | Varsayılan Boyut Mantığı |
| ------------------- | ------------------------------------------------- | ------------------------ |
| Social / Campaign   | Sosyal medya, lansman, kampanya, vitrin etkisi    | sosyal oran              |
| Catalog / Ecommerce | Katalog, PDP, marketplace, teknik ticari kullanım | kare oran                |

Kullanıcı bunu teknik terim olarak görmemelidir. Sadece şunu hissetmelidir:

- sosyal medya preset'i seçtim, sosyal medya için 4 aday geldi
- e-ticaret preset'i seçtim, katalog / PDP için 4 aday geldi

Örnek:

- Minimal White Catalog seçilmişse kare katalog / PDP yönünde 4 aday gelir
- Instagram Luxury Portrait seçilmişse sosyal medya yönünde 4 aday gelir
- sosyal medya preset'inden ana marketplace görseli üretilmez
- marketplace preset'inden de dramatik reklam kreatifi beklenmez

### 9.3 Model Tarafında Nasıl Çalışmalı?

Kullanıcı tarafı sade olmalı; model tarafı ise yapılandırılmış olmalıdır.

Preset altyapısı şu alanları taşımalıdır:

- scene intent
- background type
- lighting pattern
- camera angle preference
- crop safety
- metal emphasis
- stone emphasis
- color temperature
- creativity range
- consistency weight
- negative prompt pack

### 9.4 Custom Preset Stratejisi

| Faz  | Destek                                 |
| ---- | -------------------------------------- |
| V1   | Hazır preset kütüphanesi               |
| V1.1 | Favori preset kaydetme                 |
| V2   | Tenant’a özel preset varyantı kaydetme |
| V3   | Gelişmiş custom preset builder         |

Tam serbest custom preset builder ilk sürüme alınmamalıdır.

---

## 10. Geniş Preset Kütüphanesi

Bu bölümdeki presetler, V1'de iki ana grupta okunmalıdır:

- Catalog / Ecommerce grubu: ticari doğruluk, temiz zemin, düşük yaratıcılık
- Social / Campaign grubu: dikkat çekicilik, kampanya etkisi, daha güçlü sahne karakteri

### 10.1 Premium Stüdyo Presetleri

| Preset                | Açıklama                                                 | En Uygun Kullanım                    | Yaratıcılık |
| --------------------- | -------------------------------------------------------- | ------------------------------------ | ----------- |
| Luxury Black Mirror   | Siyah parlak zemin, premium yansıma, kontrollü spotlight | Yüzük, tektaş, premium sosyal medya  | Orta        |
| Diamond White Light   | Temiz beyaz ışık, taş parlaklığı, katalog hissi          | Pırlanta, beyaz altın, katalog       | Düşük       |
| Ottoman Gold Heritage | Sıcak altın tonları, zengin ama kontrollü arka plan      | Altın bilezik, set, koleksiyon postu | Orta        |
| Midnight Velvet       | Koyu kadife hissi, lüks gölge oyunu                      | Premium kampanya, vitrin hissi       | Orta        |
| Champagne Editorial   | Yumuşak editoryal ışık, zarif premium ton                | Marka kampanyası, sezon lansmanı     | Orta        |
| Royal Emerald Glow    | Renkli taşları öldürmeden dramatik premium görünüm       | Zümrüt, safir, taş odaklı koleksiyon | Orta        |

### 10.2 Katalog ve E-Ticaret Presetleri

| Preset                   | Açıklama                                               | En Uygun Kullanım                     | Yaratıcılık |
| ------------------------ | ------------------------------------------------------ | ------------------------------------- | ----------- |
| Minimal White Catalog    | Temiz beyaz arka plan, düşük dikkat dağıtıcı unsur     | E-ticaret PDP, katalog                | Düşük       |
| Soft Gray Marketplace    | Pürüzsüz soft gri zemin, temiz ayrışma                 | Marketplace ve çok platformlu katalog | Düşük       |
| Clean Shadow Ecommerce   | Hafif gölge ile ürün ayrışması, güvenli ticari görünüm | D2C e-ticaret, butik mağaza vitrini   | Düşük       |
| Flat Lay Premium Catalog | Yukarıdan bakışa uygun düzen, temiz kompozisyon        | Takım ürünler, set sunumu             | Düşük       |
| Detail Zoom Macro        | Yakın plan detay vurgusu, taş ve işçilik odağı         | Taş işçiligi, özel tasarım ürünler    | Düşük       |
| Storefront Showcase      | Ürünü vitrin hissiyle gösteren kontrollü kompozisyon   | Online vitrin, koleksiyon listeleme   | Orta        |

### 10.3 Kampanya ve Sezon Presetleri

| Preset                    | Açıklama                                       | En Uygun Kullanım                 | Yaratıcılık |
| ------------------------- | ---------------------------------------------- | --------------------------------- | ----------- |
| Bridal Romance            | Romantik, yumuşak, parlak ama abartısız ton    | Düğün sezonu, alyans, set         | Orta        |
| Proposal Night            | Gece lüksü, koyu fon, dikkatli ışıltı          | Tektaş kampanyası, özel gün postu | Orta        |
| Anniversary Sparkle       | Kutlama hissi veren premium parlaklık          | Yıldönümü, hediye kampanyaları    | Orta        |
| Bayram Gold Campaign      | Sıcak, güven veren ve zengin altın tonları     | Bayram kampanyaları               | Orta        |
| Mother’s Day Elegant Gift | Duygusal ama rafine hediye estetiği            | Anneler Günü kampanyaları         | Orta        |
| Valentine Red Luxe        | Kırmızı ton destekli lüks romantik kompozisyon | Sevgililer Günü kampanyaları      | Orta        |

### 10.4 Sosyal Medya ve Dikkat Çekici Presetler

| Preset                    | Açıklama                                                | En Uygun Kullanım                         | Yaratıcılık |
| ------------------------- | ------------------------------------------------------- | ----------------------------------------- | ----------- |
| Instagram Luxury Portrait | Sosyal medya için güçlü odak ve yüksek dikkat çekicilik | Feed postu, reklam kreatifi               | Orta        |
| Instagram Story Focus     | Dikey formatı iyi dolduran, net odaklı kompozisyon      | Story, dikey kampanya kreatifi            | Orta        |
| Carousel Premium Set      | Birden fazla kart tasarımına uyabilecek seri görünüm    | Carousel kampanya setleri                 | Orta        |
| Summer Window Light       | Daha doğal, butik gün ışığı hissi                       | Günlük paylaşım, mağaza vitrini hissi     | Orta        |
| High Jewelry Macro Focus  | Yüksek detay ve taş/işçilik vurgusu                     | Close-up luxury içerik                    | Düşük       |
| Gemstone Color Fidelity   | Taş rengini korumaya öncelik veren kontrollü preset     | Renkli taşlı ürünler, katalog ve close-up | Düşük       |

---

## 11. Prompt Intelligence ve Product Consistency

Bu ürünün asıl farkı “prompt kutusuna iyi metin yazmak” değildir.

Fark şu sistemlerde oluşur:

- ürün tipine göre sahneleme kuralları
- metal tipine göre ışık yönlendirmesi
- taş tipine göre parlaklık ve renk koruma kuralları
- negatif prompt kütüphanesi
- referans görüntü ağırlığı
- yaratıcılık sınırı kontrolü
- güvenli crop ve kompozisyon kuralları
- kalite kontrol sonrası fallback / yeniden varyasyon akışı

### 11.1 “Kuyumu Biliyor” İddiası Nasıl Gerçekleşir?

Bu iddia veri sihriyle değil, ürün kurgusuyla gerçek olur.

Sistem şu bilgi katmanlarına sahip olmalıdır:

- ürün tipi sınıfları: yüzük, bilezik, küpe, kolye, set, tektaş, baget, zincir
- materyal sınıfları: sarı altın, beyaz altın, rose gold, pırlanta, renkli taş
- kullanım amacı: kampanya, katalog, e-ticaret, story, vitrin
- risk setleri: taş kayması, renk bozulması, desen kaybı, aşırı halüsinasyon

### 11.2 Tutarlılık Riskleri ve Koruma Önlemleri

| Risk                                    | Önlem                                                   |
| --------------------------------------- | ------------------------------------------------------- |
| Taşın şeklinin bozulması                | Reference-aware edit modeli + düşük yaratıcılık modları |
| Altın renginin sapması                  | Metal tipine bağlı renk guardrail                       |
| Desen veya işçiliğin kaybı              | Close-up güvenli presetler + consistency weight         |
| Ürünün gövdeden kopması                 | Crop safety + negative prompt + input validation        |
| Aşırı hayali arka plan üretimi          | Preset bazlı yaratıcılık limiti                         |
| Sosyal medya için fazla sıradan görünüm | Ayrı sosyal preset ailesi                               |

### 11.3 Kritik İlke

Kuyumculukta ürün değişemez.

Bu nedenle AI Studio’nun birinci kuralı:

> Güzel görüntü, ürün doğruluğunun önüne geçemez.

---

## 12. Teknik Mimari Kararları

### 12.1 Frontend

Belgede kullanılacak doğru varsayım:

- **Angular 21**
- **CSR (Client-Side Rendering)**

SSR bu faz için ana mimari karar değildir.

Sebep:

- ilk odak abonelikli uygulama içi kullanım
- SEO kritik akış değil
- auth ve tenant-state ekranları için SSR gereksiz karmaşıklık yaratır
- AI Studio değeri SSR’den değil, workflow ve çıktı kalitesinden gelir

Yükleme UX'i için frontend tarafında şu yaklaşım önerilir:

- frontend tarafı kullanıcıya dosya seçimi, yükleme limiti ve temel format geri bildirimi sunar
- yükleme ve normalizasyonun kanonik teknik kuralları 12.3.1 bölümünde tanımlanır

### 12.2 Backend

- **.NET 10**
- mevcut minimal API + application/infrastructure mimarisi ile uyumlu entegrasyon

Backend, frontend optimizasyonuna güvenmemelidir. Son karar noktası backend olmalıdır.

Bu yüzden backend tarafında:

- backend, frontend'den gelen dosyayı yeniden doğrulayan ve normalize eden otorite katmandır
- uygulanacak teknik kurallar 12.3.1 bölümünde tanımlanır

Amaç dosya boyutunu değil, megapikseli kontrol etmektir.

### 12.3 Depolama

Bu belge için önerilen varsayılan medya kararı:

- **S3 + CloudFront** kullanımı korunur
- AI asset depolaması da mevcut medya mimarisiyle uyumlu kurgulanır
- storage erişimi abstraction üzerinden tasarlanır

### 12.3.1 Yükleme Boyutu ve Normalizasyon Kuralı

Ham yüklenen fotoğraf kalıcı olarak saklanmak zorunda değildir.

Doğru yaklaşım şudur:

- kullanıcıdan büyük telefon fotoğrafı kabul edilebilir
- frontend tarafında yükleme limiti 10 MB olarak uygulanmalıdır
- frontend yalnızca JPEG, PNG ve WebP formatlarını kabul etmelidir
- frontend mümkünse görseli tarayıcıda optimize edip uzun kenarı 2048px bandına yaklaştırarak göndermelidir
- frontend optimizasyonu kullanıcı deneyimi ve ağ performansı içindir; nihai otorite değildir
- backend gelen dosyayı format, güvenlik ve çözünürlük açısından tekrar doğrulamalıdır
- backend render için kullanılacak giriş görselini uzun kenarı 2048px olacak şekilde normalize etmelidir
- fal.ai'a giden veri, bu normalize edilmiş işlem görseli olmalıdır
- AI Studio'nun kullanıcıya vaat ettiği nihai çıktı kalitesi yaklaşık 4 MP seviyesidir
- kare çıktıda pratik referans çözünürlük 2048x2048'tir; diğer oranlarda benzer MP seviyesi hedeflenir

Buradaki amaç:

- ağ gecikmesini azaltmak
- frontend upload limitini çıktı kalitesiyle karıştırmamak
- fal.ai megapiksel maliyetini kontrol altında tutmak
- gereksiz dev ham dosyaları sistemde taşımamaktır

### 12.3.2 Kalıcı Saklama Kuralı

Kalıcı olarak saklanması gereken varlık, kullanıcının ürettiği AI çıktılarıdır; ham yükleme dosyası değildir.

Bu nedenle:

- orijinal upload kalıcı kütüphane varlığı değildir
- upload, işleme tamamlanana kadar geçici girdidir
- geçici işlem dosyaları kısa ömürlü tutulup sonra silinebilir
- kalıcı saklama, üretilen varyasyonlar ve onların metadata'sı için yapılmalıdır

### 12.4 Neden R2 Değil?

R2 teorik olarak güçlü bir alternatiftir çünkü ücretsiz egress avantajı sunar.

Ancak bugünkü proje için varsayılan olarak seçilmemesinin nedenleri:

- mevcut ürün zaten S3 + CloudFront signed URL mimarisine sahip
- ikinci bir storage stack operasyonu böler
- mevcut ürün fotoğrafları ve AI asset’ler iki farklı dünyaya ayrılır
- migration kararı verilmeden R2 yazmak ürün belgesinde gereksiz karmaşa üretir

Bu yüzden karar şudur:

> AI+ ilk fazda mevcut medya stack’ine oturur. R2 ancak ileride tüm medya platformu taşınacaksa stratejik migration kararı olarak yeniden değerlendirilir.

### 12.5 Queue ve Background Orchestration

AI Studio için en iyi pratik yaklaşım:

- **Hangfire ilk fazdan itibaren kullanılsın**
- ilk storage tercihi **SQL-backed Hangfire** olsun
- **Redis** destekleyici katman olarak opsiyonel kalsın

### 12.6 Neden Hangfire?

AI render işi, sıradan HTTP request mantığıyla yönetilmemelidir.

Hangfire şu nedenlerle mantıklıdır:

- dayanıklı job yönetimi
- retry politikaları
- queue ayrımı
- concurrency kontrolü
- admin dashboard görünürlüğü
- scheduled cleanup ve tekrar işleme kabiliyeti

### 12.7 Redis Burada Ne İşe Yarar?

Redis bu ürün için zorunlu değildir; destekleyici katmandır.

Önerilen kullanım alanları:

- distributed cache
- geçici progress state
- rate limit desteği
- lock / idempotency desteği
- burst smoothing

---

## 13. AI Sağlayıcı ve Model Stratejisi

### 13.1 Sağlayıcı Kararı

İlk fazda **fal.ai** mantıklıdır çünkü:

- birden fazla model ailesine erişim sağlar
- arka plan temizleme ve edit üretimi tek sağlayıcı altında toplamaya izin verir
- ileride video, utility ve training akışlarına genişleyebilir

### 13.2 Model Seçim İlkesi

Tek bir model her aşamayı yönetmemelidir.

Doğru yaklaşım:

- varyasyon üretimi için güçlü edit model
- background removal için ayrı utility model

V1 için daha da net karar şudur:

- düşük kaliteli preview modeli kullanılmaz
- kullanıcıya doğrudan güçlü edit modelden üretilmiş varyasyonlar gösterilir
- MVP benchmark başlangıcı FLUX.2 Pro edit ile yapılır
- FLUX.2 Max edit, ürün kimliği korunumu yetmezse premium fallback olarak değerlendirilir

### 13.3 Önerilen İlk Benchmark Kümeleri

Bu doküman için artık tek bir modeli peşinen kazanan ilan etmek yerine, resmi ürün konumlandırmasına göre kısa bir benchmark kümesi belirlemek daha doğrudur.

| Katman                        | İlk Aday           | Neden                                                                  |
| ----------------------------- | ------------------ | ---------------------------------------------------------------------- |
| Arka plan ayırma              | BiRefNet v2        | İnce kenar ayrımı için güçlü aday, maliyet sabit image başı değil      |
| Dengeli edit adayı            | FLUX.2 Pro edit    | Referans görsel girdisi, hız/kalite dengesi, production workflow odağı |
| En yüksek FLUX sadakati adayı | FLUX.2 Max edit    | Resmi olarak en yüksek visual fidelity ve commercial production odağı  |
| Eski nesil edit kontrol adayı | FLUX.1 Kontext Pro | Character consistency ve scene transformation tarafında hâlâ güçlü     |

### 13.4 Resmi Sinyaller ve Nihai Okuma

Kuyumculukta asıl metrik yalnızca estetik kalite değildir; ürün kimliğinin korunmasıdır. Bu yüzden resmi model sayfaları karar için güçlü sinyal üretir, fakat taş dizilimi, form, tırnak yapısı ve işçilik korunumu yine de benchmark ile doğrulanmalıdır.

Dayanaklar kısaca şunlardır:

- BFL resmi fiyat sayfasında FLUX.2 Max için ilk MP 0.07 USD, ek MP 0.03 USD ve referans görsel 0.03 USD / MP olarak geçer
- BFL resmi fiyat sayfasında FLUX.2 Pro için ilk MP 0.03 USD, ek MP 0.015 USD ve referans görsel 0.015 USD / MP olarak geçer
- BFL resmi fiyat sayfasında FLUX.2 Flex için output ve referans tarafında 0.05 USD / MP mantığı açıkça yazılır
- BFL resmi FLUX.2 overview sayfasında Pro için reference image input desteği, Max için en yüksek visual fidelity ve commercial production odağı belirtilir
- BFL resmi Kontext overview sayfasında Kontext Pro, image input ile precise regional edits ve çok turlu consistency akışıyla konumlanır

Bu sinyallere göre belge şu çerçevede okunmalıdır:

- FLUX.2 Max edit, FLUX ailesi içinde en güçlü fidelity ve ürün sadakati adayıdır
- FLUX.2 Pro edit, hız ve maliyet dengesi nedeniyle MVP için ilk benchmark adayıdır
- FLUX.1 Kontext Pro, ana varsayılan değil; karşılaştırma setindeki kontrol modelidir
- FLUX.2 Flex, tipografi ve esneklik tarafında güçlüdür; ancak ürün kimliği koruma sorusu nedeniyle ikinci benchmark halkasında tutulmalıdır

### 13.5 FLUX.2 Model Ailesi — Resmi Kullanım Alanı Karşılaştırması

BFL'nin resmi dökümantasyonundan alınan aşağıdaki tablo, model seçim kararlarını desteklemek için buraya eklenmiştir. AI Studio için birincil referans satır **Product Marketing**'dir.

| Kullanım Alanı | FLUX.2 [max] | FLUX.2 [pro] | FLUX.2 [flex] | FLUX.2 [klein] |
| --- | --- | --- | --- | --- |
| **Product Marketing** | En yüksek kalitede, marketplace'e hazır ürün fotoğrafı. Tutarlı ve profesyonel çıktı. | Ölçekli reklam üretimi; sosyal medya kampanyası içerikleri. | Küçük detayları korurken metin overlay ekleme. | Ürün konseptlerini hızlı prototipleme ve iterasyon. |
| Movie Making | Yüksek sinematik kalite; ön-görselleştirme maliyetini düşürür. | Hızlı fikir üretimi; film banner'ları. | Jenerik, kredi gibi metin ağırlıklı içerik; reklam asset'leri. | Erken üretim için hızlı storyboard ve konsept görselleri. |
| Creative Design Platform (çok katmanlı abonelik) | En üst katman için premium model. | Pro aboneliğin omurgası; yoğun trafik. | Metin yerleşimi ve overlay; pro ve üst katta yer alır. | Giriş katmanı için ölçeklenebilir, hızlı ve düşük maliyetli üretim. |
| Food Imagery | Daha önce örneklenmiş görselin final retouching'i; yayına hazır hale getirme. | Cep telefonu yemek fotoğrafını upscale ederek iştah açıcı hale getirme. | Reklam içeriklerinde günlük metin/fiyat güncellemeleri. | A/B testi ve hızlı menü görseli varyasyonları. |

**AI Studio okuma çerçevesi:**

- Kuyum ürün fotoğrafı **Product Marketing** kategorisindedir.
- FLUX.2 [max], "marketplace-ready, polished, consistent" çıktı için resmi önerilen modeldir — bu kuyumculukta ürün kimliği korunumu gereksinimi ile örtüşür.
- FLUX.2 [pro], ölçekli üretim ve maliyet dengesi için doğru seçimdir; MVP benchmark başlangıç noktasıdır.
- FLUX.2 [flex], metin overlay veya fiyat etiketi gerektiren kampanya görsellerinde (örn. "% İndirim" badge'i) devreye alınabilecek destekleyici modeldir.
- FLUX.2 [klein], hızlı iterasyon ve düşük maliyetli prototipleme içindir; V1 kalite hedefiyle uyuşmaz.

> **Not:** Bu tablodaki konumlandırma BFL'nin genel kullanım alanı önerisine dayanır. Kuyumculuk özelinde taş dizilimi ve form sadakati benchmark ile doğrulanmalıdır (bkz. §13.3 ve §13.4).

### 13.6 Video ve Reel İçin Karar

Video ve reel üretimi roadmap’tedir. MVP’de yer almamalıdır.

Sebep:

- compute maliyeti yüksek
- ürün tutarlılığı daha zordur
- kalite beklentisi daha yüksektir
- ilk değer doğrulaması statik görsel taraftadır

---

## 14. Fiyatlandırma ve Ticari Model

### 14.1 Temel İlke

Platformun tüm modüllerini aynı fiyat birimiyle satmak sağlıklı değildir.

Her şey kullanıcı başı fiyat artışıyla satılırsa:

- fiyat mantığı bozulur
- modüllerin gerçek maliyet sürücüsü görünmez hale gelir
- büyük ekipler gereksiz cezalandırılır
- AI compute maliyeti yanlış eksende fiyatlanır

### 14.2 Önerilen Ticari Yapı

| Katman                        | Fiyatlama Mantığı                           |
| ----------------------------- | ------------------------------------------- |
| Çekirdek KuyumSmart           | Kullanıcı başı                              |
| RFID gibi operasyon modülleri | Tenant addon veya tenant + cihaz mantığı    |
| E-fatura                      | Tenant addon + belge hacmi mantığı          |
| E-ticaret                     | Tenant addon                                |
| AI Studio                     | Tenant bazlı prepaid stüdyo kapasite paketi |

### 14.3 Neden AI Studio Kullanıcı Başına veya Aylık Recurring Değil?

Çünkü AI maliyeti kullanıcı sayısıyla lineer artmaz.

Örnek:

- 2 kişilik ekip çok yoğun üretim yapabilir
- 10 kişilik ekip çok az render üretebilir

AI Studio tarafında bir ikinci sorun daha vardır: kullanım düzenli ve eşit dağılmaz.

- bazı kuyumcular sezonluk veya kampanya dönemlerinde yoğun üretim yapar
- bazıları aylarca çok az kullanır
- otomatik aylık kart çekimi bu segmentte gereksiz direnç üretir

Bu yüzden ilk fazda en doğru karar şudur:

- çekirdek KuyumSmart kendi SaaS mantığında kalır
- AI Studio seat bazlı satılmaz
- AI Studio için recurring abonelik açılmaz
- AI Studio tenant bazlı prepaid kapasite paketi ile satılır

### 14.4 AI Studio Lansman Kararı

AI Studio pazara aylık otomatik yenilenen abonelikle değil, tek seferlik satın alınan ve süreli kullanılan prepaid kapasite paketleri ile çıkmalıdır.

Bu yaklaşımın nedeni şudur:

- ödeme entegrasyonu ve tahsilat akışı sadeleşir
- başarısız recurring ödeme, kart güncelleme ve iptal akışları ilk faza taşınmaz
- esnaf tarafında "boşuna her ay para gidiyor" itirazı azalır
- peşin nakit akışı ürünün operasyonel maliyetini daha rahat taşır

### 14.4.1 Satılan Birim Nedir?

Bu belgede satılan birim final indirilen dosya sayısı değil, kredi ve üretim hakkıdır.

Temel tanım şu olmalıdır:

- 1 varyasyon = 1 kredi
- kullanıcı 1 kredi ile 1 varyasyon üretebilmelidir
- kullanıcı tek işte dropdown üzerinden 1 ila 4 varyasyon seçebilmelidir
- varsayılan seçim 1 varyasyon olmalıdır
- toplam kredi düşümü seçilen adet kadar olmalıdır
- aynı preset ile yeniden varyasyon istemek yeni kredi tüketimidir
- seçilmiş varyasyonun farklı indirme boyutları yeni kredi tüketmez

Bu ayrım kritiktir; çünkü kullanıcı son seçtiği görseli "tek çıktı" gibi görür, fakat sistem maliyeti varyasyon üretiminde oluşur.

### 14.4.2 Önerilen Prepaid Kapasite Paketleri

| Paket Adı             | Kredi | Geçerlilik | Paket Fiyatı | Efektif kredi fiyatı | Konumlandırma                |
| --------------------- | ----- | ---------- | ------------ | -------------------- | ---------------------------- |
| Butik Stüdyo          | 60    | 12 ay      | 45 USD       | 0.75 USD             | giriş seviyesi, düşük hacim  |
| Sezon Stüdyo          | 180   | 12 ay      | 120 USD      | 0.667 USD            | kampanya ve sezon yoğunluğu  |
| Pro / İmalatçı Stüdyo | 450   | 12 ay      | 270 USD      | 0.60 USD             | yüksek hacim, düzenli üretim |

Paket dili kullanıcıya şu şekilde anlatılmalıdır:

- aylık taahhüt yok
- tek seferlik satın alma var
- kredi 12 ay boyunca kullanılabilir
- yeni paket alındığında mevcut bakiye ile birlikte çalışır

### 14.4.3 Neden Doğrudan Kredi Dili Kullanılmalı?

"30 görsel" veya "100 üretim" dili ticari olarak çekici görünse de ürün mantığını yanlış temsil eder.

Sorun şudur:

- kullanıcı yalnızca seçtiği final görseli sayabilir
- kullanıcı bazen 1, bazen 2, bazen 3 veya 4 varyasyon isteyebilir
- sistem maliyeti üretilen toplam varyasyon adedinde oluşur
- reroll ve yeniden üretim de gerçek maliyet doğurur

Bu yüzden satış dili şu mantıkla kurulmalıdır:

- ana birim kredi olsun
- 1 kredi = 1 varyasyon mantığı kullanıcıya çok net anlatılsın
- kullanıcı dropdown'da 1 ila 4 arasında ne seçerse o kadar kredi tüketeceğini baştan görsün

### 14.4.4 Resmi Fiyat Çerçevesi ve Önemli Not

> Önemli Not: Bu tablodaki katkı mantığı ham model maliyetlerine göre okunmalıdır. Sunucu, ödeme komisyonu, retry ve operasyon maliyetleri benchmark evresinden sonra netleştirilecektir.

Bugün güvenle yazılabilecek baz operasyonlar şunlardır:

| İşlem / Model      | Resmi fiyat mantığı                                                         |
| ------------------ | --------------------------------------------------------------------------- |
| FLUX.1 Kontext Pro | 0.04 USD / image                                                            |
| FLUX.2 Pro edit    | ilk output MP 0.03 USD, ek input ve output MP 0.015 USD                     |
| FLUX.2 Max edit    | ilk işlenen MP 0.07 USD, ek işlenen MP 0.03 USD, input görseller de sayılır |
| FLUX.2 Flex        | output ve referans tarafında 0.05 USD / MP                                  |
| Bria RMBG 2.0      | 0.018 USD / generation                                                      |
| BiRefNet v2        | sabit image başı fiyat değil; compute-time bazlı                            |
| FLUX.1 Fill [pro]  | 0.05 USD / image                                                            |
| FLUX Outpainting   | ilk output MP 0.10 USD, ek output MP 0.10 USD, input image ücretsiz         |

Tam akış maliyetini belirleyen ana değişkenler şunlardır:

- kaç referans görsel verildiği
- varyasyonların hangi edit modeliyle üretildiği
- arka plan ayırma katmanının açılıp açılmadığı
- tek request ile çoklu varyasyon üretilip üretilmediği
- seçilen çıktı MP seviyesinin ne olduğu
- özellikle FLUX.2 Pro ve Max tarafında referans görsel kullanımının ek input maliyeti doğurduğu
- özellikle FLUX.2 Flex tarafında input ve output'un ayrı ayrı yuvarlanması nedeniyle maliyetin daha hızlı büyüyebildiği

### 14.5 Kredi Mantığı Önerisi

| İşlem                                          | Kredi                        | Açıklama                                                             |
| ---------------------------------------------- | ---------------------------- | -------------------------------------------------------------------- |
| 1 varyasyon üretimi                            | 1 kredi                      | Üretilen her aday görsel için temel kredi birimi                     |
| Dropdown'dan seçilen 1-4 varyasyon             | seçilen adet kadar kredi     | Varsayılan 1, maksimum 4 olacak şekilde kredi düşümü birebir yapılır |
| Aynı sayıda yeniden varyasyon üretimi          | istenen adet kadar kredi     | Kullanıcı aynı preset için yeni adaylar isterse                      |
| Aynı seçilen görselin farklı indirme boyutları | 0 kredi                      | Resize ve teslim boyutu; yeni AI sahnesi üretilmez                   |
| Aynı model içinde kontrollü yeniden varyasyon  | ileride ayrı kredi kuralı    | Aynı seed ve sınırlı prompt değişimiyle opsiyonel iterasyon          |
| Campaign pack                                  | 5 kredi                      | Kampanya şablonuna göre ekstra üretim mantığı olan ayrı paket        |
| Video / reel                                   | MVP dışı, ileride ayrı sınıf | Statik görsel mantığından ayrı fiyatlanmalı                          |

Bu yapı tek bir KalanKredi alanıyla değil, cüzdan ve hareket defteri mantığıyla ele alınmalıdır.

İlk faz için doğru ticari kayıt yaklaşımı şudur:

- her satın alma ayrı bir kredi lotu oluşturur
- her lot için satın alma tarihi ve son kullanım tarihi tutulur
- kredi düşümü lot bazlı ve denetlenebilir şekilde yazılır
- sistem hatasında veya başarısız işte otomatik iade kaydı oluşur
- promosyon, manuel düzeltme ve expiry ayrı hareket tipleri olarak işlenir

Bu yaklaşım hem kullanıcı itirazlarını hem de mali denetim ihtiyacını daha temiz yönetir.

### 14.6 Geçerlilik ve Son Kullanım Kuralı

AI Studio kredi paketleri için ilk faz kuralı şudur:

- satın alınan kredi lotu 12 ay geçerlidir
- en önce süresi dolacak kredi lotu önce tüketilir
- kullanıcı panelinde kalan toplam kredi ve en yakın expiry tarihi açıkça gösterilir
- expiry yaklaşırken kullanıcıya hatırlatma yapılır
- süre dolan kullanılmamış kredi ayrı expiry hareketi olarak kapanır

---

## 15. Başarı Ölçütleri

AI Studio için izlenmesi gereken ilk metrikler:

- ilk varyasyonlara ulaşma süresi
- varyasyon seçme oranı
- kredi tüketim hızı
- kredi refill oranı
- aktif AI tenant oranı
- consistency failure oranı
- export edilen görsel oranı

### 15.1 Önerilen İlk Operasyonel Hedefler

| Metrik                                      | Hedef                            |
| ------------------------------------------- | -------------------------------- |
| İlk varyasyon süresi                        | 20 saniye altı hedef             |
| Varyasyon seçme oranı                       | %25+                             |
| Consistency failure oranı                   | %5 altı                          |
| İlk 90 gün AI Studio paket satın alma oranı | uygun tenantlarda anlamlı büyüme |

---

## 16. En Büyük Riskler ve Önlemler

| Risk                  | Neden Kritik                              | Önlem                                                |
| --------------------- | ----------------------------------------- | ---------------------------------------------------- |
| Product consistency   | Kuyumculukta ürün bozulamaz               | Reference-aware model, guardrail, review state       |
| Aşırı karmaşık UX     | Kullanıcı prompt uzmanı değil             | Preset-first yaklaşım                                |
| Compute maliyeti      | Marjı bozar                               | Kredi sistemi, çoklu varyasyon sınırı                |
| Queue tıkanması       | Deneyimi bozar                            | Hangfire queue ayrımı ve concurrency limitleri       |
| Sağlayıcı bağımlılığı | Model değişimleri ürün kalitesini etkiler | Provider abstraction + model registry                |
| Fiyat karmaşası       | Satışı zorlaştırır                        | Seat ve compute’u ayıran ticari model                |
| Yanlış storage kararı | Operasyonel yük oluşturur                 | Ham uploadı geçici tutup üretilen assetleri saklamak |

---

## 17. Yol Haritası

### Faz 1 — AI Studio MVP

- upload
- kalite doğrulama
- preset seçimi
- gerekirse ürün temizleme
- çoklu varyasyon üretimi
- export formatları
- kredi sistemi

### Faz 1.1 — AI Studio Multi-Reference

- opsiyonel ikinci referans görsel desteği (zorunlu değil, "daha iyi sonuç için ekleyebilirsiniz")
- tercih edilen kullanım: makro/detay çekimi veya yan profil
- benchmark sonuçlarına göre önceliklendirilecek — açı sapması ve ürün bozulması görünürse V1'e alınır

### Faz 2 — AI Content Assistant

- caption
- hashtag
- story metni
- carousel metni
- ürün açıklaması

### Faz 3 — Batch Content Engine

- çoklu ürün seçimi
- seri varyasyon üretimi
- toplu export
- paylaşım hazırlık setleri

### Faz 4 — AI Brand Kit

- logo
- renk
- font
- marka tonu
- tenant’a özel preset varyantları

### Faz 5 — AI Campaign Engine

- takvim tabanlı kampanya önerileri
- sezon paketleri
- hediye dönemleri için otomatik öneri

### Faz 6 — Reel / Video Engine

- premium reel
- motion-based product reveal
- kısa kampanya videoları

---

## 18. Nihai Hedef

KuyumSmart AI+’ın nihai hedefi:

> Kuyumcuların tüm dijital içerik süreçlerini yöneten AI platformu olmak.

Bu ürün yalnızca görsel üretici olarak kalmamalıdır.

Uzun vadeli birleşik yapı şu katmanları tek sisteme toplayabilir:

- AI görsel üretim
- AI içerik üretim
- AI kampanya yönetimi
- AI marka tutarlılığı
- AI satış destek çıktıları
- AI trend ve içerik önerileri

Sektör standardı olma potansiyeli buradadır.
