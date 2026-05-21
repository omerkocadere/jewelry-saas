# KuyumSmart — AI İçerik Bağlam Dosyası

> Bu dosya; web sitesi metinleri, sosyal medya içerikleri, görsel briefler, video scriptleri ve her türlü içerik üretiminde AI'a aktarılan tek ve yetkili kaynak belgesidir. Bu dosyadaki bilgiler doğrultusunda içerik üret; bu dosyada olmayan bilgileri uydurma veya varsayma.

---

## 1. Tek Cümle Tanım

**KuyumSmart**, Türkiye'deki kuyumcular için özel tasarlanmış, bulut tabanlı bir işletme yönetim platformudur. Stok, fiyatlandırma, RFID sayım, etiket basımı, satış kaydı ve yapay zekâ destekli görsel — hepsi tek sistemde.

---

## 2. Problem — Neden Var?

Kuyumcu sektörü Türkiye'de dijitalleşmemiş birkaç sektörden biri. Tipik bir kuyumcunun günlük gerçeği:

- Altın fiyatı dakikada değişiyor, elle fiyat güncelleme mümkün değil
- Ürünler kâğıt etiket veya Word'de hazırlanan etiketlerle yönetiliyor
- Vitrin sayımı saatler, bazen iki gün sürüyor; dükkân kapatılıyor
- Şubeler arası stok görünürlüğü yok; yönetici her şubeyi ayrı ayrı aramak zorunda
- Kim ne zaman ne sattı, hangi fiyata? Kayıt yok
- Müşteriye ürün bilgisi vermek için personel şart; personel meşgulse müşteri bekliyor
- Personel ayrıldığında geçmiş satış verisi de gidiyor
- Profesyonel ürün fotoğrafı çekimi pahalı ve zaman alıcı

KuyumSmart bu sürtünme noktalarının tamamını, kuyumculuğu anlayan bir sistem olarak çözüyor.

---

## 3. Ürün — Ne Yapar? (Tüm Özellikler)

### Canlı Piyasa Fiyatları Ekranı
- Döviz kurları ve altın fiyatları anlık olarak tek ekranda görünür
- Kuyumcunun gün içinde sürekli baktığı referans ekranı — uygulamayı açınca piyasa durumu hemen önünde
- Ayrıca bu veriler tüm ürün fiyatlarına otomatik yansır; ekranı görmek için ayrıca bir işlem yapmak gerekmez

### Akıllı Fiyatlandırma
- Canlı altın ve gümüş fiyatı: Harem Altın (birincil) + Altınkaynak (yedek) — iki kaynak, kesintisiz veri
- Her ürün her görüntülemede yeniden hesaplanır; elle güncelleme gerekmez
- Formül: net ağırlık × saflık katsayısı × anlık metal fiyatı + işçilik + kâr marjı
- Tüm ayarlar desteklenir: Altın 8K, 10K, 14K, 18K, 21K, 22K, 24K — Gümüş 800–999
- Sabit maliyet fiyatlandırma: ithal ve B2B ürünler için maliyet + marj
- TL, USD ve EUR desteği — 9 farklı döviz çifti (TL, USD, EUR × altın, gümüş); müşteri istediği para biriminde görür
- Anormal fiyat hareketlerine karşı otomatik koruma mekanizması

### Ürün ve Stok Yönetimi
- Sınırsız ürün, sınırsız fotoğraf
- 5 durumlu yaşam döngüsü: Taslak → Aktif → Satıldı / Arşivlendi / Silindi
- 30 günlük geri dönüşüm kutusu — yanlışlıkla silinen ürün kurtarılabilir
- Toplu işlemler: toplu silme, toplu mağaza transferi, toplu etiket basımı
- Her ürün için: kategori, mağaza, ölçüm değeri (boy, çap vb.), açıklama, fotoğraf galerisi, özel barkod, otomatik QR kodu

### RFID ile Hızlı Sayım
- Zebra RFID okuyucuyla vitrin gezilir, dakikalar içinde sayım tamamlanır
- Eskiden 2 günü bulan iş 30 dakikaya iner; dükkânı kapatmak gerekmez
- Snapshot tabanlı oturumlar: eksik ve fazla ürünler otomatik karşılaştırılır
- Ağırlık bazlı karşılaştırma: toplam stok gramı, bulunan gram, eksik gram, fazla gram tek raporda
- Her ürün için benzersiz RFID kodu (EPC) üretimi

