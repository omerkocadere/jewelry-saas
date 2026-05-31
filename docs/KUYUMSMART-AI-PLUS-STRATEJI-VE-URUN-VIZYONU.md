# KuyumSmart AI+ — Strateji, Ürün Vizyonu ve AI Studio Ürün Spesifikasyonu

**Son Güncelleme:** May 30, 2026

Bu belge, KuyumSmart AI+ için stratejik yönü, ürün konumlandırmasını, ilk teslim edilecek modülü, teknik kararları ve ticari modeli tek yerde toplar.

Bu revizyonun amacı yalnızca vizyon yazmak değil; yanlış varsayımları temizleyip belgeyi gerçek ürün kararlarına yaklaştırmaktır.

İlgili mevcut sistem belgeleri:

- Depolama ve görsel erişim mimarisi: [CLOUDFRONT-SIGNED-URLS.md](CLOUDFRONT-SIGNED-URLS.md)
- Abonelik ve modül kurgusu: [SUBSCRIPTION-BILLING-SYSTEM.md](SUBSCRIPTION-BILLING-SYSTEM.md)
- Genel ürün bağlamı: [KUYUMSMART-AI-CONTEXT.md](KUYUMSMART-AI-CONTEXT.md)

---

## 1. Bu Revizyonda Düzeltilen Temel Noktalar

Önceki versiyonda güçlü bir vizyon vardı; ancak bazı noktalar belirsiz, bazıları ise mevcut projeyle uyumsuzdu. Bu versiyonda şu düzeltmeler yapıldı:

- Ürün adı netleştirildi: **KuyumSmart AI+** ana çatı ürün, **AI Studio** ise ilk teslim edilecek modül olarak tanımlandı.
- E-ticaret kullanım alanı görünür hale getirildi; ancak ürünün ana kimliği e-ticarete indirgenmedi.
- Sabit “4 preview” ifadesi ürün davranışı olarak korundu, ama mimari sınır gibi yazılmadı.
- “Kuyumu biliyor” iddiası soyut bırakılmadı; prompt intelligence, preset mantığı ve consistency guardrail'lerle somutlaştırıldı.
- Teknoloji kısmındaki varsayımlar güncellendi: mevcut repo gerçekliğine uygun olarak **Angular 21 + CSR** yaklaşımı benimsendi.
- Mevcut sistemde zaten kurulu olan medya hattı dikkate alındı: **S3 + CloudFront** varsayılan mimari olarak kabul edildi; R2 ancak tüm medya platformu taşınacaksa stratejik alternatif olarak bırakıldı.
- Background job tarafı netleştirildi: AI iş yükü için **Hangfire** ilk fazdan itibaren önerildi; **Redis** destekleyici ama zorunlu olmayan katman olarak konumlandırıldı.
- AI fiyatlandırması kullanıcı başı yerine **tenant addon + kredi tüketimi** mantığına çekildi.
- Platform genelinde “her modülde kullanıcı başı fiyat artırma” yaklaşımının uzun vadede sağlıksız olduğu net biçimde dokümana işlendi.

---

## 2. Ürün Mimarisi ve İsimlendirme

### 2.1 Ana Çatı Ürün

**KuyumSmart AI+**, KuyumSmart içindeki tüm yapay zeka destekli içerik, görsel, kampanya ve medya üretim kabiliyetlerinin ticari ve ürünsel çatı adıdır.

Bu isim korunmalıdır çünkü:

- modüler genişlemeye uygundur
- pazarlama dilinde güçlüdür
- gelecekte birden fazla AI modülünü tek başlık altında toplar
- “tek feature” değil “ürün ailesi” hissi verir

### 2.2 İlk Teslim Edilecek Modül

İlk modülün adı:

> **AI Studio**

AI Studio, tek ürün fotoğrafından premium sosyal medya, katalog, kampanya ve e-ticaret görselleri üretmeye odaklanan ilk modüldür.

Bu ayrım bilinçlidir:

- **KuyumSmart AI+** satılan üst seviye değerdir
- **AI Studio** ise kullanıcıların ilk kullandığı somut üründür

