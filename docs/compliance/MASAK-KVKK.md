# MASAK ve KVKK — Kuyumcu Uyum Gereksinimleri ve Uygulama Tasarımı

**Kaynak kontrol tarihi**: 25 Eylül 2026. Kimlik tespiti eşiği, Tedbirler Yönetmeliği md. 16, 24, 24/A ve 38 ile MASAK Genel Tebliği Sıra No: 34, 8 Ekim 2026'da Resmî Gazete'den yeniden okundu. 12 Ekim 2026'da yeniden tarandı: 7 Ekim değişikliğinden sonra kuyumcuyu etkileyen yeni bir MASAK ya da KVKK düzenlemesi bulunamadı; MASAK liste uç noktası çalışıyor (2.302 kayıt, dağılım aynı).

Bu belge iki şey söyler: kuyumcu **mevzuat gereği** neyi yapmak zorunda, ve KuyumSmart bunu nasıl
destekleyecek. Hedef yasal asgaridir — mevzuatın istemediği hiçbir şey (OFAC, AB, Birleşik Krallık,
EGM listeleri, ticari PEP veritabanı) kapsamda değildir.

**Temel ilke (sahip kararı, 25.09.2026):** mevzuatın zorunlu tuttuğu adım zorlanır, tutmadığı adım
zorlanmaz. Mevzuatın sayı ya da yöntem vermediği yerde yazılım uyarır, bilgi gösterir; kararı kuyumcuya
bırakır.