### Etiket Basımı
- Termal PDF etiket: A4, A5, Letter veya tekli sayfalar
- Zebra ZD621R RFID etiketi: mağazaya özel ZPL şablonlarıyla
- QR + barkod + ürün kodu + ayar + ağırlık tek etikette
- 50 ürün → tek PDF, toplu basım — Word + USB yazıcı dönemi bitti

### Satış Kaydı ve Geçmişi
- Her satışta kalıcı olarak kaydedilir: satış fiyatı (o anki metal fiyatına göre), para birimi, satış tarihi ve saati, satıcı personel adı, şube / mağaza
- Personel ayrılsa da, metal fiyatı sonradan değişse de kayıt bozulmaz
- Yanlışlıkla satıldı işaretlenirse "Tekrar Mevcut" yapılabilir

### Çoklu Mağaza / Şube
- Tek hesap altında sınırsız şube — tüm mağazalar tek panelde
- Şubeler arası toplu ürün transferi
- Şube bazında stok, satış ve performans raporu
- Hangi şubede ne var, kim ne sattı — telefonla aramak yok

### Herkese Açık Ürün Sayfaları
- Her ürünün QR'ı, müşteriye mobil uyumlu ürün sayfası açar
- Çok dilli: Türkçe, İngilizce, Almanca
- Çok para birimli: fiyat gerçek zamanlı hesaplanmış olarak görünür
- Mağaza tarafından açma/kapatma kontrolü

### Kiosk Modu — Dijital Vitrin
- Mağaza içine konulan ekran veya tablet üzerinden çalışır
- Müşteri QR veya barkod okutarak ürün detayına, fiyata, fotoğraflara anında erişir
- Personel meşgulken müşteri beklemek zorunda kalmaz
- Modern müşteri deneyimi, fiziksel vitrini dijitale taşır

### Yapay Zekâ Görsel Hattı
- Telefonla çekilen fotoğraf yüklenir; sistem otomatik olarak gizli konum ve kişisel verileri temizler, 4 farklı boyutta (küçük, orta, büyük, orijinal) yedek üretir, dünya çapında CDN üzerinden hızlıca sunar
- AI ile arka plan değiştirme ve sosyal medya içeriği üretimi: aktif geliştirmede

### Kullanıcı ve Personel Yönetimi
- Mağaza Sahibi (tam yetki) ve Personel (günlük operasyon yetkisi) rolleri
- Tek kullanıcı bir kerede tek cihazda oturum (güvenlik)
- Şifre değişiminde tüm oturumlar otomatik sonlanır

### Excel / CSV Dışa Aktarma
- Filtrelerle: mağaza, kategori, durum, ayar, metal türü, tarih aralığı, satış fiyatı, personel
- Muhasebe, analiz ve vergi denetimi için hazır

### Raporlar ve Dashboard
- Stok değeri: ürün sayısı, aktif/arşiv/satılmış dağılımı
- Metal bazlı ağırlık: altın ve gümüş için ayar bazında toplam gram
- Satış raporları: mağaza, personel ve dönem bazlı
- Kategori dağılımı
- Şube bazında filtrelenebilir tüm raporlar

### Çok Dil Desteği
- Sistem genelinde Türkçe, İngilizce, Almanca
- Tüm ekranlar, hata mesajları, etiketler ve müşteriye açık ürün sayfaları seçilen dilde
- Almanca desteğiyle Almanya'daki Türk kuyumcular da hedef kitle içinde

### Bulut Tabanlı — Her Yerden Erişim
- Kurulum yok, güncelleme yok — tarayıcıyı aç, kullan
- Telefon, tablet, bilgisayar — cihaz fark etmez
- Mağazada değilken de stoka bak, satışları takip et
- Veriler bulutta yedeklenir; bilgisayar bozulsa, çalınsa hiçbir şey kaybolmaz

### Güvenli Veri
- Her mağazanın verisi tamamen ayrı tutulur — başka bir işletme senin ürünlerini, fiyatlarını veya satış geçmişini göremez
- Tüm bağlantılar şifreli (HTTPS); veriler aktarım sırasında korumalı

### Abonelik Sistemi
- Tek mağaza, tek mağaza öder — küçük kuyumcuya büyük sistem maliyeti yok
- Çok şubeli zincirler kullanıcı başı öder — ekip büyüdükçe maliyet ölçeklenir
- Plan değiştirme, kullanıcı ekleme/çıkarma anında uygulanır
- Mağaza sahibi kendi panelinden: ödeme, iptal, iptali geri alma