### 2.3 Gelecekte Aynı Çatı Altına Girecek Modüller

| Modül | Durum | Amaç |
| --- | --- | --- |
| AI Studio | Faz 1 | Görsel üretim, varyasyon, export |
| AI Content Assistant | Faz 2 | Caption, hashtag, post metni, story metni |
| AI Campaign Engine | Faz 3 | Sezon bazlı kampanya paketleri |
| AI Brand Kit | Faz 4 | Marka dili, renk, font, görsel tutarlılık |
| AI Reel Engine | Faz 5+ | Video ve reel üretimi |

---

## 3. Vizyon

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

## 4. Neden Bu Fikir Güçlü?

Kuyum sektörü:

- yüksek görsel kaliteye ihtiyaç duyar
- premium algıyla çalışır
- sosyal medyaya bağımlıdır
- profesyonel çekim maliyetleri yüksektir
- sürekli içerik üretmek zorundadır

Ama çoğu kuyumcu:

- profesyonel tasarımcı çalıştırmaz
- düzenli içerik çıkaramaz
- ürünlerini premium gösteremez
- görsel üretim sürecini standardize edemez
- e-ticaret ve katalog görsellerini profesyonel seviyede üretemez

AI burada sadece otomasyon değil, kalite standardizasyonu ve hız avantajı da sağlar.

---

## 5. Asıl Satılan Değer

Asıl satılan şey “AI image generation” değildir.

Asıl satılan değer şunlardır:

- zamandan tasarruf
- daha premium görünüm
- daha fazla sosyal medya paylaşımı
- daha profesyonel marka algısı
- daha fazla müşteri güveni
- daha fazla satışa dönüşme ihtimali
- ajans bağımlılığının azalması

Kuyumcu şu duyguyu yaşamalıdır:

> Ben artık ajanssız profesyonel içerik üretebiliyorum.

---

## 6. Konumlandırma

Ana konumlandırma cümlesi:

> Kuyumcular için AI destekli sosyal medya, kampanya ve ürün görsel platformu.

Bu konumlandırma güçlüdür çünkü:

- niş odaklıdır
- prompt yazdırmaz
- sektör bilgisi içerir
- kuyum estetiğini merkeze alır
- sosyal medya ile ticari çıktıyı aynı üründe birleştirir

### 6.1 E-Ticaret Bu Üründe Nerede Durur?

E-ticaret bu ürünün ana kimliği değildir, ama önemli bir kullanım alanıdır.

AI Studio aynı zamanda şu çıktıları da üretmelidir:

- temiz katalog görselleri
- beyaz arka planlı e-ticaret görselleri
- marketplace-safe görseller
- WhatsApp katalog ve ürün paylaşım görselleri

Yani e-ticaret görünür şekilde desteklenir; ancak ürün yalnızca “e-ticaret görsel aracı” gibi konumlanmaz.

---

## 7. AI Studio: İlk Faz Ürün Tanımı

### 7.1 MVP Amacı

AI Studio’nun ilk amacı:

> Tek ürün fotoğrafından, 30 ila 60 saniye içinde profesyonel kuyum görseli üretmek.

### 7.2 MVP Başarı Kriteri

İlk sürüm başarılı sayılmalıdır eğer kullanıcı:

- kötü veya sıradan bir ürün fotoğrafını yükleyip
- preset seçip
- hızlı preview’leri görüp
- final premium render alıp
- bunu sosyal medya, katalog veya e-ticaret için kullanabiliyorsa

### 7.3 MVP’de Desteklenen Kullanım Alanları

- sosyal medya post görselleri
- kampanya görselleri
- ürün lansman görselleri
- katalog görselleri
- e-ticaret ürün görselleri
- WhatsApp / DM paylaşım görselleri

### 7.4 MVP’de Olmaması Gerekenler

İlk sürümde şu özellikler yer almamalıdır:

- video üretimi
- reels generation
- gelişmiş katmanlı editör
- PSD export
- tam serbest custom preset builder
- ekip içi approval workflow sistemi
- ileri seviye fine-tune paneli