> **Bu belge hukuki görüş değildir.** Her kural aşağıdaki birincil kaynaktan (kanun, yönetmelik,
> MASAK ve KVKK'nın kendi yayınları) madde numarasıyla doğrulandı. Mevzuatın açık bırakıp ürünün
> seçtiği noktalar **"Ürün kararı"** diye ayrıca işaretlidir. Canlıya almadan önce bir kez MASAK ve
> KVKK konusunda çalışan bir avukata okutulmalıdır.

---

## İçindekiler

1. [Tek tabloda](#tek-tabloda)
2. [Kuyumcu kim, neye yükümlü, neye değil](#kuyumcu-kim-neye-yükümlü-neye-değil)
3. [MASAK yükümlülükleri](#masak-yükümlülükleri)
4. [KVKK yükümlülükleri](#kvkk-yükümlülükleri)
5. [Uygulama tasarımı](#uygulama-tasarımı)
6. [Yapılmayacaklar](#yapılmayacaklar)
7. [Açık sorular — sahip kararı](#açık-sorular--sahip-kararı)
8. [Yaptırımlar](#yaptırımlar)
9. [Kaynaklar](#kaynaklar)

---

## Tek tabloda

| Yükümlülük | Yasal dayanak | KuyumSmart ne yapar |
|---|---|---|
| 370.000 TL ve üzeri işlemde (bağlantılı işlemler toplanır) kimlik tespiti, **işlemden önce** (eşik 7.10.2026'dan beri; öncesinde 185.000 TL) | Tedbirler Yön. md. 5/1-b, 5/2; 11845 sayılı CK | Eşiği aşan fiş, kimlik bilgileri tamamlanmadan kapanmaz |
| Kimlik bilgisi alınamazsa işlem yapılmaz | Tedbirler Yön. md. 22 | Aynı engel; yönetici bypass'ı yok — yalnız platform bir mağaza için MASAK'ı tümden kapatabilir ([karar](#açık-sorular--sahip-kararı)) |
| Müşterileri MASAK'ın malvarlığı dondurma listelerine karşı **devamlı** izleme | Uyum Yön. md. 32/A-2 (yürürlük 25.02.2025) | Müşteri kartı bağlı fiş kapanırken liste MASAK'tan taze çekilir ve müşteri TC ile (numarasız liste kayıtlarında adla) taranır, arka planda günde bir kez yenilenir; liste değişince cari bakiyesi sıfırdan farklı olan müşteriler en geç bir gün içinde yeniden taranır |
| Listede olan kişiyle işlem yapılmaz; ona ödeme yalnız banka hesabına | 6415 s.K. md. 10, 13/1, 13/5 | Eşleşmede fiş durur, yetkili inceleme ister |
| BM Güvenlik Konseyi listesindeki (A bölümü) kişinin işlemini **ertelemek** ve **ivedilikle** MASAK'a bildirmek | MASAK Genel Tebliği Sıra No: 34, md. 3 ve 5 (RG 23.09.2026) | Eşleşmede fiş durur (yukarıdaki satırla aynı engel); A bölümü eşleşmesinde yönetici ekranı "ivedilikle MASAK'a bildirin" der. Bildirimi işletme yapar |
| Kamusal nüfuz sahibi kişi (PEP) olup olmadığını makul tedbirle belirleme | MASAK Genel Tebliği Sıra No: 21, md. 4/1 | Kimlik tespitinde meslek + KNSK beyanı alınır; yabancı KNSK'da yönetici onayı |
| Şüpheli işlem bildirimi (ŞİB), 10 iş günü içinde, MASAK Online'dan | Tedbirler Yön. md. 27–28 | Bildirimi kuyumcu yapar (API yok); sistem gereken bilgiyi hazırlar ve kaydını gizli tutar |
| ŞİB'in hiç kimseye açıklanmaması | 5549 s.K. md. 4/2; Tedbirler Yön. md. 29 | ŞİB kaydını yalnız işletme sahibi görür; satıcıya genel bir "onay gerekiyor" mesajı çıkar |
| Kimlik tespiti belge ve kayıtlarını son işlemden itibaren 8 yıl saklama, istenince ibraz | 5549 s.K. md. 8; Tedbirler Yön. md. 46 | 8 yıl silme kilidi; denetim dışa aktarımı |
| Veri işlemenin hukuki sebebi: **hukuki yükümlülük** — açık rıza alınmaz | KVKK md. 5/2-ç; Kurul İlke Kararı 2026/347 | Açık rıza kutusu **yok**; yalnız aydınlatma |
| Aydınlatma | KVKK md. 10 | İşletme bazında aydınlatma metni; gösterilen sürüm kaydedilir |
| Yurt dışına aktarım yalnız md. 9 güvenceleriyle | KVKK md. 9 | Kimlik verisi ve görüntüsü **yurt içinde** kalır; S3'e, loglara ve AI sağlayıcılarına gitmez |
| Veri güvenliği | KVKK md. 12 | Kimlik alanları şifreli; rol kısıtı; görüntüleme kaydı |
| Süre dolunca silme/anonimleştirme | KVKK md. 7 | 8 yıl sonunda anonimleştiren zamanlanmış iş |

---

## Kuyumcu kim, neye yükümlü, neye değil

**Yükümlü.** Tedbirler Yönetmeliği md. 4/1-(k): *"Kıymetli maden, taş veya mücevher alım satımı
yapanlar ile bu işlemlere aracılık edenler."* Aynı yönetmelik md. 3/1-(m) kuyumcuyu **finansal olmayan
belirli iş ve meslekler** (FOBİM) arasında sayar — ceza tablosunda ve KNSK tebliğinde kuyumcu bu
grupla anılır.

**Sürekli iş ilişkisi yok.** Md. 3/1-(i) sürekli iş ilişkisini *"hesap açılması, kredi veya kredi
kartı verilmesi, kiralık kasa, finansman, faktoring, finansal kiralama, hayat sigortası veya bireysel
emeklilik gibi hizmetler"* üzerinden tanımlar. Kuyumcunun cari hesabı bu listede yoktur; bu yüzden
kimlik tespitini tetikleyen şey **tutar eşiğidir**, müşteri kartı açmak değil. Adres teyidi (md. 6/3)
ve devamlı izleme (md. 19) sürekli iş ilişkisine bağlı olduğundan kuyumcuya uygulanmaz.
*(Yorum: tanımdaki "gibi" kelimesi listeyi örnekleyici kılar; kuyumcu carisinin bu kapsama girmediği
değerlendirmesi avukata teyit ettirilmelidir.)*

**Kuyumcunun yükümlü OLMADIĞI şeyler** (MASAK'ın *Yükümlülükler* sayfası ve SSS'si):

- **Uyum programı ve münhasır uyum görevlisi atama** — kuyumcu Uyum Yönetmeliği md. 4 ve 29 listelerinde yok; MASAK bunu açıkça yazar (*"münhasıran uyum görevlisi atama mükellefiyeti yoktur"*). Yerine md. 32/A'daki eğitim, izleme ve kontrol yükümlülüğü gelir.
- **Eşiği aşan işlemi MASAK'a bildirmek** — MASAK SSS 43: eşik *"sadece kimlik tespiti zorunluluğuyla ilgili bir belirlemedir … eşiği aşan işlemler herhangi bir bildirime tabi değildir."* Bildirilen şey **şüpheli** işlemdir, büyük işlem değil. Kuyumcuyu devamlı bilgi vermeye tabi kılan bir düzenleme bulunamadı.
- **OFAC, AB, Birleşik Krallık, EGM "terör arananlar" taraması** — mevzuat yalnız 6415 ve 7262 sayılı Kanunlar kapsamındaki dondurma kararlarını (MASAK'ın listesi) sayar. BM Güvenlik Konseyi listeleri zaten MASAK listesinin A bölümündedir.
- **Uzaktan kimlik tespiti** (md. 6/A) — kuyumcu müşteriyle yüz yüze işlem yapar.
- **MASAK'a otomatik bildirim** — MASAK Online bir web portalıdır; yükümlülere açık bir API yoktur (25.09.2026'da kontrol edildi).


### Piyasadaki terimler ve mevzuattaki karşılıkları

Rakip sitelerde geçen terimlerin mevzuatta karşılığı (SarrafPro, KuyumPro, EksenGOLD, SecuriX sayfaları
25.09.2026'da okundu):

| Terim | Mevzuatta | Kuyumcu için zorunlu mu |
|---|---|---|
| **KYC / müşterini tanı** | Var — *"müşterinin tanınması"* (5549 md. 3; Tedbirler Yön. md. 5–26/A). KYC İngilizce adıdır; kimlik tespiti, başkası hesabına işlem, gerçek faydalanıcı, KNSK, riskli ülke ve özel dikkat bu başlığın altındadır. | **Evet** — bu belgenin tamamı |
| **Müşteri tanı formu / kimlik tespit formu / uyum formu** | Bu adla bir form yok. Bilgiler alınır, teyit edilir, saklanır (md. 6, 46). İmza örneği zorunlu olduğundan imzalı bir kâğıt ya da ekran formu pratik bir yoldur. | Formun adı değil, içindeki bilgiler zorunlu |
| **ŞİB formu** | MASAK'ın kuyumcuya yönelik tek formu; MASAK Online'da doldurulur. | Şüphe olunca |
| **Uyum taahhüt formları** | MASAK sitesinde var; yalnız finansal kuruluş, finansal grup ve uyum görevlisi için. | Hayır |
| **Nakit işlem beyan formu** | MASAK'ın 200.000 TL üstü nakit işlemler için hazırladığı düzenleme **finansal kuruluşları** (banka, ödeme kuruluşu) hedefler; kuyumcu finansal kuruluş değildir (Tedbirler Yön. md. 3/1-f). Kuyumcu bankaya nakit yatırırken bankanın formunu doldurur. | Hayır |
| **Risk skorlama / sınıflandırma** | Risk temelli yaklaşım genel olarak var (Uyum Yön. md. 32/A-1); yüksek riskli durumda sıkılaştırılmış tedbir (Tedbirler md. 26/A). Puanlama modeli mevzuatta yok. | Skor hayır; yüksek riskli durumlarda ek tedbir evet (yabancı KNSK, riskli ülke, olağandışı işlem) |
| **Yaptırım listeleri** | Yalnız MASAK'ın malvarlığı dondurma listesi (Uyum Yön. md. 32/A-2). | MASAK listesi evet, OFAC/AB/EGM/Interpol hayır |
| **Sanctions.tr, SecuriX vb. entegrasyon** | Ticari veri sağlayıcı. | Hayır |
| **PEP** | Var — *"kamusal nüfuz sahibi kişi"* (MASAK Genel Tebliği 21). | Evet, makul tedbir (meslek + beyan) |
| **Belge yükleme / kimlik görüntüsü arşivi** | Md. 6/2: görüntü alınır **yahut** bilgiler kaydedilir. | Hayır, isteğe bağlı |
| **Zaman damgalı iz kaydı (audit trail)** | Adıyla yok; md. 46 kayıtların 8 yıl saklanmasını ister. | Saklama evet, iz kaydı hayır |
| **"Riskli / işlem yapılmayacak müşteri" sicili** | Genel bir kara liste yok; dondurma listesindeki kişiyle işlem yasaktır (6415 md. 13). | Genel sicil hayır |
| **Uyum görevlisi** | Kuyumcu atamak zorunda değil (MASAK *Yükümlülükler*). | Hayır |
| **Eğitim** | Uyum Yön. md. 32/A-1 *"eğitim, gözetim"*. | Evet — kuyumcunun işi, yazılımın değil |
| **NVİ (MERNİS) sorgusuyla kimlik teyidi, imzasız** | MASAK Genel Tebliği 31 (RG 07.01.2026) bu yolu yalnız sigorta şirketlerinin üçüncü kişi ödemelerine ve kamu kurumlarının açtırdığı hesaplara tanır. | Kuyumcuya uygulanmaz — kuyumcuda imza zorunlu kalır |
| **SMS OTP ile imzasız doğrulama** | Var — Tedbirler Yön. md. 16/1, 7.10.2026'da eklendi: *"Finansal kuruluşlarca; internet veya mobil hizmet kanalları üzerinden ya da … SMS OTP … yoluyla doğrulama yapılması durumunda imza örneği alınmayabilir."* Madde, sürekli iş ilişkisi kapsamındaki müteakip işlemleri düzenler. | **Kuyumcuya uygulanmaz** — kuyumcu finansal kuruluş değildir (md. 3/f: md. 4/1 (a)–(h), (m) ve (ü) bentleri; kuyumcu (k)) ve sürekli iş ilişkisi yoktur. Haberler "SMS ile imza gerekmez" diye genelliyor; kuyumcuda imza zorunlu kalır |

---

## MASAK yükümlülükleri

### Kimlik tespiti — ne zaman

Tedbirler Yönetmeliği md. 5/1 — kuyumcuyu ilgilendiren bentler:

- **(b)** *"İşlem tutarı ya da birbiriyle bağlantılı birden fazla işlemin toplam tutarı
  üçyüzyetmişbin TL … veya üzerinde olduğunda"* — eşik 7.10.2026 tarihli ve 33393 sayılı
  Resmî Gazete'de yayımlanan 11845 sayılı Cumhurbaşkanı Kararının 1. maddesiyle 185.000 TL'den
  **370.000 TL**'ye çıktı. Karar yayımı tarihinde yürürlüğe girdi (md. 6), geçiş hükmü yoktur.
  Önceki 185.000 TL 14.01.2023 tarihli 6702 sayılı Karardan geliyordu. Parantezdeki kripto
  varlık hizmet sağlayıcıları tutarı ile (c) bendi (elektronik transfer ve kripto transferi) 30.000
  TL oldu; bunlar kuyumcuyu ilgilendirmez.
- **(d)** Şüpheli işlem bildirimini gerektiren durumlarda **tutar gözetmeksizin**.
- **(e)** Daha önce alınan kimlik bilgilerinin doğruluğundan şüphe edildiğinde **tutar gözetmeksizin**.
- **Md. 5/2:** *"Kimlik tespiti, iş ilişkisi tesisinden veya işlem yapılmadan önce tamamlanır."*

**Bağlantılı işlem.** Yönetmelik tanımlamaz. MASAK SSS 44: *"aynı müşteri bazında gerçekleştirilen ve
aynı mahiyette olan parça parça işlemlerin bütünü"* — ve *"tüm yükümlüler için geçerli olacak tek bir
bağlantılı işlem tanımı yapılması mümkün"* değildir. **Mevzuatta sabit bir gün penceresi yoktur**;
piyasada dolaşan "30 gün" kuralı mevzuatta geçmez.

### 7 Ekim 2026 değişikliği (11845 sayılı Karar) — kuyumcu için sonuç

Karar, Tedbirler Yönetmeliğinin md. 5, 16, 24, 24/A ve 38'ini değiştirir (RG 7.10.2026, sayı 33393;
gövdesi taramadır, sayfa görüntüsünden okundu; mevzuat.gov.tr'deki birleştirilmiş metin aynısını 9
numaralı dipnotta taşır):

| Madde | Değişiklik | Kuyumcuya | Üründe |
|---|---|---|---|
| 5/1-b | Kimlik tespiti eşiği 185.000 → **370.000 TL** | Uygulanır | Eşik motoru yeni eşiği kullanır |
| 5/1-b (kripto), 5/1-c | 15.000 → 30.000 TL | Uygulanmaz (kripto ve elektronik transfer) | — |
| 16 | SMS OTP ile doğrulamada imza örneği alınmayabilir | Uygulanmaz — madde *"Finansal kuruluşlarca"* der | İmza zorunlu kalır |
| 24, 24/A | Transfer mesajı sınırı 15.000 → 30.000 TL | Uygulanmaz (banka ve kripto transfer mesajının içeriği) | — |
| 38/3 | (f) bendi dışındaki yükümlülerde yalnız yükümlülük uyum denetimi raporu düzenlenir; ihlal çıkarsa rapor aynı zamanda ihlal inceleme raporu yerine geçer | Uygulanır — kuyumcu md. 3/f'deki finansal kuruluşlardan değil | [Denetim dışa aktarımı](#9-denetim-dışa-aktarımı) denetimde sunulacak kaydı hazır tutar; eksik kayıt denetim raporuna girer |

Denetimde fark: md. 38/2'ye göre denetim elemanı bulduğu her ihlal için ayrıca ihlal inceleme raporu
düzenler; md. 38/3 bunu kuyumcuda tek rapora indirir. Mevzuat bundan fazlasını yazmaz.

### Kimlik tespiti — hangi bilgiler

**Gerçek kişi** (md. 6/1): adı, soyadı, doğum tarihi, uyruğu, kimlik belgesinin türü ve numarası,
adresi ve **imza örneği**, iş ve mesleğine ilişkin bilgiler, varsa telefon, faks, e-posta; Türk
vatandaşı için ayrıca **T.C. kimlik numarası**; yabancı için ayrıca **doğum yeri**.

**Teyit** (md. 6/2): ad, soyad, doğum tarihi, T.C. kimlik no, belge türü ve numarası; Türk vatandaşı
için nüfus cüzdanı, sürücü belgesi ya da pasaport, yabancı için pasaport ya da ikamet belgesi
üzerinden teyit edilir. Ardından *"okunabilir fotokopisi veya elektronik görüntüsü alınır **yahut**
kimliğe ilişkin bilgiler kaydedilir."* → **Görüntü saklamak zorunlu değildir**; bilgileri kaydetmek
yeterlidir. (Bu, KVKK'nın veri minimizasyonu ilkesiyle birlikte aşağıdaki tasarımı belirler.)

**Ne zaman alınır.** Bu bilgilerin hepsi — imza örneği dahil — **yalnız kimlik tespitinin gerektiği
işlemde** alınır (md. 5/1: eşik, şüphe, bilgilerin doğruluğundan şüphe). Eşiğin altındaki olağan satışta
mevzuat ne kimlik ne imza ister.

**Ticaret siciline kayıtlı tüzel kişi** (md. 7/1): unvan, ticaret sicil no, vergi kimlik no, faaliyet
konusu, açık adres, telefon, varsa faks ve e-posta; temsile yetkili kişinin md. 6'daki bilgileri ve
imza örneği. Teyit: ticaret sicili belgeleri ve Gelir İdaresi belgeleri (md. 7/2).

**Başkası adına işlem** (md. 14/2, md. 17): işlemi yapanın ve adına işlem yapılanın kimliği ayrı ayrı
tespit edilir; yetki noter onaylı vekâletnameyle teyit edilir. Md. 17/1: yükümlü, başkası hesabına
hareket edenlere sorumluluklarını hatırlatan **duyuruyu işyerine asar** (Başkanlık bazı yükümlüleri
istisna tutabilir; kuyumcular için bir istisna kararı bulunamadı).

**Gerçek faydalanıcı** (md. 17/A): işlemin gerçek faydalanıcısını ortaya çıkarmak için gerekli
tedbirler alınır.

**Yapılamazsa** (md. 22/1): *"iş ilişkisi tesis etmez ve kendilerinden talep edilen işlemi
gerçekleştirmezler."* Md. 22/3: bu durumun şüpheli işlem olup olmadığı ayrıca değerlendirilir.

### Malvarlığı dondurma listeleri

**Yükümlülük.** Uyum Yönetmeliği md. 32/A-(2) — 25.12.2024'te eklendi, **25.02.2025'te yürürlüğe
girdi** (değişiklik yönetmeliği md. 10 ve md. 13-a):

> *"… 6415 sayılı Kanun ile 7262 sayılı Kanun kapsamında malvarlığının dondurulması kararlarının
> ihlali, uygulanmaması ve bunlardan kaçınılması risklerine yönelik çalışmalar ile söz konusu
> yaptırımların uygulanmasına yönelik gelişmiş kontrolleri de kapsar. Bu kapsamda malvarlığının
> dondurulması kararları ve potansiyel eşleşme kriterleri dikkate alınarak müşterilerin ve
> işlemlerin devamlı olarak izlenmesine yönelik tedbirler alınır."*

**Kaynak.** Kararlar Resmî Gazete'de yayımlanır (6415 md. 11) ve yayımla birlikte hüküm doğurur
(md. 12/1). Güncel liste MASAK'ın *"BKK ve Cumhurbaşkanı Kararı ile Malvarlıkları Dondurulanlar"*
sayfasındadır (7262 md. 3/3: *"nihai listeler … internet sitelerinde gecikmeksizin yayımlanır"*),
dört bölüm hâlinde:

- A — BM Güvenlik Konseyi kararları (6415 md. 5)
- B — yabancı ülke talepleri (6415 md. 6)
- C — iç dondurma kararları (6415 md. 7)
- D — kitle imha silahlarının finansmanı (7262 md. 3/A, 3/B)

Sayfa yalnızca **ad-soyad/unvan, uyruk, örgüt ve yaptırım türüne göre arama formu** sunar; toplu
indirme dosyası ya da API yoktur (25.09.2026'da tarayıcıda kontrol edildi).

**Ne kadar sık, ne kadar taze?** Mevzuatta sayı yoktur: ne "anlık sorgu" ne "günlük" ne de saat geçer.
Ölçüt *"gecikmeksizin"* ve *"devamlı"* kelimeleridir:

- 6415 md. 5/1 ve 7262 md. 3/1: karar Resmî Gazete'de yayımlanır ve **gecikmeksizin uygulanır**. 6415 md. 12/1: karar *"Resmî Gazete'de yayımı ile birlikte hukuki sonuçlarını doğurur"* → dondurma yayım anında başlar; "ertesi gün" toleransı yoktur.
- 7262 md. 3/3: nihai listeler Resmî Gazete'de yayımlanmasıyla birlikte ilgili kamu kurumlarınca internet sitelerinde **gecikmeksizin** yayımlanır. MASAK'ın *Uygulama Rehberi* referans olarak *"Başkanlığın internet sitesinde de güncel haline yer verilen liste"*yi gösterir → **kuyumcunun bakacağı liste MASAK'ın sitesindeki listedir.**
- Uyum Yön. md. 32/A-2: *"müşterilerin ve işlemlerin devamlı olarak izlenmesine yönelik tedbirler alınır."* Sıklık belirtilmez. MASAK'ın 2025 tarihli *TF ve FI Rehberi* aynı cümleyi tekrarlar.
- MASAK Uygulama Rehberi'ndeki *"derhal"* ifadesi, MASAK'ın kararları **doğrudan bildirdiği bankalar ve finansal kurumlar** içindir (*"online özel ağ, posta kanalı"*). Kuyumcu finansal kuruluş değildir (Tedbirler Yön. md. 3/1-f) ve bu bildirim ağında yer aldığına dair bir hüküm bulunamadı.
- Belgelenmiş bir API ya da abonelik hizmeti yoktur (25.09.2026'da kontrol edildi). Sitenin kendi arama uç noktasından tam liste çekilir ([Veri kaynağı](#3-dondurma-listesi-taraması)).

**Listenin değişme sıklığı.** MASAK'ın dört kategori sayfasındaki *karar tabloları* ([MASAK'ın sitesinde ne var](#3-dondurma-listesi-taraması)) her kararı Resmî Gazete tarih ve sayısıyla listeler. 27.09.2025–26.09.2026 arasında **21 karar satırı, 16 farklı Gazete günü** var: 11'i listedeki kişilerin bilgi güncellemesi, 5'i kaldırma, 5'i yeni dondurma. Son iki ayda (Temmuz–Eylül 2026) 7 Gazete günü: 11.07, 14.07, 01.08, 15.08, 27.08, 05.09, 11.09 — liste ayda bir–iki kez, son dönemde haftalar içinde değişiyor. Her karar Gazete'de yayımlandığı gün geçerlidir; bilgi güncellemeleri de (ad yazımı, doğum tarihi vb.) eşleşme verisini değiştirir. Kayıtlardaki `karar_sayisi` alanı kişinin *ilk* kararını (tarih / Gazete sayısı) gösterir; sonraki güncelleme ve kaldırmalar orada görünmez, bu yüzden sıklık kayıtlardan değil karar tablolarından hesaplanır.

**Sonuç:** mevzuat "sabah kaydet, akşama kadar ondan bak" demiyor, "anlık sorgu yap" da demiyor; ölçülebilir bir eşik vermiyor. Sıklık bir **ürün kararıdır** ve aşağıda ([Tazeleme](#3-dondurma-listesi-taraması)) tanımlanmıştır.

**Eşleşmede ne olur** (6415 sayılı Kanun):

- Md. 10: dondurma kararına aykırı her tasarruf ve işlem **hükümsüzdür**.
- Md. 13/1: dondurulan kişi malvarlığını *"dönüştürme, transfer, devir"* edemez; kararı yerine getirmesi istenenler *"bu tür işlemlerin gerçekleştirilmesini sağlayamaz ve kolaylaştıramazlar."* — ona altın satmak (parasını altına dönüştürmek) ya da ondan hurda almak bu kapsamdadır.
- Md. 13/5: bu kişilere yapılacak her ödeme *"ancak bu kişilere ait bir banka hesabına"* yapılabilir — nakit ödeme yok.
- Md. 12/3: dondurulan kişiden **alacağı veya ona borcu** olanlar, kararın Resmî Gazete'de yayımından itibaren **30 gün** içinde miktarı ve dayanağını MASAK'a bildirir → cari bakiyesi olan müşteri listeye girerse bu süre işler.
- MASAK *Uygulama Rehberi*: listede **ayırt edici bilgi (doğum tarihi, doğum yeri, pasaport ya da ulusal kimlik no) yoksa**, *"bu kişinin ismiyle veya kullandığı/bilinen diğer adlarıyla eşleşenlerin malvarlıkları dondurulur."* → ayırt edici bilgi olmayan kayıtta isim eşleşmesi tek başına yeterlidir.
- MASAK Kuyumcular ŞİB Rehberi, şüpheli işlem tipi **T-008-3.6**: *"Müşterinin veya karşı tarafın ya da adresin kamuya açık 'malvarlığı dondurulanlar listesi'nde yer alan taraflardan biriyle benzerlik göstermesi."* Bildirim kodu: *"SK-35 Mal varlığının dondurulması kararının ihlali"*.

### Kamusal nüfuz sahibi kişiler (PEP)

Türk mevzuatındaki adı **kamusal nüfuz sahibi kişi (KNSK)**. MASAK Genel Tebliği Sıra No: 21
(RG 17.11.2022) ve MASAK'ın *KNSK Uygulama Rehberi*:

- **Kapsam:** finansal kuruluşlar, **finansal olmayan belirli iş ve meslekler** (kuyumcu dahil) ve kripto varlık hizmet sağlayıcılar.
- **Md. 4/1:** müşterinin ve gerçek faydalanıcının KNSK olup olmadığını belirlemek için **"makul tedbirler"** alınır. Eşleri, birinci derece akrabaları ve yakınları da kapsanır.
- **Kaynaklar (Rehber):** kimlik tespitinde zaten alınan **iş ve meslek bilgisi**, internet ve medya araştırması, ticari veritabanları. Rehber ticari veritabanlarını *"ilave kaynak"* olarak tanımlar — **zorunlu değildir**.
- **Yabancı KNSK (md. 4/3), her durumda:** (a) işlemi **üst seviyedeki görevlinin onayına** bağlamak, (b) malvarlığı ve fonların kaynağı için makul tedbir, (c) sıkı gözetim.
- **Yerli / uluslararası kuruluş KNSK (md. 4/4):** aynı tedbirler **yalnız işlem yüksek riskli değerlendirilirse**; düşük riskliyse olağan müşteri gibi.
- **Görevden ayrılan (md. 4/7):** tedbirler en az **bir yıl** daha sürer.

### Özel dikkat ve riskli ülkeler

- Md. 18: karmaşık, olağandışı büyüklükte ve görünürde makul amacı olmayan işlemlere özel dikkat; amacı hakkında bilgi edinilir, kayıt saklanır.
- Md. 25: riskli ülkelerde yerleşik kişiler ve bu ülkelerin vatandaşlarıyla işlemlere özel dikkat.
- Md. 26/A: yüksek riskli durumlarda sıkılaştırılmış tedbirler (ilave bilgi, fon kaynağı, üst seviye onay, sıkı gözetim).

### Şüpheli işlem bildirimi (ŞİB)

- Md. 27/2: **tutar gözetmeksizin** bildirilir; bildirimi gerçek kişi yükümlü bizzat, tüzel kişide kanuni temsilci yapar.
- Md. 28/2: şüphenin oluştuğu tarihten itibaren **en geç 10 iş günü**; MASAK Genel Tebliği Sıra No: 13, md. 5/1: *"gecikmesinde sakınca bulunan hallerde ise derhal"*.
- Kanal: **MASAK Online 2.0** (`onlineislemler.masak.gov.tr`), kullanıcı kaydıyla.
- **Gizlilik** (5549 md. 4/2; Tedbirler md. 29): bildirimin yapıldığı ya da yapılacağı, işleme taraf olanlar dahil **hiç kimseye** söylenmez; işlemi fiilen yapan personeli de kapsar. İhlali adli suçtur (5549 md. 14).
- Kuyumcuya özgü şüpheli işlem tipleri MASAK'ın *Kuyumcular ŞİB Rehberi 2.0*'ındadır (T-008-1.x müşteri profili, T-008-2.x işlem, T-008-3.x terör ve riskli ülke). Örnek: **T-008-2.5** — bildirimlerden kaçınmak için işlemlerin mantıklı gerekçe olmadan bölünmesi.

### Saklama ve ibraz

Tedbirler Yönetmeliği md. 46/1: belgeler düzenleme tarihinden, defter ve kayıtlar son kayıt
tarihinden, **kimlik tespitine ilişkin belge ve kayıtlar son işlem tarihinden** itibaren **sekiz yıl**
saklanır ve istenince ibraz edilir. Md. 46/2: ŞİB'e ilişkin belge ve kayıtlar da kapsamdadır.
Md. 31/3: yerinde denetimde *"tüm bilgi işlem sistemi"* denetim elemanlarına açılır.

### Kuyumcunun kendi işi (yazılım yapamaz)

- Eğitim, izleme ve kontrol faaliyetleri (Uyum Yön. md. 32/A-1).
- MASAK Online hesabı açmak — ŞİB ve **elektronik tebligat** bu hesaptan yürür (5549 md. 9/A).
- İşyerine md. 17 duyurusunu asmak.
- ŞİB'i MASAK Online'dan göndermek.

---

## KVKK yükümlülükleri

### Roller

- **Kuyumcu = veri sorumlusu** (KVKK md. 3/1-ı): müşteri verisini hangi amaçla işleyeceğine o karar verir.
- **KuyumSmart = veri işleyen** (md. 3/1-ğ): kuyumcu adına işler.
- Md. 12/2: veri sorumlusu, veri işleyenle birlikte güvenlik tedbirlerinden **müştereken sorumludur** → kuyumcu ile KuyumSmart arasında **veri işleme sözleşmesi** gerekir (abonelik sözleşmesine ek).

### Hukuki sebep — açık rıza ALINMAZ

MASAK için işlenen kimlik verisinin hukuki sebebi KVKK md. 5/2-(ç): *"Veri sorumlusunun hukuki
yükümlülüğünü yerine getirebilmesi için zorunlu olması"* (ayrıca (a) *"Kanunlarda açıkça
öngörülmesi"*).

Kişisel Verileri Koruma Kurulu'nun **18.02.2026 tarihli, 2026/347 sayılı İlke Kararı**: işleme açık
rıza dışındaki bir şarta dayanıyorsa *"sadece aydınlatma yükümlülüğünün yerine getirilmesi, ilgili
kişilere ayrıca açık rıza metni sunulmaması"* gerekir; aydınlatma ve açık rıza metinleri ayrı ayrı
düzenlenir.

→ MASAK verisi için **"KVKK onayı", SMS onayı ya da açık rıza kutusu konmaz.** Rakiplerin "SMS ile KVKK
onayı" akışı bu veri için mevzuatın istediği şey değildir.

### Aydınlatma

Md. 10: veri **elde edilirken** ilgili kişiye veri sorumlusunun kimliği, işleme amacı, kimlere ve
hangi amaçla aktarılabileceği, toplama yöntemi ve hukuki sebebi ve md. 11'deki hakları bildirilir.
Hukuki sebep "hukuki yükümlülük" olsa da aydınlatma **yine zorunludur**.

### Kimlik bilgisi ve kimlik görüntüsü

İkisi ayrı şeydir:

- **Kimlik bilgisi** (ad, soyad, T.C. kimlik no, doğum tarihi, belge türü ve no, adres, meslek, imza örneği) — kimlik tespitinde **zorunludur** (Tedbirler md. 6/1) ve son işlemden itibaren 8 yıl saklanır (md. 46).
- **Kimlik görüntüsü** (fotokopi, tarama, fotoğraf) — **isteğe bağlıdır.** Md. 6/2: *"okunabilir fotokopisi veya elektronik görüntüsü alınır **yahut** kimliğe ilişkin bilgiler kaydedilir."* Bilgiyi kaydetmek yeterlidir.

KVKK md. 4/2-(ç) veriyi *"amaçla bağlantılı, sınırlı ve ölçülü"* işlemeyi ister; bu yüzden görüntü
saklamak **zorunlu değildir**. **Karar 13.10.2026 (sahip):** kimlik tespitinde kimliğin ön ve arka yüz fotoğrafı
**her işlemde isteğe bağlı** olarak eklenebilir — ayar yok, satıcı dilerse ekler, eklemezse işlem yine tamamlanır.
Görüntü yalnız yurt içindeki veritabanında tutulur, yalnız işletme sahibi görür (ibraz ekranı) ve aydınlatma metninde
"alınmışsa kimlik belgesinin ön ve arka yüz görüntüsü" olarak sayılır.

### Biyometrik veri

KVKK md. 6/1: biyometrik veri **özel nitelikli** kişisel veridir; md. 6/3'teki şartlar olmadan
işlenemez. KVKK'nın *Biyometrik Verilerin İşlenmesinde Dikkat Edilmesi Gereken Hususlara İlişkin
Rehberi*: veri, yüz görüntüsü gibi özelliklerden **"spesifik teknik işlemeden"** kaynaklanıp kişiyi
tanımlıyor ya da doğruluyorsa biyometriktir.

→ Kimlik bilgisini ya da görüntüsünü saklamak biyometrik işleme değildir. Kimlikteki fotoğrafla
müşterinin yüzünü yazılımla **otomatik eşleştirmek** (yüz tanıma) biyometrik işlemedir ve MASAK bunu
istemez — **yapılmaz.**

### Yurt dışına aktarım

KVKK md. 9 (7499 sayılı Kanunla değişti; yürürlük 01.06.2024): aktarım ya **yeterlilik kararı** ya da
**uygun güvence** (Kurul'un standart sözleşmesi vb.) ister. KVKK'nın *Yurt Dışına Aktarım* sayfası:
*"Bu konuda Kurul tarafından henüz bir belirleme yapılmamıştır"* — **hiçbir ülke için yeterlilik kararı
yoktur.** Standart sözleşme imzalanırsa **5 iş günü içinde** Kurum'a bildirilir (md. 9/5); bildirmemek
md. 18/1-(d) kabahatidir.

Bugünkü altyapı (kod taraması, 25.09.2026):

- Ürün fotoğrafları ve AI Studio görselleri **AWS S3, eu-north-1 (Stockholm)**.
- AI Studio çağrıları **kie.ai** ve **OpenAI**'ye (ABD'li, bölgesiz uç noktalar) gider.
- Üretim veritabanı `<db-host>` **Türkiye'de** (sahip teyidi, 25.09.2026).
- ikas siparişlerinin ve satış fişlerinin e-faturası **Innova PayFlex**'e gider; alıcının kimliği yalnız o
  çağrıda taşınır — fişte müşteri kartından, o anda okunur. KuyumSmart'taki fatura kaydı (`Invoice`) alıcı
  verisi tutmaz, fatura PDF'i hiç saklanmaz —
  istendiğinde üretilir ya da PayFlex'ten akıtılır; S3'e, CloudFront'a, loglara gitmez.

→ Kimlik verisi (T.C. kimlik no, belge no, doğum tarihi, adres, imza, KNSK beyanı, liste eşleşmeleri,
ŞİB kayıtları) ve saklanıyorsa kimlik görüntüsü **yalnız yurt içinde** tutulur: veritabanında ya da
yurt içindeki bir depolamada, yedekleri dahil. Böylece md. 9 (yurt dışına aktarım) hiç devreye girmez.
S3'e, CloudFront'a, log/izleme servisine (Grafana Cloud, eu-central) ve AI sağlayıcılarına **hiçbir
koşulda gitmez.**

KVKK'nın diğer yükümlülükleri (aydınlatma, güvenlik, silme, veri işleme sözleşmesi) verinin nerede
durduğundan bağımsızdır; yurt içinde tutmak yalnız md. 9'u ortadan kaldırır.

### Güvenlik

Md. 12/1: hukuka aykırı işlemeyi ve erişimi önlemek, muhafazayı sağlamak için *"gerekli her türlü
teknik ve idari tedbirler"* alınır. Md. 12/5: veri ihlalinde veri sorumlusu durumu *"en kısa sürede"*
ilgilisine ve Kurul'a bildirir. Bugün `Counterparty.NationalId` şifresiz tutuluyor ve kimlik verisini kimin
görüntülediğinin kaydı yok.

### Silme ve saklama çatışması

Md. 7/1: işleme sebebi ortadan kalkınca veri silinir, yok edilir ya da anonim hâle getirilir. Md. 7/2:
başka kanunlardaki hükümler saklıdır → MASAK'ın **8 yıllık saklama** yükümlülüğü, müşterinin silme
talebinden önce gelir. Süre dolunca silme yapılmazsa md. 17/2 uyarınca TCK md. 138 uygulanır. Bugün
müşteri silme yalnızca kaydı gizliyor (soft delete); kalıcı silen ya da anonimleştiren bir iş yok.

### VERBİS

Kayıt yükümlülüğü **kuyumcunundur** (veri sorumlusu). İstisna: yıllık çalışan sayısı **50'den az** ve
yıllık mali bilanço toplamı **100 milyon TL'den az** olan, ana faaliyeti özel nitelikli veri işleme
olmayan veri sorumluları (Kurul Kararı 2018/87, 04.09.2025 tarihli 2025/1572 sayılı Kararla değişik).
Bilanço esasına göre defter tutmayanlarda yalnız çalışan sayısı kriteri uygulanır (Kurul Kararı
2025/2393, 25.12.2025). Çoğu kuyumcu istisnadadır; yazılımın
yapacağı bir şey yoktur.

---

## Uygulama tasarımı

### 1. Müşteri kimlik alanları

`Counterparty`'ye (müşteri ve toptancı kartı) eklenecek alanlar (bugün yalnız `NationalId`, `TaxNumber`, `TaxOffice`, `Address`, `City`
var):

| Alan | Gerçek kişi | Tüzel kişi | Dayanak |
|---|---|---|---|
| `BirthDate` | zorunlu | temsilci için | md. 6/1 |
| `Nationality` | zorunlu | temsilci için | md. 6/1 |
| `BirthPlace` | yabancıda zorunlu | — | md. 6/1 |
| `IdDocumentType` (nüfus cüzdanı / sürücü belgesi / pasaport / ikamet belgesi) | zorunlu | temsilci için | md. 6/1–2 |
| `IdDocumentNumber` | zorunlu | temsilci için | md. 6/1 |
| `Occupation` | zorunlu | — | md. 6/1; KNSK tespiti |
| `TradeRegistryNumber`, `ActivitySubject` | — | zorunlu | md. 7/1 |
| Temsilci kimliği (`Representative*`) | — | zorunlu | md. 7/1 |
| `PepStatus` (Değil / Yerli / Yabancı / Uluslararası kuruluş / KNSK yakını), `PepDeclaredAt`, `PepEndedAt` | zorunlu | temsilci ve gerçek faydalanıcı için | Tebliğ 21 md. 4 |
| İmza örneği | zorunlu — ekranda dijital **ya da** basılı formda, kuyumcu seçer | temsilci için | md. 6/1, 7/1 |

"Zorunlu" = eşik aşıldığında fişin kapanması için zorunlu; eşiğin altındaki satışlarda boş kalabilir.
Alanlar elle girilir. NFC ve MRZ okuma yapılmadı: Web NFC yalnız Android Chrome'dadır ve yalnız NDEF etiketi okur, kimlik çipinin ISO-DEP'ine erişemez; iOS'ta yoktur.

- **Uygulandı (13.10.2026, plan 2/4).** Kimlik alanları `Counterparty.Identity` ve `Counterparty.Representative` (tüzel kişinin temsilcisi) ile `TradeRegistryNumber`, `ActivitySubject`'tir. Hangi kişiye hangi alanın zorunlu olduğunun **tek tanımı** `IdentityRequirements`'tır; ön yüzdeki aynası `identity-dialog`'daki `personRules`'tır, ikisi birlikte değişir. `PepStatus` ve KNSK alanları yok.
  - **Kural.** Kimlik **işlemden önce** alınır, işlem ona bağlanır (md. 5/2): her tespit bir `IdentityVerification` satırıdır — kartın o günkü kimliğinin anlık görüntüsü, imza ya da imzalı formun fotoğrafı, gösterilen aydınlatma sürümü, kaydı alan kullanıcı. Bir işlemde bir kez, yalnız kendi kartı için ve 30 dakika içinde kullanılır (`IdentificationOptions`); **"bir kez" veritabanının koşullu UPDATE'idir** (`IdentificationGate.SpendAsync`, işlemi yazan transaction'ın içinde): aynı tespiti iki işlem aynı anda kullanılabilir okusa da yalnız biri harcar, kaybeden `VerificationUnusable` alır ve geri sarılır. Kart sonradan değişse de satırdaki görüntü o günkü hâlidir.
  - **Kural.** Kimlik yalnız **müşteri** kartında istenir; toptancı ve atölye kartına fiş ya da cari tahsilat/ödeme sormaz; bu kartlarda TL karşılığı **bilinirse işleme yazılır, bilinmezse işlem yine de durmaz** (kur eksikliği yalnız kimlik istenen kartı durdurur). Kartsız işlem eşiği geçemez. Satıcı için toptancı kartı, olmayan kartla aynı cevabı alır ("bulunamadı"): kart kuralı kimlik kapısından **önce** sorulur, yoksa iki cevap (404 / 409) toptancı kartlarının numaralarını ele verirdi. Şirketin vergi numarası VKN kontrol hanesinden geçer (şahıs firmasında TCKN de olur): yanlış yazılmış numara, numarayla eşleşen dondurma listesi kontrolünü sessizce atlatırdı. Kimliğin görüntüsü **isteğe bağlıdır** (md. 6/2: görüntü *ya da* bilgilerin kaydı; 13.10.2026): satıcı ön ve arka yüzü ekleyebilir (`DocumentFront`, `DocumentBack`), eklemezse işlem yine tamamlanır. Saklanan görüntüler imzanın kendisi ya da imzalı formun fotoğrafı ile bu isteğe bağlı iki yüzdür ve **yalnız veritabanındadır** — nesne depolamaya, log'a, AI'ya gitmez.
  - **Kural.** Kimlik verisi (ad, TC/VKN, belge no, doğum tarihi, adres, imza) hata mesajına, log'a ve `Error.Extensions`'a girmez. 409'un `identification` uzantısı yalnız eşiği, tutarları, tarihleri ve önceki işlemlerin fiş numaralarını taşır.
  - **Tuzak.** "Boş form" yolunda kart yalnız ad ile TC/VKN'yi (ve "yabancı" işaretini) alır; gerisi kâğıttadır. Gelen boş alanlar kartın dolu bilgisini silmesin diye başka hiçbir alan karta yazılmaz; kaydın anlık görüntüsü de yalnız bunları taşır — kartın eski adresi "kontrol edildi" diye yazılmaz.
  - **Tuzak.** Sunucu kimliği zarar-onayı sorusundan **önce** yargılar. İstemci kimlik cevabından sonra aynı fişi `acceptLoss` olmadan yollar; zarar sorusu ardından gelirse kimlik, sorunun cevabında da aynen taşınır.
  - **Yapılmadı (sahip kararları, 12.10.2026).** Toptancıdan mal alışı, başkası adına işlem (ikinci kişi, vekâletname), KNSK, NFC ve MRZ okuma. Kimlik görüntüsü 13.10.2026'da isteğe bağlı olarak eklendi (3. plan). Saklama (8 yıl) ve anonimleştirme yapılmaz (sahip kararı, 13.10.2026; bkz. 6.).

### 2. Eşik motoru

- **İşlem tutarı.** Fişin iki tarafı ayrı değerlendirilir: verilenlerin (satılan ürün, sarrafiye, gram altın, nakit döviz) ve alınanların (hurda, sarrafiye, döviz) fiş anındaki kurla TL karşılığı. İki taraftan **büyüğü** eşikle karşılaştırılır. *Ürün kararı* — mevzuat takas fişinde tutarın nasıl alınacağını tanımlamaz; brüt taraf net farktan daha temkinlidir.
- **Eşik.** Cumhurbaşkanı Kararıyla değişir ve dört kez değişti (birleştirilmiş metnin dipnotları): 24.02.2021'de 75.000, 16.06.2022'de 85.000, 14.01.2023'te 185.000, 7.10.2026'da **370.000 TL**. 11845 sayılı Karar geçiş hükmü içermez; fiş tarihi esas alınır. Yazılımda eşik **tek bir ayardır** (`IdentificationOptions.ThresholdTry`); tarihli tablo tutulmaz (sistem yayında değil, eski fiş yok — sahip kararı, 12.10.2026). Her işlem değerlendirildiği eşiği kendi satırına yazar; kayıtlar sekiz yıl saklandığı için "o gün eşik neydi" böyle cevaplanır.
- **Tek fiş eşiği aşarsa** fiş, kimlik alanları eksiksiz olmadan **kapanmaz** (md. 5/2, md. 22). Bu mevzuatın açık hükmüdür; yönetici bypass'ı yoktur. Müşterisiz fiş eşiği aşamaz.
- **Bağlantılı işlem — uyarı, zorlama yok.** Mevzuat bağlantılı işlemlerin toplanmasını ister ama süre vermez ve neyin bağlantılı olduğunu işlemin niteliğine bırakır (MASAK SSS 44). Bu yüzden yazılım sabit bir süre dayatmaz: müşterinin aynı mahiyetteki (satış↔satış, alım↔alım) önceki fişleriyle toplam eşiğe ulaşıyorsa satıcıya bu fişleri listeleyip **"Bu işlemler bağlantılı mı?"** diye sorar. Satıcı "evet" derse kimlik zorunlu olur (md. 5/1-b); "hayır" derse fiş kapanır ve cevap kaydedilir. Uyarının geriye kaç gün baktığı yalnız bir ekran ayarıdır, yasal bir süre olarak sunulmaz.
- **Uygulandı (13.10.2026, plan 2/4).** Kapı `IdentificationGate`'tir; fiş ve cari tahsilat/ödeme aynı kapıdan geçer. Tutarın TL karşılığını `LiraValuation` hesaplar.
  - **Kural.** Fişte tutar iki tarafın büyüğüdür (verdiğimiz ya da aldığımız); cari harekette hareketin kendisidir. Döviz ve gram altın o anki kurla TL'ye çevrilir. **Kur tahmin edilmez**: karşılık bulunamazsa işlem `Identification.RateUnavailable` ile (503) durur, sessizce 0 sayılmaz.
  - **Kural.** Fişin tarafı paranın değil **malın gittiği yöndür** (`LiraValuation.OfFis`): altın girdiyse alım, çıktıysa satış; hiç altın oynamadıysa (döviz bozdurma, gümüş) büyük para tarafı, eşitlikte satış. Hurdayı nakitle alan fiş bu yüzden satışla değil başka alımlarla toplanır — para tarafından bakınca ikisi eşit çıkar ve satış sayılırdı.
  - **Kural.** Bağlantılı soru yalnız aynı tarafın (satış↔satış, alım↔alım) önceki ve **kimliğe bağlanmamış** işlemlerine bakar; geriye bakış varsayılan 30 gündür ve yalnız sorunun ne kadar uzağa uzandığıdır. "Bağlantılı" denen önceki işlemler, o işlemin tespitiyle **birlikte kapsanır** (kendi satırlarına aynı tespit yazılır) ve bir daha toplanmaz; yoksa bir sonraki küçük işlem aynı müşteri için aynı soruyu yine sorardı. "Bağlantılı değil" cevabı işleme yazılır (`LinkedAnswer`) — **yalnız soru gerçekten çıkmışsa**; sorulmamış bir soruya gelen cevap ve eşik tutarıyla gelen cevap yazılmaz. İstemci cevabı sepet ya da tutar değişince unutur (başka toplam, başka soru); "bağlantılı" kimliği zorunlu kılar. Her eşik üstü işlemde kimlik yeniden alınır: kayıtlı bilgiler gösterilir, satıcı "aslını gördüm" der, imza yeniden alınır.
  - **Kural.** Reddedilen işlem 409 ile döner: `Identification.Required`, `.LinkedQuestion`, `.VerificationUnusable` ve kartsız işlem için `.CustomerRequired`. İlk üçünün gövdesindeki `identification` uzantısını OpenAPI tarif eder; istemcinin diyaloğu o uzantıdan çizilir. Fişte kimliğin içeriği görünmez; "kimlik tespiti yapıldı" satırını yalnız sahip görür (ekranda gizlenir; üç bayrak veride satıcıya da gider, çünkü kimlikten hiçbir şey taşımaz).
  - **Tuzak.** İmzayı ve formun fotoğrafını tutan sütun hiçbir okuma yolundan **dönmez**; görüntüleme ve denetim dışa aktarımı 4. planın işidir.

### 3. Dondurma listesi taraması

- **MASAK'ın sitesinde ne var (26.09.2026).** Ayrı bir "sorgu ekranı" ve "liste ekranı" yoktur; aynı veriyi gösteren bir sayfa ve dört alt sayfa vardır:
  - **Ana sayfa + Kişi Arama:** <https://masak.hmb.gov.tr/bkk-ile-malvarliklari-dondurulanlar> — üstte dört kategoriye bağlantı, altta *Kişi Arama* formu (Adı Soyadı Ünvan, Uyruk, Örgüt, Yaptırım türü). Form, aşağıdaki uç noktayı çağırır.
  - **A — BMGK kararları** (6415 md. 5): <https://masak.hmb.gov.tr/5-maddeye-iliskin-bakanlar-kurulu-kararlari>
  - **B — Yabancı ülke talepleri** (6415 md. 6): <https://masak.hmb.gov.tr/6-maddeye-iliskin-bakanlar-kurulu-kararlari>
  - **C — İç dondurma** (6415 md. 7): <https://masak.hmb.gov.tr/7madde>
  - **D — Kitle imha silahları** (7262 md. 3/A–3/B): <https://masak.hmb.gov.tr/3a3b>
  - Her kategori sayfasında iki şey vardır: **Toplu Liste** (Word / Excel / CSV; dosyayı MASAK elle yükler, adında ve klasöründe tarih olur — A: 08.09.2026, D: 29.07.2026; kayıt sayıları ve bazı adlar aramadaki veriyle birebir aynı değildir) ve **karar tablosu** (karar tarih/sayısı, Gazete tarih/sayısı ve Gazete PDF bağlantısı, açıklama: *bilgiler güncellenmiştir / kaldırılmıştır / dondurma kararı alınmıştır*).
  - Bizim kaynağımız Kişi Arama'nın uç noktasıdır (canlı veri tabanı, tek istekte tüm liste, TCKN alanı dolu); resmî dosyalar yedektir; karar tabloları yalnız kararların tarihçesini gösterir (değişme sıklığını buradan ölçtük), sisteme bağlanmaz.
- **Veri kaynağı — denendi, çalışıyor (25.09.2026).** MASAK sayfasının kendi arayüzünün arka planda kullandığı uç nokta listenin tamamını JSON döndürür; tarayıcı gerekmez:
  - `GET https://masak.hmb.gov.tr/portal/v2/masak/mvd/yaptirim` → 4 yaptırım türü.
  - `POST https://masak.hmb.gov.tr/portal/v2/masak/mvd/malvarligi-dondurulanlar`, gövde `{"ad":"","uyruk":"","orgut":"","yaptirim":""}`. Boş sorgu **tüm listeyi tek istekte** döndürür (26.09.2026: 2.302 kayıt). `yaptirim` alanına tür yazılırsa yalnız o tür gelir.
  - Sonuç: 7262 → 275, BMGK → 476, iç dondurma → 1.442, yabancı ülke talebi → 109; **toplam 2.302 kayıt**. Aynı liste 29 örgüt filtresiyle ayrıca çekildi, kayıtlar birebir aynı çıktı → dört tür listenin tamamıdır.
  - Alanlar: `sira_no`, `ad_soyad_unvan`, `tckn_vkn`, `uyrugu`, `diger_uyruk`, `yaptirim_turu`, `anne_adı`, `baba_adı`, `dogum_tarihi`, `dogum_yeri`, `orgutu`, `karar_sayisi`, `diger_adlari`.
  - **Türk uyruklu 1.102 kaydın 1.101'inde T.C. kimlik no vardır** → Türk müşteri TCKN ile birebir eşleşir; isim ve doğum tarihiyle eşleştirme yalnız TCKN'si olmayan kayıtlarda (çoğu yabancı) gerekir.
- **Kısıtlar.** Bu belgelenmiş bir API değildir; sitenin kendi arayüzünün kullandığı iç uç noktadır ve haber vermeden değişebilir. Kısa sürede art arda çok istek bağlantıyı kesiyor (denendi) → istekler arasında 2 saniye bekleme ve hata alınca artan beklemeyle yeniden deneme. Tam çekim tek istektir: 0,3 saniye, yaklaşık 146 KB sıkıştırılmış / 1,2 MB ham (26.09.2026'da ölçüldü). **İstemci gzip ister:** sıkıştırmasız aynı liste ~10 saniye sürer ve satışın 3 saniyelik bekleme süresini aşar (12.10.2026). Çekim başarısız olursa ya da toplam kayıt sayısı bir önceki çekime göre sert düşerse eski liste korunur; art arda 3 başarısız çekimde KuyumSmart ekibine uyarı gider.
- **B planı.** Uç nokta kapanırsa kategori sayfalarındaki resmî Toplu Liste dosyaları (CSV/Excel) indirilir: kaynak yine MASAK'tır, üçüncü tarafa veri gitmez; dosyalar elle yüklendiği için arama verisinden geride kalabilir. Son çare [SecuriX](https://www.securix.tr/) (İstanbul) API'sidir — aynı listeyi günlük güncelleyip sorgulatıyor; müşteri adları üçüncü bir firmaya gideceğinden alt veri işleyen sözleşmesi gerekir ve aydınlatma metninde anılır (firma yurt içinde olduğundan KVKK md. 9 gündeme gelmez).
- **Saklama.** Liste kayıtları ayrı tabloda, çekildiği tarih ve bölümüyle (A/B/C/D, dayanak madde) tutulur. Liste tenant'lar arası paylaşılır; eşleşme kayıtları tenant'a özeldir.
- **Ekipte görünürlük.** KuyumSmart ekibinin yönetim ekranında liste ve durumu görünür: son başarılı çekim zamanı, kayıt sayısı (kategori kırılımıyla), liste özeti (sürüm), son başarısız çekimler ve listede ad / TCKN arama kutusu. Kuyumcuya bu ekran açılmaz: satıcı liste adını hiç görmez (ŞİB gizliliği, md. 29/2), işletme sahibi yalnız eşleşen kaydı inceleme ekranında görür.
- **Tazeleme — tek iş, iki tetik.** Tek bir iş vardır: MASAK'a **tek istek** at, gelen listeyi kayıtlı listeyle karşılaştır (içerik özeti), değiştiyse tabloyu **tamamen değiştir** (kaldırma kararıyla çıkan kişi de düşer). Tam liste tek istektir: 0,3 saniye, yaklaşık 146 KB sıkıştırılmış (26.09.2026'da ölçüldü). Liste tek merkezî kopyadır, dükkân başına çekim yoktur. İş iki yerden çağrılır:
  - **Fiş kapanırken:** müşterili fiş kapanmadan önce son çekim 10 dakikadan eskiyse iş çalışır, ardından müşteri **yerel** listeye karşı taranır. Satış anında baktığımız liste en fazla 10 dakikalıktır (sahip kararı, 14.10.2026; önce 1 dakikaydı — liste ayda bir-iki kez değişirken yoğun bir günde MASAK'a 1.440 kez soruluyor, her seferinde bir satış bekliyordu), üstelik TCKN ile eşleşir. Bu aralık, art arda isteğin bağlantıyı kesmesini de önler (`FreezeListOptions.FreshFor`).
  - **Arka planda günde bir kez** (gece, karar 12.10.2026; önce 30 dakikaydı, gereksiz sıktı): satış yokken de listenin değiştiğini görmek ve açık ilişkisi olan müşterileri taramak için. Liste ayda bir-iki kez değişir; 6415 md. 12/3'ün 30 günlük bildirim süresine göre bir gün fazlasıyla yeter.
  - **Değişiklik algılanınca** açık ilişkisi olan müşteriler **en geç bir gün içinde** yeniden taranır: günlük iş, "en son hangi liste sürümü için tarandı" sorusuna bakar (yenilemenin "değişti" demesine değil), çünkü listenin değiştiğini ilk gören çoğu kez bir satıştır, iş değil ([Ne zaman taranır](#3-dondurma-listesi-taraması)).
  - **MASAK'a ulaşılamazsa** satış **engellenmez** (mevzuat böyle bir engel istemez; üçüncü tarafın kesintisi satışı durdurmamalıdır): eski kopyayla devam edilir, satıcıya bir şey gösterilmez, olay kayda geçer ve işletme sahibine bildirilir (ekip uyarısı için bkz. Kısıtlar). *Avukata sorulacak nokta* ([Açık sorular](#açık-sorular--sahip-kararı), 4).
  - Her tarama kaydına **liste sürümü** (özet + çekim zamanı) yazılır → denetimde "o tarihte hangi listeye karşı bakıldı" gösterilebilir. Elle "şimdi güncelle" düğmesi işletme sahibinde bulunur.
  - **Bilerek yapılmayanlar:** MASAK'a canlı ad sorgusu (arama TC ile yapılamaz ve harfe duyarlıdır: küçük harf ya da ASCII yazımda sonuç dönmez; tam listeyi çekip yerelde TCKN ile eşleştirmek hem daha basit hem daha güvenilir), kategori sayfalarındaki karar tablolarını izlemek ve Resmî Gazete'yi izlemek. Mevzuatta bunların karşılığı yoktur.
  - **Boşluk ve sorumluluk.** 6415 md. 15/1 yalnız kararı yerine getirmeyeni değil, *"yerine getirmekte ihmal veya gecikme gösteren"*i de cezalandırır (6 ay–2 yıl); "gecikme"nin kaç dakika olduğu yazılı değildir. Kuyumcunun bilebileceği liste MASAK'ın sitesindeki listedir; Gazete ile o sitenin güncellenmesi arasındaki süre kuyumcunun ya da bizim elimizde değildir. Satış anında liste en fazla 10 dakikalıktır (elle kontrolün göstereceğinden en çok bu kadar geride kalabilir); liste değişince açık ilişkisi olan müşteriler en geç bir gün içinde taranır ve eşleşme işletme sahibine bildirilir (md. 12/3'ün süresi 30 gündür). "Gecikme" kavramına yargı ya da MASAK görüşü yoktur → *avukata sorulacak nokta* ([Açık sorular](#açık-sorular--sahip-kararı), 4).
- **Ne zaman taranır** (karar 12.10.2026: [Kararlaştırılanlar](#açık-sorular--sahip-kararı)). Sistemin kişinin kim olduğunu bildiği her işlemde ve işlem bitmeden: (a) kartın TC'si ya da adı kaydedilirken, (b) müşteri kartı bağlı her fiş kapanmadan önce (önce liste taze çekilir) ve fatura kesilmeden hemen önce, (c) liste her değiştiğinde, en geç bir gün içinde, **yalnız açık ilişkisi olan müşteriler yeniden**: **cari bakiyesi sıfırdan farklı olan** müşteri (hangi birimde olursa olsun: dükkân ona borçlu ya da o dükkâna). Sistemde emanet ve teslim edilmemiş iş (tamir, sipariş, depozito) kaydı yoktur (12.10.2026 taraması); bunlar bir gün eklenirse "açık ilişki" tanımına girer. (c)'nin dayanağı 6415 md. 12/3 (dondurulan kişiyle alacak-borç ilişkisi olan, kararın Gazete'de yayımından itibaren en geç 30 gün içinde tutarı ve dayanağı MASAK'a bildirir) ve md. 13/1 (dondurulan kişinin malvarlığının transferini, örneğin emanetin iadesini, sağlamamak ya da kolaylaştırmamak): bu müşteri dükkâna gelmese de kuyumcunun elinde onun malvarlığı ya da ona borcu vardır. **İlişkisi kapanmış eski müşteri** (örneğin üç yıl önce bir kez alışveriş yapmış, cari, emanet ve açık işi olmayan) **liste değişince taranmaz**: kuyumcuda onun malvarlığı yoktur, yerine getirilecek bir karar yoktur; yeniden geldiğinde satış anında zaten taranır. Uyum Yön. md. 32/A-2'nin *"müşterilerin ve işlemlerin devamlı olarak izlenmesi"* cümlesi kapsamı tanımlamaz; bu dar okuma *avukata sorulacak nokta* ([Açık sorular](#açık-sorular--sahip-kararı), 5). Tarama arka planda çalışır; eşleşme yoksa kimse bir şey görmez.
- **Eşleşme** (karar 12.10.2026). Müşterinin T.C. kimlik no'su listedeki `tckn_vkn` ile **birebir** karşılaştırılır; listede numarası olan kayıtlarda ada bakılmaz. Kartın adı yalnız listede **ne numarası ne doğum tarihi olan** kayıtlarla karşılaştırılır; ad Türkçe karakterlere dayanıklı normalleştirilir (ı/i, ş/s, ğ/g, ü/u, ö/o, ç/c; büyük-küçük harf; diğer adlar). Bu sınırın nedeni: ad tek başına bir kişiyi tanımlamaz, aynı ad-soyada sahip yüzlerce kişi olabilir. **Ayırt edici bilgisi olmayan liste kaydında isim eşleşmesi tek başına eşleşme sayılır** (Uygulama Rehberi) — ad eşleşmesi tam olarak bu kayıtlarla sınırlıdır.
  - **Canlı listeden sayım (12.10.2026):** 2.302 kaydın **1.580**'inde numara var (yalnız numarayla eşleşir); **722**'sinde yok. Bu 722'nin 216'sında doğum tarihi var, **506'sında yalnız ad var**. 506 kaydın içine bakıldı: çoğu yabancı ad ve kuruluş (ISIS-…, Time to Help-…, Kurdish Red Moon …, Arapça ve Rusça adlar); yaygın bir Türk ad-soyad görülmedi. Bu bir anlık görüntüdür; liste değişince yeniden sayılabilir.
  - **Doğum tarihli 216 kayıt:** ad + doğum tarihi karşılaştırması kartta doğum tarihi olunca (kimlik tespiti aşaması, aşağıda "Uygulama sırası") gelir. O zamana kadar bu 216 kayıtla ad karşılaştırması yapılmaz.
- **Eşleşmede.**
  - Fiş kapanmaz; satıcı yalnız "Bu işlem için yönetici onayı gerekiyor" görür — liste adı geçmez (ŞİB gizliliği, md. 29/2).
  - İşletme sahibi — **yalnız `TenantAdmin`**; stok sorumlusu ve satıcı inceleme ekranını görmez; sahibin hesabına bürünülmüş destek oturumu sahibin gördüğünü görür (*ürün kararı, 14.10.2026*: destek, sahibin takıldığı ekranı görebilmeli) — müşteri ile liste kaydını yan yana görür ve karar verir: **yanlış eşleşme** (başka kişi; gerekçe zorunlu, 8 yıl saklanır) ya da **gerçek eşleşme**. Yanlış eşleşme kararı o kart ve o liste kaydı için hatırlanır; aynı kart bir daha durdurulmaz. Kartın TC'si ya da adı değişirse ya da liste kaydı güncellenirse karar yeniden sorulur (*ürün kararı*). **Bekleyen ya da onaylanmış kart değişirse** kayıt hâlâ listedeyse kart durmaya devam eder ve sahibe kartın yeni hâli için yeni bir inceleme düşer (TC'yi ya da adın bir harfini yeniden yazmak kartı temize çıkarmaz; kartı yalnız sahip serbest bırakır); kayıt listeden çıkmışsa kart serbest kalır. Kart ya da kayıt değişince eski **bekleyen** inceleme "geçerliliğini yitirdi" olur: bir şeyi tutmaz, karara bağlanamaz, kart eski haline dönerse yeniden bekleyene döner.
  - Gerçek eşleşmede işlem yapılmaz (6415 md. 10, 13/1). Ekran ŞİB'i (SK-35) 10 iş günü içinde MASAK Online'dan göndermeyi hatırlatır (5549 md. 4/1 *yapılan veya yapılmaya teşebbüs edilen* işlemi kapsar, yani işlem yapılmamış olması bildirimi kaldırmaz; kanun metni bu oturumda PDF olarak okunamadı, ifade ikincil kaynaktan alındı — avukata okutulacak metne eklendi). ŞİB hiçbir zaman otomatik gitmez, yalnız sahip "gerçek eşleşme" derse hatırlatılır; müşterinin cari bakiyesi varsa md. 12/3'teki **30 günlük** alacak/borç bildirimini de hatırlatır.
  - **A bölümü (BM Güvenlik Konseyi) eşleşmesinde süre "ivedilikle"dir.** MASAK Genel Tebliği Sıra No: 34 md. 5 (RG 23.09.2026), BM listesindeki kişinin yapmak istediği işlemin *"ivedilikle Başkanlığa bildirilmesine ve ertelenmesine"* yönelik tedbirleri yükümlüye yükler; fiş zaten kapanmaz (erteleme). Gerçek eşleşme A bölümündense inceleme ekranı 10 iş günü yerine **"ivedilikle MASAK'a bildirin"** der; bildirimi işletme yapar. Tebliğ gün sayısı ve kanal yazmaz ([Açık sorular](#açık-sorular--sahip-kararı), 6).
  - Müşteriye yapılacak ödemelerde nakit seçeneği kapanır (md. 13/5). Yazılımdaki karşılığı: tutan kart yalnız fişte değil, cari **Tahsilat / Ödeme** girişinde ve tedarikçiden **stok alımında** da durur (aynı nötr `Approval.Required`). Düzeltme ve açılış bakiyesi para oynatmadığı için sorulmaz. **Satış iptali taranmaz** (*ürün kararı*: hatalı bir fişi geri almak sahibi tuzağa düşürmesin); iptalde kişiye geri verilen paranın md. 13/5 kapsamına girip girmediği avukata sorulacak.
- **Uygulandı (12.10.2026, plan 1/4).** Liste taraması çalışıyor; kimlik tespiti, ŞİB notu ve saklama sonraki planlarda. Kod: `Domain/Compliance`, `Application/Compliance` (`IComplianceScreening` fiş, kart, fatura, cari Tahsilat/Ödeme ve stok alımının tek kapısıdır), iş `FreezeListRefreshJob`; ekranlar `/admin/compliance` (sahip) ve `/platform/freeze-list` (ekip).
  - **Kural.** Liste platformundur (tenant'sız) ve değişince tamamen değiştirilir; eşleşme, tarama ve karar mağazanındır. Sahibin kararı kartın ve kaydın o anki **parmak izine** bağlıdır: ikisinden biri değişirse yeniden sorulur. Satıcının göreceği tek şey nötr `Approval.Required`'dır.
  - **Tuzak: silinen ve aynı anda karar verilen kart.** Tarama silinmiş kartı da okur: bekleyen ya da onaylanmış incelemesi olan kart silinse de tutulur, eski fişinin faturası taranır — kartı yalnız sahibin kararı bırakır. İncelemenin durumu eşzamanlılık belirtecidir (`FreezeListMatch.Status`): iki sahip aynı anda karar verirse ikincisi `Compliance.Match.AlreadyDecided` alır, ilk karar kalır.
  - **Tuzak: MASAK'ın verisi.** `sira_no` alfabetik **konumdur**, kimlik değil (bir ad eklenince sonrakilerin hepsi kayar): parmak izi ve eşleşme anahtarı içerikten kurulur, numaradan değil. Aynı içerikle iki kez basılmış iki satır tek kayıttır: bir kart onlara tek inceleme açar (`FreezeListIndex.Match` isabetleri parmak izine göre teke indirir). `tckn_vkn` bazı kayıtlarda TCKN ile VKN'yi bitişik tek rakam dizisi olarak yazar (12.10.2026: 12 iç dondurma kaydı, 21 hane); yalnız parçaları resmî kontrol hanelerini geçen dizi sayılır, böylece 18 haneli yabancı kimlikler dışarıda kalır.
  - **Tuzak.** Açık ilişki taraması sürüme bağlıdır, "yenileme değişti dedi"ye değil: listenin değiştiğini ilk gören çoğu kez bir satıştır ve iş "değişmedi" görür.

### 4. KNSK

> **Ertelendi (12.10.2026, sahip kararı).** İlk sürümde KNSK yok; aşağıdaki tasarım, yeniden ele alındığında kullanılmak üzere duruyor.

- **Karar 12.10.2026 — sorusuz.** Müşteriye "bakan mısınız" diye sorulmaz. Kimlik tespitinde zaten zorunlu olan `Occupation` (md. 6/1) yazılır; formda tek bir `PepStatus` seçimi vardır, **varsayılanı "Değil"**. Kuyumcu, mesleğe bakarak (belediye başkanı, milletvekili …) kendisi işaretler. Boş/"Değil" bırakılırsa fiş yine kapanır; hiçbir şey zorlanmaz. Bunun "makul tedbir" (Tebliğ 21 md. 4/1) için yeterli olduğu avukata sorulur. Seçenekler Rehber'in üç kategorisi ve "yakını" durumudur.
- KNSK olmak yasak değildir; işlem yapılır. Sıradan müşteriden farkı yalnız aşağıdaki üç ek iştir (sahip onayı, bir cümle fon kaynağı notu, kartta işaret) ve yalnız yabancı ya da sahibin "yüksek riskli" dediği yerli KNSK'da uygulanır. Karttaki "yüksek risk" işareti kendiliğinden hiçbir şeyi engellemez; kartı açana "dikkat" gösterir — mevzuattaki "sıkı gözetim"in yazılımdaki karşılığı budur.
- **Yabancı KNSK:** fiş işletme sahibinin onayı olmadan kapanmaz; "fon kaynağı" notu zorunludur; müşteri kalıcı "yüksek risk" etiketi alır (md. 4/3).
- **Yerli KNSK:** risk değerlendirmesi işletme sahibine sorulur; "yüksek" seçilirse yabancıdaki kurallar uygulanır (md. 4/4).
- `PepEndedAt` dolduktan sonra da kurallar en az 1 yıl sürer (md. 4/7).
- Ticari PEP veritabanı entegrasyonu **kapsam dışıdır** (Rehber: "ilave kaynak").

### 5. ŞİB desteği

> **İptal (13.10.2026, sahip kararı).** Bildirimi kanun kuyumcuya bırakır, MASAK Online'dan elle gönderilir; yazılımın ayrı bir not ekranı tutması gerekmez. Eşleşme inceleme ekranı "aynı kişi" kararında ne yapılacağını ve son tarihi zaten söyler.

- İşletme sahibine özel **"Şüpheli işlem notu"**: fiş(ler), müşteri, gözlem ve seçilen T-008 tipleri. MASAK Online formunun istediği alanları tek ekranda toplar; gönderimi kuyumcu yapar.
- Gönderildiğinde tarih ve MASAK referans numarası kaydedilir.
- Bu kayıtları **yalnız işletme sahibi rolü** görür; satıcı ve stok sorumlusu göremez (md. 29). Sahibin hesabına bürünülmüş destek oturumu sahibin gördüğünü görür — platform kaydı mağaza adına tutar; aydınlatma metni buna göre avukatça okunmalı. Müşteri ekranında, fişte ya da raporda iz bırakmaz.
- Saklama 8 yıl (md. 46/2).

### 6. Saklama ve silme

> **Şimdilik yapılmaz (13.10.2026, sahip kararı).** Sistem hiçbir kimlik kaydını silmez (müşteri silme yalnız gizler), bu yüzden 8 yıllık saklama bugünkü haliyle karşılanır. 8 yıl sonra silme ilk kez 2034'te gerekir; o zaman ele alınır.

- Kimlik tespiti yapılmış müşterinin kimlik alanları ve ilgili fişler, **son işlem tarihinden itibaren 8 yıl** silinemez (md. 46/1). Silme talebi bu süre içinde reddedilir; gerekçe aydınlatma metninde yazar.
- 8 yıl dolunca zamanlanmış iş kimlik alanlarını **anonimleştirir** (KVKK md. 7). Satış ve kasa kayıtları muhasebe için kalır, kişiyle bağı kopar.
- Kimlik tespiti gerektirmemiş müşterinin silinmesi bugünkü soft delete yerine anonimleştirme olur.

### 7. Güvenlik ve erişim

> **Şimdilik yapılmaz (13.10.2026, sahip kararı).** Şifreleme ve görüntüleme kaydı kanunda sayılmaz (md. 12 yöntem vermez). Kimlik kaydını görme yalnız işletme sahibine açıktır (ibraz ekranı).

KVKK md. 12 *"uygun güvenlik düzeyi"* ister ama yöntem saymaz. Asgari:

- Kimlik alanlarını görme yetkisi rolle sınırlanır (işletme sahibi + atanan yönetici). Satıcı fişte yalnız "kimlik tamam ✓" görür.
- Kimlik verisi log, izleme, hata raporu ve AI isteklerine **girmez** (yurt dışı aktarım). EF'in SQL parametrelerini log'a yazan hassas veri günlüğü varsayılan **kapalıdır**; yalnız Development'ta `Database__SensitiveDataLogging=true` (`.env`) ile açılır.

Önerilen, zorunlu olmayan: kimlik alanlarının veritabanında şifrelenmesi ve kimlik verisinin kimler
tarafından görüntülendiğinin kaydı. Bir veri ihlalinde "uygun güvenlik düzeyi" bunlarla savunulur.

### 8. Aydınlatma

- İşletme bazında düzenlenebilir aydınlatma metni; KuyumSmart md. 10'daki başlıklarla (veri sorumlusu, amaç, aktarım, yöntem ve hukuki sebep, haklar) şablon verir. Metnin sürümü tutulur.
- Kimlik tespitinde metin müşteriye gösterilir, basılır ya da QR'la açılır. Hangi sürümün ne zaman gösterildiği müşteri kaydına yazılır (ispat için).
- **Açık rıza kutusu yoktur** (2026/347).
- **Uygulandı (13.10.2026, plan 2/4).** Metin `PrivacyNotice` sabitidir: **tek standart metin, yalnız Türkçe**; mağazanın unvanı ve adresi (fatura satıcı bloğundan) içine yazılır. Mağaza metni **düzenleyemez** — işletme bazında düzenleme ve QR ile açma yapılmadı. Sürümü `PrivacyNotice.Version`'dır ve her tespite yazılır; metin değişirse sürüm de değişir (eski sürümü gönderen pencere `Identification.Validation.DisclosureOutdated` alır).
  - **Ekranda imza** yönteminde metin açık gelir (müşteri imzadan önce okur); kâğıt formda metin formun üstünde basılıdır, panel kapalı kalır. Metin görüntünün **alınabileceğini** söyler, zerrin sormaz: satıcı karar verir, aydınlatma rıza gibi görünmemelidir.
  - **Metin avukata okutulacak.** `PrivacyNotice.cs` canlıya almadan önce bir avukata okutulmalıdır (hukuki sebep md. 5/2-a ve ç, saklama süresi, "yurt dışına aktarılmaz" cümlesi).
- Mevcut "Pazarlama İzni (KVKK)" bayrağı ayrı bir konudur. Ticari elektronik ileti mevzuatına (6563 sayılı Kanun) tabidir ve bu belgede incelenmedi. Adındaki "(KVKK)" ifadesi gözden geçirilmelidir.

### 9. Denetim dışa aktarımı

> **Yerine: ibraz ekranı (13.10.2026, sahip kararı).** Dışa aktarma yapılmaz. İşletme sahibi müşteri kartında o müşterinin kimlik kayıtlarını listeler, birini açınca alınan bilgiler ve imzalı formun fotoğrafı (ya da ekran imzası) görünür. Denetçiye bu gösterilir (md. 46 "istenince ibraz").

- **Uygulandı (13.10.2026, plan 3/3).** Müşteri kartında "Kimlik kayıtları" sekmesi; arkasında `Identification` grubunun üç okuma ucu: kartın kayıtları, bir kayıt ve kayıtta tutulan bir dosya (imza ya da imzalı form, alınmışsa kimliğin ön ve arka yüzü — `VerificationFile`). Üçü **yalnız işletme sahibine** açıktır (`TenantAdminPolicy`): satıcı ve stok sorumlusu 403 alır ve sekmeyi görmez. Sahibin hesabına bürünülmüş (impersonation) destek oturumu sahibin gördüğünü görür (14.10.2026'da açıldı; öncesinde 403 alıyordu). Bir kayıt, tespit anındaki anlık kopyadan okunur — kartın bugünkü halinden değil. Liste ve detay hiçbir fotoğrafın baytını okumaz; her biri yalnız dosya ucundan iner; üç uç da `Cache-Control: no-store` ile döner (ortak sayaç telefonunun önbelleğinde kalmasın) ve veritabanından çıkıp doğrudan döner (depolama, CDN, log yok).
  - **Kural.** Kimlik kayıtlarına tek giriş kartın kendisidir ve sekme yalnız müşteri kartında çıkar; bu yüzden kimliği alınmış bir müşteri **silinemez ve tedarikçiye çevrilemez** (`CounterpartyErrors.HasIdentification`). Kimliği hiç alınmamış kartta ikisi de serbesttir: rolü değiştirmek sahibin (ve stok sorumlusunun) kendi kararıdır, satıcı rolü zaten değiştiremez.

Dönem ya da müşteri bazında, kimlik tespiti yapılmış işlemler, liste tarama sonuçları, yanlış eşleşme
gerekçeleri ve KNSK kararları tek dosyada dışa aktarılır (md. 46 ibraz, md. 31). ŞİB kayıtları bu
dışa aktarıma **girmez**; ayrı ve yalnız işletme sahibine açıktır.

---

## Yapılmayacaklar

Mevzuat istemediği ya da risk getirdiği için:

- OFAC, AB, Birleşik Krallık, EGM "terör arananlar" taraması.
- Ticari PEP veritabanı aboneliği.
- MASAK'a otomatik bildirim (API yok).
- Çip fotoğrafıyla otomatik yüz eşleştirme (biyometrik → özel nitelikli veri).
- Kimlik görüntüsünü zorunlu tutmak (her işlemde isteğe bağlıdır).
- Bağlantılı işlem için sabit bir gün sayısı dayatmak (mevzuatta yok).
- MASAK verisi için açık rıza ya da SMS onayı.
- SMS OTP ile imzasız kimlik tespiti (md. 16 yalnız finansal kuruluşlar içindir; kuyumcuda imza zorunlu).
- Kimlik verisini S3'e, CDN'e, loglara ya da AI sağlayıcılarına göndermek.
- Satıcıya ya da müşteriye "MASAK listesi", "şüpheli işlem" ifadesi göstermek.

---

## Açık sorular — sahip kararı

Kararlaştırılanlar (25.09.2026): imza ekranda dijital ya da basılı formda alınır, kuyumcu seçer;
bağlantılı işlemde süre dayatılmaz, uyarı verilir; kimlik görüntüsü isteğe bağlıdır (13.10.2026: ayar yok, her işlemde satıcı dilerse ekler).

**Karar (20.10.2026, sahip) — mağaza başına MASAK anahtarı:** bir mağaza MASAK kullanmak istemezse platform
(yalnız SuperAdmin, *Kiracılar* ekranındaki kalkan düğmesi) o mağaza için kapatır: `TenantSettings.ComplianceEnabled`.
Kapalıyken eşik üstü satışta ve cari tahsilat/ödemede kimlik ve imza istenmez (`IdentificationGate`), kartlar dondurma
listesinde taranmaz, kayıt düşülmez, açık bir inceleme de kartı durdurmaz (`FreezeListScreener`), sahibin menüsünde
"Uyum" satırı görünmez. Varsayılan açıktır; açıkken alınmış kayıtlara dokunulmaz. Yasal yükümlülük mağazada kalır,
yazılım yalnız zorlamayı bırakır — kapatmadan önce mağazanın yazılı talebi alınır. Mağaza sahibi kendi kapatamaz.

**Kararlaştırılanlar (12.10.2026) — dondurma listesi taraması, sistem işleyişi:**

- **Tarama anı.** Sistem kişinin kim olduğunu bildiği her işlemde, işlem bitmeden tarar: müşteri kartı bağlı fiş kapanırken, kartın TC'si ya da adı kaydedilirken, fatura kesilmeden hemen önce. Fatura, **kapanmış** bir fişten kesilir (alıcı fişin müşteri kartıdır); fatura anı tek başına yetmez, çünkü o zaman satış çoktan olmuştur.
- **Kartsız satış.** Kişi bilinmiyorsa bakılacak bir şey yoktur: tarama yapılmaz ve satış engellenmez. Tarama faturanın kesilip kesilmemesine bağlı değildir; yasak olan işlemin kendisidir (6415 md. 10) ve kimlik eşiği gibi bir **tutar alt sınırı yoktur**. Faturanın vergi tarafı ayrı bir konudur, bu belgenin kapsamı dışındadır.
- **Zorunluluğun sınırı.** Mevzuat her satışta tarama istediğini yazmaz: Uyum Yön. md. 32/A-2 yalnız "tedbir" der, yöntem ve sıklık vermez. Kart bağlı fişte sessiz otomatik tarama bir **ürün kararıdır**; satıcıya hiçbir iş yüklemez ve kuyumcuyu bilmeden yasak bir işlemden korur. Asgari kapsam avukata sorulur (7).
- **Eşleşme kuralı** yukarıda ([Eşleşme](#3-dondurma-listesi-taraması)): numara birebir, ad yalnız numarasız ve doğum tarihsiz 506 kayıtla.
- **Karar yetkisi.** Eşleşmeyi yalnız `TenantAdmin` inceler (ŞİB gizliliği, md. 29; adli suç, 5549 md. 14). Stok sorumlusuna açma seçeneği reddedildi.
- **Arka plan işi.** Günde bir kez (gece) liste yenilenir ve değişince açık ilişkisi olan müşteriler (cari bakiyesi sıfırdan farklı olanlar; sistemde emanet ve teslim edilmemiş iş kaydı yok) yeniden taranır — yapıldı; sıklık 12.10.2026'da 30 dakikadan güne indirildi (sahip kararı).
- **MASAK'a ulaşılamazsa** satış engellenmez: son kayıtlı listeyle devam edilir, satıcı bir şey görmez, olay kaydedilir ve sahibe bildirilir. Bu *avukata sorulacak nokta* (4-b).
- **Bildirim ayrımı.** Kimlik tespiti, liste taraması ve ŞİB üç ayrı şeydir. Kimlik: 370.000 TL ve üstü (bağlantılı işlemler toplanır) ya da şüphe. Liste taraması: tutar sınırı yok, yalnız bilinen kişide. ŞİB: yalnız şüphe olunca, tutar gözetmeksizin, bildirimi kuyumcu yapar. Eşiği aşan işlemin MASAK'a bildirimi diye bir yükümlülük yoktur.
- **Uygulama sırası.** 1) liste taraması (yapıldı), 2) kimlik tespiti (yapıldı), 3) kimlik kaydını gösterme — ibraz (md. 46: kayıtlar istenince gösterilebilmeli). **Eski 3. ve 4. fazlar iptal** (sahip kararı, 13.10.2026: "over engineering ve gereksiz şeyler istemiyorum"): ŞİB notu ekranı, 8 yıl sonra silme işi, şifreleme, görüntüleme kaydı ve denetim dışa aktarımı yapılmaz; gerekçeleri aşağıda 5, 6, 7 ve 9. bölümlerin başında. Kimlik tespiti ilk sürümde **satış fişinde ve cari tahsilat/ödemede** istenir; toptancıdan mal alışı (kanunun "işlem tutarı" tarifine girse de) sonraya kalır; başkası adına işlemde ikinci kişinin kimliği ve vekâletname (md. 14/2, 17) de sonraya kalır (sahip kararları, 12.10.2026). **KNSK şimdilik yapılmıyor** (sahip kararı, 12.10.2026): ilk sürümü sade tutmak için. KNSK için "makul tedbir" yükümlülüğü (Tebliğ 21 md. 4/1) yürürlükte; canlıya almadan önce yeniden ele alınır, tasarımı aşağıda ("4. KNSK") hazır durur. Liste ilk: cezası en ağır (6415 md. 15, hapis), 25.02.2025'ten beri yürürlükte, mevcut `NationalId` ile çalışır ve satıcıya yeni ekran gerektirmez.
- **İzlenecek.** Mart 2026'da hazırlanan 6415 değişikliği taslağı, BMGK kararlarına dayalı geçici dondurma yetkisini Hazine ve Maliye Bakanlığı'na vermeyi öneriyor (FATF 5. tur). 12.10.2026'da kanunlaştığına dair bir şey bulunamadı. Çıkarsa listenin yayım şekli değişebilir; liste kaynağı bu yüzden tek bir arayüzün arkasında tutulur.

Kalan tek konu **hukuki gözden geçirme** — avukata sorulacak yedi yorum:

1. Kuyumcu carisinin "sürekli iş ilişkisi" sayılmadığı.
2. Takas fişinde işlem tutarının iki taraftan büyüğü olarak alınması.
3. Aynı müşterinin her eşik üstü işleminde kimliğin aslının yeniden görülüp imzanın yeniden alınması. Kuyumcuda sürekli iş ilişkisi olmadığından yönetmelik metni her eşik üstü işlemi ayrı bir kimlik tespiti olarak okuyor; kayıtlı bilgiler yeniden yazılmaz, yalnız teyit edilir.
4. Yasaklı listesindeki gecikme: (a) Gazete ile MASAK sitesi arasındaki, bizim dışımızdaki sürenin kuyumcuya yüklenmemesi (6415 md. 15/1 "ihmal veya gecikme"); (b) MASAK'ın sitesine ulaşılamadığında satışa izin verilmesi ve eski yerel listeyle yapılan taramanın "devamlı izleme" için yeterli sayılması.
5. Uyum Yön. md. 32/A-2'deki *"müşterilerin ve işlemlerin devamlı olarak izlenmesi"*nin kapsamı: ilişkisi kapanmış (cari, emanet ve açık işi olmayan) eski müşterilerin liste değişince yeniden taranmasını zorunlu saymıyoruz; gerekçe 6415 md. 12/3 ve 13/1'in yalnız elde malvarlığı ya da alacak-borç bulunan kişiyi konu alması ve kuyumcuda sürekli iş ilişkisi bulunmamasıdır.
6. MASAK Genel Tebliği Sıra No: 34'ün (23.09.2026) kuyumcuya uygulanması. Tebliğ yükümlüyü Tedbirler Yön. md. 4'te sayılanlar olarak tanımlar (md. 3) ve kuyumcu md. 4/1-k'dadır; tebliğ kuyumcuyu ayrıca anmaz, bildirim için gün sayısı ve kanal yazmaz, yalnız *"ivedilikle"* der. Okuma: A bölümü eşleşmesinde işlem ertelenir ve MASAK'a derhal bildirilir; kanal (MASAK Online ŞİB mi, başka bir yol mu) ve "ivedilikle"nin pratikte ne kadar olduğu MASAK'a ya da avukata sorulur.
7. Dondurma listesi taramasının asgari kapsamı: kart bağlı fişte (ve kartın TC'si kaydedilirken, fatura öncesinde) otomatik tarama yeterli sayılır mı, yoksa kartsız satış da bir tedbir gerektirir mi. Ayrıca 5549 md. 4/1'in *yapılmaya teşebbüs edilen* işlemi kapsadığı ve listedeki kişiyle gerçek eşleşmede ŞİB'in (T-008-3.6, SK-35) bu yüzden gerektiği: kanunun resmî metni bu belgeyi yazarken PDF olarak okunamadı, ifade ikincil bir özetten alındı.

---

## Yaptırımlar

**5549 sayılı Kanun — idari para cezası, kuyumcu (FOBİM) grubu, 2026** (MASAK *Yaptırımlar* sayfası):

| İhlal | Her ihlal için |
|---|---|
| Müşterinin tanınması | 284.449 TL |
| Şüpheli işlem bildirimi | 474.079 TL |
| Yıllık üst limit (yükümlülük başına) | 37.927.145 TL |

- 5549 md. 14 — **adli:** ŞİB gizliliğinin ihlali, bilgi-belge vermeme, saklama ve ibraz ihlali → **1–3 yıl hapis** ve 5.000 güne kadar adli para cezası.
- 6415 md. 15 — dondurma kararının gereğini yerine getirmeme **6 ay–2 yıl**; dondurulan kişiye bilerek fon sağlama ya da finansal hizmet verme **1–3 yıl**; tüzel kişiye ayrıca 10.000–2.000.000 TL idari para cezası (kanundaki taban).
- 7262 md. 5/3 — kitle imha silahları kapsamındaki dondurma kararının gereğini yerine getirmeme **6 ay–2 yıl**.
- 5549 md. 19/A — Bakan'ın şüpheli işlemi **7 iş günü** askıya alma yetkisi; askıya alınan işlemi karara aykırı gerçekleştirene **işlem tutarı kadar**, en az **50.000 TL** idari para cezası (md. 19/A/3). MASAK Genel Tebliği Sıra No: 34 md. 5 bu maddeyi başta anar.
- KVKK md. 18 (kanundaki taban tutarlar; her yıl yeniden değerlenir):
  - aydınlatma 5.000–100.000 TL
  - veri güvenliği 15.000–1.000.000 TL
  - VERBİS 20.000–1.000.000 TL
  - md. 9/5 bildirimi 50.000–1.000.000 TL

---

## Kaynaklar

Hepsi 25.09.2026'da açılıp okundu; Resmî Gazete kaynakları 8.10.2026'da.

- [Resmî Gazete, 7 Ekim 2026, sayı 33393 — 11845 sayılı Cumhurbaşkanı Kararı ve ekindeki Tedbirler Yönetmeliği değişikliği](https://www.resmigazete.gov.tr/eskiler/2026/10/20261007-9.pdf) — eşik 370.000 TL, md. 16, 24, 24/A, 38/3
- [MASAK Genel Tebliği (Sıra No: 34)](https://www.resmigazete.gov.tr/eskiler/2026/09/20260923-2.htm) — RG 23.09.2026, sayı 33379; BM Güvenlik Konseyi listeleri

- [5549 sayılı Suç Gelirlerinin Aklanmasının Önlenmesi Hakkında Kanun](https://www.mevzuat.gov.tr/MevzuatMetin/1.5.5549.pdf)
- [Suç Gelirlerinin Aklanmasının ve Terörün Finansmanının Önlenmesine Dair Tedbirler Hakkında Yönetmelik](https://www.mevzuat.gov.tr/MevzuatMetin/21.5.200713012.pdf) (7.10.2026 değişikliği işlenmiş metin)
- [Yükümlülüklere Uyum Programı Hakkında Yönetmelik](https://mevzuat.gov.tr/File/GeneratePdf?mevzuatNo=12426&mevzuatTur=KurumVeKurulusYonetmeligi&mevzuatTertip=5) — md. 32/A
- [Uyum Yönetmeliği değişikliği, RG 25.12.2024 — md. 10 ve md. 13](https://www.alomaliye.com/2024/12/25/suc-gelirlerinin-aklanmasinin-ve-terorun-finansmaninin-onlenmesi-uyum-degisiklik-25-12-2024/)
- [6415 sayılı Terörizmin Finansmanının Önlenmesi Hakkında Kanun](https://www.mevzuat.gov.tr/MevzuatMetin/1.5.6415.pdf)
- [7262 sayılı Kitle İmha Silahlarının Yayılmasının Finansmanının Önlenmesine İlişkin Kanun](https://www.mevzuat.gov.tr/MevzuatMetin/1.5.7262.pdf)
- [MASAK — BKK ve Cumhurbaşkanı Kararı ile Malvarlıkları Dondurulanlar](https://masak.hmb.gov.tr/bkk-ile-malvarliklari-dondurulanlar)
- [MASAK — Malvarlığının Dondurulmasına İlişkin Uygulama Rehberi](https://www.mkk.com.tr/sites/default/files/2021-12/Ek-Malvarl%C4%B1%C4%9F%C4%B1n%C4%B1n%20Dondurulmas%C4%B1na%20%C4%B0li%C5%9Fkin%20Uygulama%20Rehberi.pdf)
- [MASAK — Kuyumcular Şüpheli İşlem Bildirim Rehberi 2.0](https://ms.hmb.gov.tr/uploads/sites/12/2025/06/SIB-REHBER-KUYUMCULAR-2.0-19936ffcf75ce5f9.pdf)
- [MASAK Genel Tebliği Sıra No: 31, RG 07.01.2026](https://www.alomaliye.com/2026/01/07/mali-suclari-arastirma-kurulu-genel-tebligi-sira-no-31/) — 5 No'lu Tebliğ değişikliği; imza istisnaları
- [MASAK — Uyum Taahhüt Formları](https://masak.hmb.gov.tr/uyum-taahhut-formlari)
- [MASAK — Kamusal Nüfuz Sahibi Kişilere Yönelik Uygulama Rehberi](https://ms.hmb.gov.tr/uploads/sites/12/2022/11/Kamusal-Nufuz-Sahibi-Kislere-Yonelik-Uygulama-Rehberi.pdf)
- [MASAK Genel Tebliği Sıra No: 13](https://masak.hmb.gov.tr/masak-genel-tebligi-sira-no-13/) — ŞİB süresi (Sıra No: 6'yı yürürlükten kaldırdı)
- [MASAK — Yükümlülükler](https://masak.hmb.gov.tr/yukumlulukler) · [Yaptırımlar](https://masak.hmb.gov.tr/yaptirimlar) · [SSS (43, 44)](https://masak.hmb.gov.tr/sikca-sorulan-sorular) · [MASAK Online](https://masak.hmb.gov.tr/emis-online)
- [İTO — Kuyumcular MASAK sunumu, 10.01.2025](https://ito.org.tr/documents/2025-to-kuyumcular.pdf)
- [6698 sayılı Kişisel Verilerin Korunması Kanunu](https://www.mevzuat.gov.tr/MevzuatMetin/1.5.6698.pdf) (7499 sayılı Kanun değişiklikleri işlenmiş)
- [KVKK — İlke Kararı 2026/347 (açık rıza ve aydınlatma ayrı)](https://www.kvkk.gov.tr/Icerik/8710/veri-sorumlulari-tarafindan-acik-riza-ve-aydinlatma-metinlerinin-ayri-ayri-duzenlenmesi-gerektigi-hakkinda-kisisel-verileri-koruma-kurulunun-18-02-2026-tarihli-ve-2026-347-sayili-ilke-kararina-iliskin-kamuoyu-duyurusu)
- [KVKK — Yurt Dışına Aktarım](https://www.kvkk.gov.tr/Icerik/2053/Yurtdisina-Aktarim)
- [KVKK — 2025/1572 sayılı Kararın uygulama esasları (VERBİS istisnası, 2025/2393)](https://www.kvkk.gov.tr/Icerik/8577/kisisel-verileri-koruma-kurulunun-04-09-2025-tarihli-ve-2025-1572-sayili-kararinin-uygulama-esaslarina-iliskin-kamuoyu-duyurusu)
- [KVKK — Biyometrik Verilerin İşlenmesi Rehberi](https://kvkk.gov.tr/SharedFolderServer/CMSFiles/bd06f5f4-e8cc-487e-abe1-d32dc18e2d7e.pdf)