---

## 4. Hedef Kitle

| Segment | Birincil Ağrı Noktası | KuyumSmart'ın Değeri |
|---|---|---|
| Tek mağaza bağımsız kuyumcu | Excel + kâğıt etiket | Profesyonel sistem, KOBİ dostu fiyat |
| Çok şubeli zincir | Şubeler arası görünürlük yok | Birleşik stok ve satış raporu |
| Toptancı / Atölye | Ölçekli envanter yönetimi | RFID + B2B sabit maliyet fiyatlandırma |
| Butik tasarımcı | Profesyonel görsel yok | AI destekli görsel + sosyal medya içeriği |
| Online satış yapan kuyumcu | Ürün sayfası yok | QR katalog + çok dilli vitrin |
| Sarraf / Altıncı | Satış geçmişi kayıt altında değil | Tam denetim kaydı + canlı gram fiyatı |

**Öncelikli Coğrafya:** Türkiye. Almanca destek ile Almanya'daki Türk kuyumcular da hedef kitle içinde.

---

## 5. Marka Tonu ve Kişiliği

### Nasıl Konuşur

- **Sektörü bilen:** Ayar, saflık, işçilik, EPC, ZPL, snapshot — jargonu bilir, gerektiğinde açıklar
- **Doğrudan:** Somut vaatler, somut sayılar. "Saatler süren iş 30 dakikaya iner" — soyut övgü yok
- **Güven veren:** "Personel ayrılsa da kayıt bozulmaz" — güvenilirlik öne çıkar, panik yaratmaz
- **Küçümsemeden modernleştiren:** Kuyumculuğun köklü sektör kültürüne saygılı, ama dijital dönüşümü teşvik eder
- **Abartısız:** Net ve iddialı ama şişirilmemiş

### Kesinlikle Kullanılmayacak İfadeler

❌ "Devrim niteliğinde"  
❌ "Oyun değiştirici"  
❌ "Tek tıkla her şey çözülüyor"  
❌ "Yapay zekâ destekli geleceğin platformu"  
❌ "Benzersiz fırsat"  
❌ Jenerik SaaS pazarlama dili

### Doğru Ton Örnekleri

✅ "Altın fiyatı değişti. Fiyatlarınız otomatik güncellendi."  
✅ "Çeyrek sayımı için dükkânı kapatmak yok."  
✅ "Personel ayrılmış, altın fiyatı değişmiş — kayıt yine de bozulmamış."

---

## 6. Rekabet Konumu

KuyumSmart'ın rakipleri iki kategoride:

1. **Jenerik stok / ERP yazılımları** — kuyumculuğa özel değil. Ayar farkındalığı yok, RFID yok, canlı metal fiyatı yok. Kuyumcu bu yazılımları "idare etmek" için kullanıyor.
2. **Kâğıt + Excel** — hâlâ sektörün büyük çoğunluğunun yöntemi.

KuyumSmart'ı farklılaştıran şu değil: Daha iyi bir yazılım. Farklılaştıran: **Kuyumculuğu anlayan tek yazılım.** Ayar farkındalıklı fiyatlandırma, RFID envanter, dijital vitrin — bunlar sonradan eklenen modüller değil, sistemin temelidir.

---

## 7. Hazır Kampanya Mesajları

Web sitesi başlıkları, sosyal medya postları ve reklam metinleri için doğrudan kullanılabilir:

- *"Altın fiyatı değişti. Fiyatlarınız otomatik güncellendi."*
- *"2 günlük sayımı 30 dakikaya indirin."*
- *"Personel ayrılsa da satış kaydı bozulmaz."*
- *"Müşteriniz QR okuttu. Ürün sayfası açıldı. Kendi dilinde."*
- *"Kuyumculuk sektörünün, kuyumculuğu anlayan yazılımı."*
- *"Word + kâğıt etiket dönemi bitti."*
- *"8K'dan 24K'ya, gram fiyatından işçiliğe — formül hazır."*
- *"Şubelerin stoğunu görmek için telefona gerek yok."*
- *"Yanlış silinen ürün 30 gün içinde geri gelir."*
- *"Vitrin sayımı için dükkânı kapatmak yok."*

---

## 8. Özellik → Müşteri Faydası Eşleşmesi

İçerik üretirken özelliği değil, müşterinin zihnindeki karşılığını kullan:

| Özellik | Müşterinin Duyduğu Fayda |
|---|---|
| Canlı metal fiyatı | "Altın fiyatı düştü mü yoksa ben mi yanlış etiket bastım?" diye sorgulamak yok |
| RFID sayım | Çeyrek sayımı için dükkânı kapatmak yok |
| Satış snapshot'ı | Yıl sonu vergi denetimine hazır satış geçmişi; personel ayrılsa da kayıt bozulmaz |
| Çok şube yönetimi | Hangi şubede ne var, kim ne sattı — telefonla aramak yok |
| Kiosk modu | Personel meşgulken müşteri beklemek zorunda değil |
| QR ürün sayfası | Instagramdan linke tıklayan müşteri fiyatı gerçek zamanlı görür |
| AI görsel hattı | Profesyonel fotoğraf çekimi maliyeti ve zamanı yok |
| Geri dönüşüm kutusu | Yanlışlıkla silinen ürün için paniklemek yok |
| Toplu etiket basımı | 50 ürün için 50 kez tıklamak yok |
| Excel export | Muhasebeciye USB'le veri taşımak yok |

---

## 9. Gerçek Hayat Senaryoları

Bu senaryolar gerçek kullanım durumlarına dayanır; içeriklerde örnek olarak kullanılabilir:

**Tek mağaza butik:**
200 ürünlü butik telefonla fotoğraf yükler. KuyumSmart fotoğrafı temizler, 4 boyutta yedekler, bugünkü altın fiyatına göre değerler, QR'lı termal etiket basar. Müşteri QR'ı tarar, kendi dilinde ürün sayfasına düşer.

**6 şubeli zincir:**
Yönetici A şubesinden B şubesine 20 ürünü toplu transfer eder. Raporlar tüm şubelerin satışını birleştirir; hangi şubenin hangi personeli, ne zaman, kaç liraya sattı net görülür.

**Çeyrek dönemlik RFID sayım:**
Toptancı sayım oturumu başlatır, Zebra okuyucuyla showroom'u dolaşır. KuyumSmart taranan RFID kodlarını mevcut stokla karşılaştırır, eksik ürünleri ve ağırlık farklarını saniyeler içinde raporlar. 2 günlük iş 30 dakikaya iner.

**Satış geçmişi sorgusu:**
3 ay sonra yönetici bir marj farkını araştırır. Sistem; o ürünü hangi personelin, hangi şubeden, hangi tarihte, hangi para birimiyle, kaç liraya sattığını gösterir. Personel çoktan ayrılmış, altın fiyatı değişmiş — kayıt yine de bozulmamış.

---

## 10. Sosyal Medya İçin Senaryo Şablonları

### "Önce / Sonra" Formatı

- **Önce:** Vitrin sayımı için iki personel, iki gün, kâğıt liste.  
  **Sonra:** Zebra okuyucu, 30 dakika, otomatik rapor.

- **Önce:** Altın fiyatı değişti, 200 etiketi elle yenile.  
  **Sonra:** Fiyatlar her görüntülemede otomatik güncellendi.

- **Önce:** Personel ayrıldı, satış geçmişi de gitti.  
  **Sonra:** Kayıtlar sistemde, değişmez.

### "Soru" Formatı

- "Son satışını hangi personelin yaptığını biliyor musun?"
- "Şubelerin arasındaki stok farkını anlık görebiliyor musun?"
- "Müşteri QR'ı taradığında ne görüyor?"
- "Çeyrek sayımı için kaç gün kapandı dükkanın?"

### "Gerçek Hayat" Formatı

- "3 ay sonra bir marj farkı çıktı. KuyumSmart; o ürünü kimin, hangi şubeden, hangi tarihte, hangi fiyata sattığını gösterdi. Personel çoktan ayrılmıştı."
- "Altın fiyatı sabah 8'de değişti. Mağaza 9'da açıldı. Tüm fiyatlar günceldi. Kimse bir şey yapmadı."

---

## 11. Görsel ve Video Brief Notları

### Ürün Görselleri İçin
- Ekran görüntüleri gerçek veri içermeli (sahte değil)
- RFID tarama sahnesi: Zebra cihazıyla vitrin tarama
- Etiket basımı: termal yazıcıdan çıkan etiket üzerinde QR net görünmeli
- Kiosk modu: mağaza içinde tablet / ekran üzerinde ürün sayfası
- Dashboard: gerçek rakamlar, gerçek altın/gümüş ağırlıkları