Önce ürün doğrulanmalıdır.

---

## 8. AI Studio Kullanıcı Akışı

### 8.1 Ana Akış

1. Kullanıcı ürün fotoğrafını yükler.
2. Sistem dosyayı doğrular.
3. Sistem kalite analizi yapar.
4. Kullanıcı preset seçer.
5. Sistem varsayılan olarak 4 hızlı preview üretir.
6. Kullanıcı isterse 4 yeni varyasyon daha isteyebilir.
7. Kullanıcı bir preview seçer.
8. Sistem final render üretir.
9. Kullanıcı uygun export formatlarını seçer.
10. Çıktıyı indirir veya ürün kaydına bağlar.

### 8.2 Neden Varsayılan 4 Preview?

4 preview, ilk faz için en dengeli varsayılandır.

Sebebi:

- 2 varyasyon çok dardır
- 8 varyasyon karar yorgunluğu ve gereksiz maliyet yaratır
- 4, yeterli çeşitlilik ile hızlı karar arasında dengeli noktadır

Ancak bu sayı mimari sınır değildir. Sistem ileride plan, preset veya kullanım senaryosuna göre farklı varyasyon sayıları destekleyebilir.

### 8.3 Render İş Yaşam Döngüsü

| Durum | Açıklama |
| --- | --- |
| Uploaded | Dosya yüklendi |
| Validating | Dosya tipi, çözünürlük, kalite ve güvenlik kontrolü yapılıyor |
| Rejected | Girdi kabul edilmedi |
| PreviewQueued | Preview üretimi kuyruğa alındı |
| PreviewReady | Preview’ler hazır |
| FinalQueued | Final render üretimi kuyruğa alındı |
| Completed | Final çıktı hazır |
| Failed | İş hata ile sonlandı |
| NeedsReview | Tutarlılık riski veya kalite şüphesi var |

### 8.4 Hata ve Uyarı Senaryoları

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

---

## 9. Preview, Final Render ve Export Stratejisi

### 9.1 Preview Stratejisi

Preview aşamasının hedefi mükemmel final kalite değildir. Amaç:

- hızlı seçenek göstermek
- sahne yönünü test etmek
- kullanıcıya karar verdirmek
- gereksiz final maliyetini önlemek

### 9.2 Final Render Stratejisi

Final render aşaması:

- daha yüksek kalite
- daha yüksek referans sadakati
- daha kontrollü ışık ve materyal işleme
- daha güvenli ürün koruma

odaklı olmalıdır.

### 9.3 İlk Faz Export Formatları

| Kullanım Alanı | Format | Not |
| --- | --- | --- |
| Instagram Feed | 1080x1350 | Ana sosyal medya formatı |
| Instagram Square | 1080x1080 | Çok amaçlı paylaşım |
| Story / Reel Cover | 1080x1920 | Dikey kullanım |
| WhatsApp Catalog | 1080x1080 | Hızlı paylaşım |
| E-ticaret PDP | 1600x1600 | Beyaz veya soft gri güvenli arka plan |
| Marketplace Safe | 1500x1500 | Temiz arka plan, düşük yaratıcılık |

---

## 10. Preset Sistemi

Presetler kullanıcıya prompt yazdırmak için değil, yüksek kaliteyi standartlaştırmak için vardır.

### 10.1 Kullanıcıya Nasıl Görünmeli?

Her preset kartında şu bilgiler görünmelidir:

- preset adı
- ne hissi verdiği
- hangi ürünlere uygun olduğu
- hangi kullanım alanında daha iyi sonuç verdiği
- yaratıcılık seviyesi: düşük / orta / yüksek

### 10.2 Model Tarafında Nasıl Çalışmalı?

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

### 10.3 Custom Preset Stratejisi

| Faz | Destek |
| --- | --- |
| V1 | Hazır preset kütüphanesi |
| V1.1 | Favori preset kaydetme |
| V2 | Tenant’a özel preset varyantı kaydetme |
| V3 | Gelişmiş custom preset builder |

Tam serbest custom preset builder ilk sürüme alınmamalıdır.

---

## 11. Geniş Preset Kütüphanesi

### 11.1 Premium Stüdyo Presetleri

| Preset | Açıklama | En Uygun Kullanım | Yaratıcılık |
| --- | --- | --- | --- |
| Luxury Black Mirror | Siyah parlak zemin, premium yansıma, kontrollü spotlight | Yüzük, tektaş, premium sosyal medya | Orta |
| Diamond White Light | Temiz beyaz ışık, taş parlaklığı, katalog hissi | Pırlanta, beyaz altın, katalog | Düşük |
| Ottoman Gold Heritage | Sıcak altın tonları, zengin ama kontrollü arka plan | Altın bilezik, set, koleksiyon postu | Orta |
| Midnight Velvet | Koyu kadife hissi, lüks gölge oyunu | Premium kampanya, vitrin hissi | Orta |
| Champagne Editorial | Yumuşak editoryal ışık, zarif premium ton | Marka kampanyası, sezon lansmanı | Orta |
| Royal Emerald Glow | Renkli taşları öldürmeden dramatik premium görünüm | Zümrüt, safir, taş odaklı koleksiyon | Orta |

### 11.2 Katalog ve E-Ticaret Presetleri

| Preset | Açıklama | En Uygun Kullanım | Yaratıcılık |
| --- | --- | --- | --- |
| Minimal White Catalog | Temiz beyaz arka plan, düşük dikkat dağıtıcı unsur | E-ticaret PDP, katalog | Düşük |
| Soft Gray Marketplace | Pürüzsüz soft gri zemin, temiz ayrışma | Marketplace ve çok platformlu katalog | Düşük |
| Clean Shadow Ecommerce | Hafif gölge ile ürün ayrışması, güvenli ticari görünüm | D2C e-ticaret, butik mağaza vitrini | Düşük |
| Flat Lay Premium Catalog | Yukarıdan bakışa uygun düzen, temiz kompozisyon | Takım ürünler, set sunumu | Düşük |
| Detail Zoom Macro | Yakın plan detay vurgusu, taş ve işçilik odağı | Taş işçiligi, özel tasarım ürünler | Düşük |
| Storefront Showcase | Ürünü vitrin hissiyle gösteren kontrollü kompozisyon | Online vitrin, koleksiyon listeleme | Orta |

### 11.3 Kampanya ve Sezon Presetleri

| Preset | Açıklama | En Uygun Kullanım | Yaratıcılık |
| --- | --- | --- | --- |
| Bridal Romance | Romantik, yumuşak, parlak ama abartısız ton | Düğün sezonu, alyans, set | Orta |
| Proposal Night | Gece lüksü, koyu fon, dikkatli ışıltı | Tektaş kampanyası, özel gün postu | Orta |
| Anniversary Sparkle | Kutlama hissi veren premium parlaklık | Yıldönümü, hediye kampanyaları | Orta |
| Bayram Gold Campaign | Sıcak, güven veren ve zengin altın tonları | Bayram kampanyaları | Orta |
| Mother’s Day Elegant Gift | Duygusal ama rafine hediye estetiği | Anneler Günü kampanyaları | Orta |
| Valentine Red Luxe | Kırmızı ton destekli lüks romantik kompozisyon | Sevgililer Günü kampanyaları | Orta |

### 11.4 Sosyal Medya ve Dikkat Çekici Presetler

| Preset | Açıklama | En Uygun Kullanım | Yaratıcılık |
| --- | --- | --- | --- |
| Instagram Luxury Portrait | Sosyal medya için güçlü odak ve yüksek dikkat çekicilik | Feed postu, reklam kreatifi | Orta |
| Instagram Story Focus | Dikey formatı iyi dolduran, net odaklı kompozisyon | Story, dikey kampanya kreatifi | Orta |
| Carousel Premium Set | Birden fazla kart tasarımına uyabilecek seri görünüm | Carousel kampanya setleri | Orta |
| Summer Window Light | Daha doğal, butik gün ışığı hissi | Günlük paylaşım, mağaza vitrini hissi | Orta |
| High Jewelry Macro Focus | Yüksek detay ve taş/işçilik vurgusu | Close-up luxury içerik | Düşük |
| Gemstone Color Fidelity | Taş rengini korumaya öncelik veren kontrollü preset | Renkli taşlı ürünler, katalog ve close-up | Düşük |