### Renk ve Estetik Yönlendirme
- Sektörün geleneksel altın/bordo paleti yerine modern, temiz ve güven veren görsel dil
- Karşılaştırma görselleri (kâğıt etiket vs dijital etiket) yüksek etki üretir
- Kuyumcu mağazası ortamı: vitrin, etiket, termal yazıcı gerçek sahneler

### Video Script Notları
- Hedef süre: 60–90 saniye (organik), 15–30 saniye (reklam)
- Açılış: Problem sahnesi (kuyumcu elle fiyat güncelliyor / elle sayım yapıyor)
- Orta: Çözüm (KuyumSmart'ın o sorunu çözdüğü an, ekran kaydı veya gerçek sahne)
- Kapanış: Net CTA

---

## 12. Yakında Gelecek Özellikler (Yol Haritası)

> Bu özellikler henüz mevcut değil ama aktif geliştirmede veya planlı. İçeriklerde "yakında", "yol haritasında" veya "geliştiriliyor" ifadesiyle kullanılabilir.

### Yakın Dönem (Aktif Geliştirmede)
- **Yapay zekâ görsel motoru:** Arka plan değiştirme, alternatif ürün açıları üretimi
- **Yapay zekâ içerik üretimi:** Otomatik ürün açıklaması ve sosyal medya metni
- **Sosyal medyaya doğrudan paylaşım:** Facebook, Instagram, X entegrasyonu
- **WhatsApp paylaşımı:** Ürün linki ve fiyat doğrudan müşteriye
- **E-ticaret / Marketplace:** Trendyol, Hepsiburada, Etsy entegrasyonu — stok tek noktadan
- **E-fatura:** Satış kayıtlarından otomatik e-fatura

### Orta Dönem
- POS / Kasa entegrasyonu
- Müşteri CRM modülü: alıcı profili, satın alma geçmişi, doğum günü hatırlatıcıları
- Taksitli / layaway satış takibi
- Tedarikçi ve alım yönetimi
- Online ödeme: Iyzico / Stripe / PayTR
- E-posta ve SMS pazarlama
- Fiyat geçmişi grafikleri: ürün bazında altın fiyatı ile satış fiyatı karşılaştırması
- Google / Meta reklam pikseli entegrasyonu
- Muhasebe yazılımı entegrasyonu: Logo, Mikro, SAP

### Uzun Dönem
- Mobil saha uygulaması (RFID tarama + ürün düzenleme)
- Sipariş ve üretim takibi (atölyeden verilen siparişler)
- Çok dilli online mağaza (kuyumcunun kendi e-ticaret sitesi)
- Müşteri sadakat ve puan sistemi
- İleri analitik: kohort analizi, ABC stok sınıflandırma, talep tahmini
- Blockchain köken belgesi: yüksek değerli ürünler için dijital sertifika

---

## 13. Teknik Bağlam (AI Brief İçin Arka Plan)

- **Platform:** Bulut tabanlı SaaS, tarayıcı üzerinden çalışır — kurulum yok, güncelleme yok
- **Hedef cihazlar:** Masaüstü, tablet, telefon
- **Dil desteği:** Türkçe, İngilizce, Almanca (sistem genelinde)
- **Abonelik modeli:** Kullanıcı başı fiyatlandırma
- **Donanım entegrasyonu:** Zebra ZD621R RFID yazıcı + termal yazıcı
- **Metal fiyatı kaynakları:** Harem Altın (birincil) + Altınkaynak (yedek)
- **Desteklenen para birimleri:** TL, USD, EUR
- **Desteklenen ayarlar:** Altın 8K–24K, Gümüş 800–999
- **Dışa aktarma:** Excel ve CSV
- **Veri güvenliği:** Her mağaza verisi tamamen izole; HTTPS şifreli; başka mağaza senin ürünlerini göremez

---

## 14. Sık Kullanılacak CTA'lar

- "Ücretsiz deneyin" / "30 gün ücretsiz"
- "Demo isteyin"
- "Şube kaç olursa olsun, tek panel"
- "Kuyumculuğu anlayan sistemi görün"
- "Kâğıt etiketten dijitale geçin"

---

*Bu dosya KuyumSmart'ın canlı içerik bağlam belgesidir. Yeni özellikler, kampanya geri bildirimleri ve pazar değişiklikleriyle güncel tutulmalıdır.*  
*Son güncelleme: Mayıs 2026*