---

## 12. Prompt Intelligence ve Product Consistency

Bu ürünün asıl farkı “prompt kutusuna iyi metin yazmak” değildir.

Fark şu sistemlerde oluşur:

- ürün tipine göre sahneleme kuralları
- metal tipine göre ışık yönlendirmesi
- taş tipine göre parlaklık ve renk koruma kuralları
- negatif prompt kütüphanesi
- referans görüntü ağırlığı
- yaratıcılık sınırı kontrolü
- güvenli crop ve kompozisyon kuralları
- kalite kontrol sonrası fallback / yeniden dene akışı

### 12.1 “Kuyumu Biliyor” İddiası Nasıl Gerçekleşir?

Bu iddia veri sihriyle değil, ürün kurgusuyla gerçek olur.

Sistem şu bilgi katmanlarına sahip olmalıdır:

- ürün tipi sınıfları: yüzük, bilezik, küpe, kolye, set, tektaş, baget, zincir
- materyal sınıfları: sarı altın, beyaz altın, rose gold, pırlanta, renkli taş
- kullanım amacı: kampanya, katalog, e-ticaret, story, vitrin
- risk setleri: taş kayması, renk bozulması, desen kaybı, aşırı halüsinasyon

### 12.2 Tutarlılık Riskleri ve Koruma Önlemleri

| Risk | Önlem |
| --- | --- |
| Taşın şeklinin bozulması | Reference-aware final render + düşük yaratıcılık modları |
| Altın renginin sapması | Metal tipine bağlı renk guardrail |
| Desen veya işçiliğin kaybı | Close-up güvenli presetler + consistency weight |
| Ürünün gövdeden kopması | Crop safety + negative prompt + input validation |
| Aşırı hayali arka plan üretimi | Preset bazlı yaratıcılık limiti |
| Sosyal medya için fazla sıradan görünüm | Ayrı sosyal preset ailesi |

### 12.3 Kritik İlke

Kuyumculukta ürün değişemez.

Bu nedenle AI Studio’nun birinci kuralı:

> Güzel görüntü, ürün doğruluğunun önüne geçemez.

---

## 13. Teknik Mimari Kararları

### 13.1 Frontend

Belgede kullanılacak doğru varsayım:

- **Angular 21**
- **CSR (Client-Side Rendering)**

SSR bu faz için ana mimari karar değildir.

Sebep:

- ilk odak abonelikli uygulama içi kullanım
- SEO kritik akış değil
- auth ve tenant-state ekranları için SSR gereksiz karmaşıklık yaratır
- AI Studio değeri SSR’den değil, workflow ve çıktı kalitesinden gelir

### 13.2 Backend

- **.NET 10**
- mevcut minimal API + application/infrastructure mimarisi ile uyumlu entegrasyon

### 13.3 Depolama

Bu belge için önerilen varsayılan medya kararı:

- **S3 + CloudFront** kullanımı korunur
- AI asset depolaması da mevcut medya mimarisiyle uyumlu kurgulanır
- storage erişimi abstraction üzerinden tasarlanır

### 13.4 Neden R2 Değil?

R2 teorik olarak güçlü bir alternatiftir çünkü ücretsiz egress avantajı sunar.

Ancak bugünkü proje için varsayılan olarak seçilmemesinin nedenleri:

- mevcut ürün zaten S3 + CloudFront signed URL mimarisine sahip
- ikinci bir storage stack operasyonu böler
- mevcut ürün fotoğrafları ve AI asset’ler iki farklı dünyaya ayrılır
- migration kararı verilmeden R2 yazmak ürün belgesinde gereksiz karmaşa üretir

Bu yüzden karar şudur:

> AI+ ilk fazda mevcut medya stack’ine oturur. R2 ancak ileride tüm medya platformu taşınacaksa stratejik migration kararı olarak yeniden değerlendirilir.

### 13.5 Queue ve Background Orchestration

AI Studio için en iyi pratik yaklaşım:

- **Hangfire ilk fazdan itibaren kullanılsın**
- ilk storage tercihi **SQL-backed Hangfire** olsun
- **Redis** destekleyici katman olarak opsiyonel kalsın

### 13.6 Neden Hangfire?

AI render işi, sıradan HTTP request mantığıyla yönetilmemelidir.

Hangfire şu nedenlerle mantıklıdır:

- dayanıklı job yönetimi
- retry politikaları
- queue ayrımı
- concurrency kontrolü
- admin dashboard görünürlüğü
- scheduled cleanup ve tekrar işleme kabiliyeti

### 13.7 Redis Burada Ne İşe Yarar?

Redis bu ürün için zorunlu değildir; destekleyici katmandır.

Önerilen kullanım alanları:

- distributed cache
- geçici progress state
- rate limit desteği
- lock / idempotency desteği
- burst smoothing

---

## 14. AI Sağlayıcı ve Model Stratejisi

### 14.1 Sağlayıcı Kararı

İlk fazda **fal.ai** mantıklıdır çünkü:

- birden fazla model ailesine erişim sağlar
- preview ve final kalite için farklı model seçimine izin verir
- ileride video, utility ve training akışlarına genişleyebilir

### 14.2 Model Seçim İlkesi

Tek bir model her aşamayı yönetmemelidir.

Doğru yaklaşım:

- preview için düşük maliyet ve düşük gecikme
- final için referans sadakati ve kalite
- background removal için ayrı utility model

### 14.3 Önerilen İlk Model Dağılımı

| Aşama | Önerilen Model | Neden |
| --- | --- | --- |
| Background Removal | Bria RMBG 2.0 sınıfı utility model | Ticari kullanım güveni ve temiz ayırma |
| Fast Preview | FLUX Schnell sınıfı hızlı model | Düşük latency, hızlı varyasyon |
| Final Render | FLUX Kontext Pro sınıfı reference-aware model | Referans sadakati ve kontrollü dönüşüm |

### 14.4 Neden Bu Dağılım?

- Preview modeli hızlı karar verdirmeli; burada amaç mükemmel sonuç değil yön seçimi.
- Final model, ürün bütünlüğünü koruyarak premium görsel vermelidir.
- Kuyumculukta text-to-image kadar image-to-image / reference-aware yaklaşım önemlidir.

### 14.5 Video ve Reel İçin Karar

Video ve reel üretimi roadmap’tedir. MVP’de yer almamalıdır.

Sebep:

- compute maliyeti yüksek
- ürün tutarlılığı daha zordur
- kalite beklentisi daha yüksektir
- ilk değer doğrulaması statik görsel taraftadır

---

## 15. Fiyatlandırma ve Ticari Model

### 15.1 Temel İlke

Platformun tüm modüllerini aynı fiyat birimiyle satmak sağlıklı değildir.

Her şey kullanıcı başı fiyat artışıyla satılırsa:

- fiyat mantığı bozulur
- modüllerin gerçek maliyet sürücüsü görünmez hale gelir
- büyük ekipler gereksiz cezalandırılır
- AI compute maliyeti yanlış eksende fiyatlanır

### 15.2 Önerilen Ticari Yapı

| Katman | Fiyatlama Mantığı |
| --- | --- |
| Çekirdek KuyumSmart | Kullanıcı başı |
| RFID gibi operasyon modülleri | Tenant addon veya tenant + cihaz mantığı |
| E-fatura | Tenant addon + belge hacmi mantığı |
| E-ticaret | Tenant addon |
| AI Studio | Tenant addon + kredi tüketimi |

### 15.3 Neden AI Studio Kullanıcı Başına Değil?

Çünkü AI maliyeti kullanıcı sayısıyla lineer artmaz.

Örnek:

- 2 kişilik ekip çok yoğun üretim yapabilir
- 10 kişilik ekip çok az render üretebilir

Bu yüzden AI Studio’yu seat bazlı satmak yerine tenant bazlı ve tüketim bazlı satmak daha doğrudur.

### 15.4 AI Studio İlk Paketleme Önerisi

| Paket | Fiyat | İçerik |
| --- | --- | --- |
| AI Studio Starter | 129 USD / tenant / ay | 200 kredi, temel preset library, standart queue |
| AI Studio Growth | 299 USD / tenant / ay | 600 kredi, geniş preset library, batch varyasyon, öncelikli queue |
| AI Studio Scale | 649 USD / tenant / ay | 1600 kredi, ekip paylaşımı, yüksek concurrency, premium support, Brand Kit hazırlığı |

### 15.5 Kredi Mantığı Önerisi

| İşlem | Kredi |
| --- | --- |
| 4 hızlı preview paketi | 1 kredi |
| Final premium render | 3 kredi |
| E-ticaret export seti | 1 kredi |
| Sosyal medya format seti | 1 kredi |
| Campaign pack | 5 kredi |
| Video / reel | MVP dışı, ileride ayrı sınıf |

### 15.6 Yıllık Plan Notu

AI Studio tarafında da yıllık ödeme indirimi uygulanabilir. Tavsiye edilen yaklaşım:

- aylık plan: esnek giriş
- yıllık plan: 10% ila 15% indirim

---

## 16. Türkiye ve Avrupa İçin Ticari Yaklaşım

İlk aşamada ayrı ürün ağacı oluşturulması önerilmez.

Doğru yaklaşım:

- resmi ürün yapısı tek olsun
- fiyat mantığı tek olsun
- satışta bölgesel iskonto uygulanabilsin
- Türkiye için TRY karşılığı ve yıllık teşvik verilebilsin
- Avrupa için EUR bazlı teklif verilebilsin

Bu sayede erken fazda fiyat mimarisi temiz kalır.

### 16.1 Öneri

- resmi liste mantığı global olsun
- Türkiye’de kampanya ve onboarding indirimi kullanılabilsin
- Avrupa’da destek seviyesi ve sözleşme paketine göre satış esnekliği sağlansın

---

## 17. Başarı Ölçütleri

AI Studio için izlenmesi gereken ilk metrikler:

- ilk preview’e ulaşma süresi
- final render’a ulaşma süresi
- preview-to-final conversion oranı
- kredi tüketim hızı
- kredi refill oranı
- aktif AI tenant oranı
- consistency failure oranı
- export edilen görsel oranı

### 17.1 Önerilen İlk Operasyonel Hedefler

| Metrik | Hedef |
| --- | --- |
| İlk preview süresi | 20 saniye altı hedef |
| Final render süresi | 60 saniye altı hedef |
| Preview’ten finale geçiş | %25+ |
| Consistency failure oranı | %5 altı |
| İlk 90 gün AI addon attach rate | uygun tenantlarda anlamlı büyüme |

---

## 18. En Büyük Riskler ve Önlemler

| Risk | Neden Kritik | Önlem |
| --- | --- | --- |
| Product consistency | Kuyumculukta ürün bozulamaz | Reference-aware model, guardrail, review state |
| Aşırı karmaşık UX | Kullanıcı prompt uzmanı değil | Preset-first yaklaşım |
| Compute maliyeti | Marjı bozar | Kredi sistemi, preview/final ayrımı |
| Queue tıkanması | Deneyimi bozar | Hangfire queue ayrımı ve concurrency limitleri |
| Sağlayıcı bağımlılığı | Model değişimleri ürün kalitesini etkiler | Provider abstraction + model registry |
| Fiyat karmaşası | Satışı zorlaştırır | Seat ve compute’u ayıran ticari model |
| Yanlış storage kararı | Operasyonel yük oluşturur | Mevcut medya stack’i korumak |

---

## 19. Yol Haritası

### Faz 1 — AI Studio MVP

- upload
- kalite doğrulama
- preset seçimi
- hızlı preview
- final render
- export formatları
- kredi sistemi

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

## 20. Nihai Hedef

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
