# Sepet kuru kilidi: fiş, fiyatın söylendiği kurdan ve piyasadan kapanır

**Tarih:** 2026-10-03 · **Durum:** onaylandı (2026-10-03) ·
**Dal:** `feat/sale-invoicing` · **Kaynak:** 2026-10-03 sohbeti, prod fişi `2026-00001` (Topaloğlu)

## Sorun

- **Fiyat bir andan, mühür başka bir andan.** Ürün okutulunca fiyat o anki has alıştan donuyor
  (`ScanProductQuery`), fiş ise "Tamamla" anındaki kurdan mühürleniyor (`CompleteSaleDocumentCommandHandler`).
  Arada kur oynarsa fişin "işlem kuru" kendi fiyatını üretmiyor ve kâr, birkaç saniyelik kur gürültüsünü
  kâr/zarar diye yazıyor. %0 kâr marjlı üründe kur bir tık yukarı gitmişse sahibe "zararına satış" onayı da
  soruluyor.
- **Mağaza kuru fişe karışıyor.** Mağaza günün has fiyatını girdiyse etiket yine canlı feed'den
  hesaplanıyor, ama fişin has sayımı ve zarar kontrolü mağaza kurundan yapılıyor. Fişin kârı o gün "kâr marjı +
  iki kur arasındaki fark" oluyor; ekranın gösterdiği etiket fiyatı sunucunun tabanının altında kalabiliyor.
  "Kalan gram olsun" denen borç da mağaza kurundan grama dönüyor.

## Prod'dan doğrulanan gerçekler

Yalnız okuma sorgularıyla, 2026-10-03:

- Fiş `2026-00001` (Topaloğlu, 24.09 13:08): ürün 14 ayar, 4,26 gr, işçilik 0,165, kâr marjı %0 → has
  **3,195**. Fiyat ₺21.233,14 = 3,195 × **6.645,74**; mühür kuru **6.647,03**. Nakit 21.233,14 ÷ 6.647,03 =
  3,194 → kâr **−0,001** (yuvarlanmamış −0,00062 has, ₺4,12).
- Fiyatı üreten tek iki haneli kur 6.645,74 (6.645,73 → ₺21.233,11; 6.645,75 → ₺21.233,17). O dakikanın kur
  geçmişi silinmiş (tablo ~1 hafta tutuluyor), bu yüzden bu kur fiyattan geriye hesaplandı.
- Has alış hafta içi 3–5 sn'de bir, 0,5–1,5 ₺ oynuyor (30.09 13:08–13:10 örneği).
- Mühür kuru feed'in **has alışı**: fiş `2026-00116` 6.574,47'den mühürlü; o an `HAS_ALTIN` alış 6.574,47,
  satış 6.595,69.
- 127 fişin tamamı feed'den mühürlü (`PureGoldRateSource = Feed`). `TenantFineRates` boş: hiçbir mağaza
  günün has fiyatını girmemiş. Bu değişiklik geçmiş hiçbir fişi etkilemiyor.

## Karar

**Fiş piyasadan kapanır.** Bir fişteki her şey tek kurdan çalışır: etiket fiyatı, zarar kontrolü, paranın has
karşılığı, kâr ve gram borç çevrimi. O kur feed'in has alışıdır (besleme sessizse kasanın yazdığı kur).
Mağaza kuru hiçbir fişe girmez.

**Mağaza kuru stok kurudur.** Kasadaki paranın ve varlıkların has değeri tek kurdan, mağaza kurundan sayılır
(Kasa, Varlıklarım, transferlerin has gösterimi). Bugün de böyle; değişmiyor. Gerekçe sahibin: fişte kâr/zarar
söz konusudur; sonrasında kasadaki 100.000 ₺'nin her dilimi ayrı bir fişin kuruyla has'a çevrilmez.

**Sepetin tek kuru vardır.** Sepet ilk kez fiyatlanırken sunucu o anki kur kopyasını kilitler. Sepetteki her
fiyat o kopyadan hesaplanır, fiş de o kopyadan mühürlenir.

**Kilit 10 dakika geçerlidir ve süresini sunucu tutar.** Süresi dolmuş kilitle hiçbir şey fiyatlanmaz ve fiş
tamamlanmaz. Fiyat sepette kendiliğinden değişmez.

**Fiyat korunabilir, kur korunamaz.** Süre dolunca satıcı kuru yeniler. Müşteriye söylediği tutarı tutabilir;
fiş yeni kurdan mühürlenir ve kâr gerçek kaymayı gösterir.

**Kur istemciden gelmez.** İstemci yalnız kilidin kimliğini taşır; rakamlar sunucunun kendi kopyasıdır.

**Tek sunucu varsayımı sürüyor.** Kilitler süreç belleğinde tutulur, eşleştirme kodları gibi
(`PriceScreenPairings`). Sunucu yeniden başlarsa açık kilitler kaybolur; kasa bunu "kur eskidi" olarak görür
ve satıcı kuru bir dokunuşla yeniler.

## Parçalar

### 1. Kur kilidi: `RateLocks` (Infrastructure) ve `IExchangeRateService`

- `RateLocks` (singleton): `ConcurrentDictionary<Guid, (RateSnapshot Kopya, DateTimeOffset Bitiş)>`,
  `TimeProvider` ile. `PriceScreenPairings` deseni; süresi dolanlar her açılışta süpürülür.
- `IExchangeRateService.OpenLockAsync()`: o isteğin okuduğu kur kopyasını (`RateSnapshot`) kilide bağlar,
  `RateLock(Id, ExpiresAt)` döner. Kopya değişmez olduğu için kilit yalnız bir kimlik ve bir referanstır.
- `IExchangeRateService.TryPin(Guid id)`: kapsamlı servisin o istekteki kopyasını kilitli kopyaya sabitler.
  Bilinmeyen ya da süresi dolmuş kimlikte `false`. Kopya bir kez okunduktan sonra çağrılırsa
  `InvalidOperationException` (`FineGramRates.Declare` kuralı: önce bildir, sonra oku).
- Süre: `ExchangeRateOptions.RateLockMinutes`, varsayılan 10 (1–60); başlangıçta doğrulanır.
- Kilit kiracı verisi taşımaz: kur herkese aynıdır, kimlik tahmin edilemez.
- Kilitli bir istek yeni kilit açamaz: açabilseydi aynı kopya yeni kimlikle süresiz tutulabilirdi.
- **Mühür kurunun yaşı toplanır.** Kilit, alındığı anda 20 dakikaya kadar eski olabilen bir okumayı
  (`MaxRateAgeMinutes`) 10 dakika daha tutar: besleme sustuğunda fiş en çok ~30 dakikalık kurdan
  mühürlenebilir. Mağaza saatlerinde ölçülen yazma boşluğu 2 dakikayı geçmiyor.
- **Aboneliği askıda olan mağaza kilit açamaz.** `POST rate-locks` yazma sayılır ve salt-okur erişimde 403
  döner; o mağaza zaten fiş tamamlayamıyordu, artık kasada fiyat da göremez. Kasa bu 403'ü "kur eskidi"
  saymaz.

### 2. Kilidi taşıyan istekler: `IRateLocked` ve `RateLockBehaviour`

- `IRateLocked { Guid? RateLockId }` isteğin üzerinde durur (`ITenantScoped` kuralı: handler'da değil).
- `RateLockBehaviour` doğrulamadan sonra, handler'dan önce çalışır. Kimlik doluysa `TryPin`; `false` ise
  `RateLockErrors.Expired` (`RateLock.Expired`, 409).
- Taşıyanlar: `ScanProductQuery`, `GetProductByIdQuery`, `ValueValuableQuery`, `GetPriceBoardQuery`,
  `GetCounterRateQuery` (hepsinde isteğe bağlı) ve `CompleteSaleDocumentCommand` (**zorunlu**
  `Guid RateLockId`).
- Handler'lar değişmez: kuru hepsi `IExchangeRateService` üzerinden okuyor, sabitlenen kopya dördüne birden
  ulaşır (has kurları, değerli standartları, ürün maliyet kurları, sabit maliyet çevrimleri).
- Kilit taşıyan hiçbir sorgu `ICacheableQuery` değildir; öyle kalmalı.
- `POST /api/Valuations/rate-locks` → `RateLockDto(Id, ExpiresAt, LifetimeSeconds)`, `AnyTenantRolePolicy`.

### 3. Fiş piyasadan mühürlenir: `Valuer`

- `Valuer` iki tablo verir. **Belge tablosu:** kur yalnız piyasadan (`FineGramRates`). **Stok tablosu:**
  mağazanın günün has fiyatı piyasanın üstünde (bugünkü bileşim). Çarpanlar ikisinde aynıdır.
- Belge tablosunu okuyanlar: `CompleteSaleDocumentCommandHandler`, `GetCounterRateQuery`.
- Stok tablosunu okuyanlar (değişmez): `GetAssetsQuery`, `VaultSummaryMapper`, `GetMyVaultsQuery`,
  `VaultTransferMapper`.
- `PureGoldRateSource.Shop` artık fişe yazılmaz; Kasa kartında kalır.
- `ProductPriceGuard` aynen kalır; etiket ile taban artık aynı kopyadan hesaplandığı için çelişki biter.
  Bunu varsayan yorumlar düzeltilir.
- **Sonucu:** besleme sessizken mağaza kuru fişi kurtarmaz. Altında kasa kur yazar (bugünkü yol). Gümüşte
  yazacak yer yok: gümüş fiş kârsız kalır, gümüş gram borcu reddedilir. Ölçülen kesinti mağaza saatlerinde
  2 dakikayı geçmiyor.

### 4. Kasa: sepetin kilidi (`SaleDraft`, `pos-screen`)

- Kilit sepetindir: `SaleDraft` kimliği ve yerel bitiş anını tutar, `reset()` siler.
- **Sepet boşken her fiyatlama eylemi yeni kilit açar; doluyken mevcut kilit kullanılır.** Eylem: bir ürün
  okutmak, bir tezgâh tepsisini açmak ya da bir satır diyaloğunu açmak. Tepsi ya da diyalog açıkken yinelenen
  fiyat istekleri o kilidi kullanır, yenisini açmaz. Tepsinin fiyat tahtası kilit yokken hiç sorulmaz: değerli
  satırları tepsideki karoya dokunuşla, tahtanın fiyatından girer.
- Kimlik şu çağrılara eklenir: `scanProduct`, `valueValuable`, `getPriceBoard`, `getCounterRate`,
  `completeSale`.
- Her satır eklendiği andaki mağaza fiyatını `labelPrice`'ta taşır. Ürün satırında bugün de dolu; değerli
  satırında (bugün `null`) ve ödeme satırında (`DraftTender`'a eklenir) mağazanın standart birim fiyatıyla
  doldurulur. Fiyatı `labelPrice`'a eşit olan satır "etiket fiyatında"dır. Fişin kendi parasındaki nakit etiket
  taşımaz (birim fiyatı sabit 1'dir). Alan komuta girmez.
- Kur okuması kilitliyken "Sepet kuru"nu ve kalan süreyi gösterir; yanında "Kuru yenile" durur.
- **Süre dolunca** (yerel sayaç ya da `RateLock.Expired`) Tamamla'nın yerinde "Kur eskidi · Kuru yenile"
  çıkar. Dokunuşla yeni kilit açılır ve satırların mağaza fiyatları yeniden okunur (ürün:
  `getProductById`; değerli: `valueValuable`).
  - Etiket fiyatındaki satırların toplamı değişmediyse doğrudan Tamamla'ya dönülür.
  - Değiştiyse iki seçenek, rakamlarıyla: **"Yeni fiyat ₺Y"** (o satırlar yeni fiyata çekilir) ve **"Eski
    fiyat ₺X kalsın"** (fiyatlar kalır, yalnız etiketler yenilenir).
  - Elle değiştirilmiş fiyata iki durumda da dokunulmaz.
  - İki taraflı sepette (takas) düğmelerdeki rakam, etiket fiyatındaki verilenler eksi alınanlardır; tek
    taraflı sepette bu, satırların toplamıdır.
  - Bir satırın fiyatı yeniden okunamazsa yenileme bütünüyle durur: sepet ve "Kur eskidi" durumu aynen
    kalır, uyarı satırın adını söyler. Yarım yenileme, o satırda sorulmadan "eski fiyat kalsın" olurdu.
- Süre dolunca kur okuması tutulan kurda kalır ve soluk gösterilir; canlı kura kendiliğinden dönmez.
- "Eski fiyat kalsın"da bugünkü fiyat kuralları aynen işler: maliyetin altındaysa sahibe zarar onayı
  sorulur, personel inme payının altında reddedilir.
- Yenileme saatle değil dokunuşla olur; açık kalmış sekme arka planda istek atmaz.
- İstemci bitişi `LifetimeSeconds`'tan kendi saatiyle kurar (5 sn pay); sunucu saatiyle kıyaslamaz.
- Besleme sessizken açılan kilit de sessizdir: kasa kuru yazar ve yeni kilide kadar o kur geçerli kalır.
- 375 px: süre dolumu ve iki seçenek alttaki sabit çubukta.

### 5. Hızlı satış (`quick-sale-dialog`)

- "Anlık fiyat" dokunuşu kilit açar ve fiyatı o kilitle ister; `completeSale` aynı kimliği taşır.
- Süre dolmuşsa dialog fiyatı yeniden ister; tutar değiştiyse satıcı görür.

### 6. Dokümanlar ve çeviriler

- `docs/pos/VALUABLES-AND-VALUATION.md`: mağaza kurunun iki kuralı (hiçbir şeyi fiyatlamaz; stoku sayar,
  fişi saymaz), counter-rate ve kilit.
- `docs/pos/POS-SALES-SYSTEM.md`, `docs/pos/VAULT-CASH-SYSTEM.md`,
  `docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md`: fişin kuru ve "mağaza kuru beslemeyi geçer" cümleleri.
- Değerleme Ayarları'ndaki has fiyatı açıklaması: "kasadaki has değerini sayar, fişi değil".
- `RateLock.Expired` (backend, 3 dil) ve kasadaki yeni metinler (frontend, 3 dil).
- API istemcisi yeniden üretilir.

## Kapsam dışı

- **Gün Sonu.** Ekran parayı has'a çevirmiyor (para ₺, malın has'ı kursuz, kâr fişlerin toplamı); mağaza
  kuruyla işi yok.
- **Mağaza kurunun gün gün saklanması.** Kur fişten çıktığı için geçmiş günün kuruna ihtiyaç kalmıyor.
- **Kilidin kalıcı saklanması ve çok sunucu.**
- **Geriye uyumluluk.** `RateLockId` zorunlu; kilitsiz fiş yok.
- **Ürün listesi ve ürün detayındaki fiyatlar.** Kilitsiz, canlı kalır.
- **Has alış yerine has satışın referans alınması.**

## Sınama

- **Backend:** `RateLocks` (açılış, süre dolumu, bilinmeyen kimlik); `ExchangeRateService` (sabitlenen
  kopyadan okuma, okumadan sonra sabitleme hatası); `RateLockBehaviour`; fiş: kilit sonrası feed oynasa da
  %0 marjlı satış **0,000** yazar ve zarar onayı sormaz; süresi dolmuş kilit `RateLock.Expired`; mağaza kuru
  girili günde fiş piyasadan mühürlenir, Kasa mağaza kurundan sayar; sabit maliyetli üründe kâr marja eşit.
- **Frontend:** sepet boşken yeni kilit, doluyken aynı kilit; yenilemede etiket fiyatındaki satır yeni
  fiyata gider, elle yazılan kalır; "eski fiyat kalsın" fiyatı tutar.
- **Tarayıcı, 375×667:** okut → tamamla → fişte kâr 0,000; kilit süresi kısaltılıp süre dolumu ve iki
  seçenek; hızlı satış.

## Uygulamada netleşenler (2026-10-04)

Plan uygulanırken incelemelerin ve tarayıcı denemesinin çıkardığı, yukarıdaki metinden farklı ya da ona ek
kararlar:

- **Etiketten satış kuruş altı farkla "zarar" sayılmaz (Görev B6).** Etiket, maliyetin kuruşa yuvarlanmış
  halidir; zarar kontrolü ise fiyatı yuvarlanmamış maliyetle kıyaslıyordu. %0 marjlı ürün etiketinden
  satılınca, etiket aşağı yuvarlandıysa sahibe ₺0,00'lık zarar onayı çıkıyor, personel reddediliyordu. Zarar
  çizgisi artık kuruşa yuvarlanarak kıyaslanır (`SalePolicy`), etiket de modülün tek yuvarlama kuralını
  kullanır (`ValuationMath.RoundMoney`). Bu daldan önce de vardı; "zarar onayı sormaz" vaadi onsuz tutmuyordu.
- **Fiyat, sepetin tuttuğu kilitten gelmediyse sepete girmez.** Okutma yoldayken sepet o kilidi bırakmış
  olabilir; satır bir kez daha, sepetin tuttuğu kilitten okunur (`SaleDraft.pricedOnHeldLock`).
- **Soru, hiçbir şey yazılmadan sorulur; cevaplanmayan soru tekrar sorulur.** Plan etiketleri sorudan önce
  yeniliyordu; soru geri çekilince (süre dolar, sepet değişir) eski fiyatlar kimse cevap vermeden yeni kurdan
  mühürlenirdi. Artık sepet cevaba kadar olduğu gibi kalır; cevapsız soru "eski fiyat kalsın" sayılmaz.
- **Yenileme sonucu yalnız okunduğu sepete yazılır.** Araya satır eklenir, silinir ya da kilit değişirse
  sepet sonucu reddeder ve satıcıya "Sepet değişti. Kuru yeniden yenile." denir. Sepet o arada boşaldıysa
  uyarı verilmez: yenilenecek bir şey kalmamıştır, boş sepet zaten ilk fiyatlamada yeni kilit alır. Yeni
  kilit yine bırakılır.
- **Fiyatlanamayan ürün sıfırdan önerilmez.** Sunucunun 0'ı "kur yok" demektir; yenilemede o satır fiyatını
  korur, etiketini yitirir. Hızlı satış ₺0,00'ı "anlık fiyat" diye göstermez.
- **Diyalog "Kur yok" demeden önce kilidi bekler; süresi dolmuş kilitte "Kur eskidi" der.**
- **Hızlı satış, biten bir açılışın cevabını atar.** Zarar onayı yalnız sorulduğu kilitte geçerlidir: onay
  verildiğinde o kilit artık canlı değilse (süresi dolmuş ya da yenilenmiş) soru kapanır. Fiyat elle
  yazılmışsa ya da önerilen fiyat yeni kilitte aynı kaldıysa satış onaysız yeniden gönderilir ve hâlâ zarar
  varsa sunucu yeni kurdaki rakamla tekrar sorar; önerilen fiyat değiştiyse hiçbir şey gönderilmez, satıcı
  yeni rakamı görür ve yeniden basar. Kasada da onay sorulduğu
  kura bağlıdır; orada soru kapanır ve fiş kendiliğinden gönderilmez, satıcı önce kuru yeniler.
- **Yenileme akışı kendi sınıfında** (`RateRenewalFlow`), kasa bileşeninin dışında ve testli.
- **Personelin tabanı, ekranda yazan etiketten hesaplanır.** Sunucu tabanı yuvarlanmamış etiketten
  hesaplıyordu, kasa ise ekrana bastığı etiketten; inme payı sıfırdan büyükken iki taban bir kuruş ayrı
  düşebiliyordu (etiket 12.467,114, pay %10: sunucuda ₺11.220,40, kasada ₺11.220,39) ve ekrandaki tabanı
  aynen yazan satıcı reddediliyordu. Artık ürünün etiketi sunucuda da kuruşa yuvarlanmış rakamdır
  (`PriceLines.ForProduct`, `ValuationMath.RoundMoney`); iki taraf aynı etiketi aynı yöne (aşağı) yuvarlar.
  Pay sıfırken taban, ekrandaki etiketin kendisidir.
- **Fiyatlanamayan ürün sepete ₺0,00 ile girmez; fiyatı satıcıya sorulur.** Besleme kesikken kilitte kur
  yoktur ve sunucu okutulan ürünün fiyatını 0 döner; ürün eskiden sepete ₺0,00 ile giriyordu ve o satır,
  sunucuda tabanı olmadığı için, tamamlanabiliyordu. Değerlilerdeki kural (`needsPrice`) artık ürün için
  de geçerli (`SaleDraft.enterPiece`): okutmanın öteki bütün kontrolleri (aynı ürün, durum, mağaza, fiş
  türü, sepetin tuttuğu kilit) yine önce işler; ardından ürünün fiyat diyaloğu boş kutuyla, etiketsiz ve
  önerisiz açılır ("Kur yok — fiyatı elle girin"). Kaydedilince satır yazılan fiyatla ve etiketsiz
  (`labelPrice: null`) eklenir; vazgeçilince hiçbir şey eklenmez, hiçbir şey söylenmez. Etiketi olmayan
  ürün satırına sıfır fiyat yazılamaz (en az ₺0,01); etiketli ürünü sahibin hediye etmesi (₺0,00) eskisi
  gibi serbesttir.
- **Sessiz kilit, kur okumasından yenilenebilir.** Besleme sessizken açılan kilit sessizdir ve besleme
  geri geldikten sonra da sessiz kalır (kopya değişmez); kasa on dakikaya kadar "Kur beslemesi yok" demeye
  devam ediyordu. Kilit tutulurken kur girme alanının üstünde de "Sepet kuru", kalan süre ve "Kuru yenile"
  görünür: tek dokunuş yeni kilit açar. Yenileme beslemeyi hâlâ sessiz bulursa yazılan kur yerinde kalır;
  kur bulursa yazılan kur silinir ve okuma o kuru gösterir. Süre dolunca sayaç gider; sepette satır varsa
  düğme de, kur varken olduğu gibi, yerini alt çubuktaki "Kur eskidi · Kuru yenile"ye bırakır (boş sepette
  düğme okumada kalır; aşağıdaki "Boş sepetin süresi dolmuş kilidi" maddesi).
- **Geri sayım yalnız kilit sayarken çalışır.** Kilit tutulmuyorken ya da süresi dolmuşken ekranda saniyelik
  zamanlayıcı yoktur; sayım, kilit alındığı andaki saatten başlar.
- **Kilidin yerel süresi, kilit isteğinin gönderildiği andan sayılır.** Cevabın geldiği andan sayılınca
  cevabın yolda geçirdiği süre 5 saniyelik paydan yeniyordu; gönderim anı her zaman güvenli taraftır.
- **Süre dolumu ekran okuyucuya bir kez söylenir.** "Tamamla"nın yerini "Kur eskidi" aldığında gizli bir
  durum satırı "Kur eskidi. Önce kuru yenile." der; geri sayım hiçbir canlı bölgede değildir.
- **Yenileme sorusundaki iki rakam, eski rakamın yönünde söylenir.** Rakamlar etiket fiyatındaki
  verilenler eksi alınanlardır ve çoğu zaman ikisi de büyüklüktür. Başa baş bir takasta net yön
  değiştirebilir (müşteri ₺10 ödeyecekken yeni kurda mağaza ₺15 öder); o zaman yeni rakam eksi yazılır
  ("Yeni fiyat −₺15,00"), çünkü iki çıplak rakam aynı ödemenin beş lira artmış hali gibi okunuyordu. Eski
  net sıfırsa yeni rakam büyüklüğüyle yazılır.
- **Boş sepetin süresi dolmuş kilidi kur okumasından yenilenir; saat hiçbir şey sormaz.** Kur okumasına her
  zaman sepetin tuttuğu kilit verilir, süresi dolmuş olsa da; okuma, alt çubuk yenilemeyi sunmadığı her
  durumda "Kuru yenile"yi kendisi sunar. Sepette satır varken süresi dolan kilitte alt çubuk "Kur eskidi ·
  Kuru yenile" der (`SaleDraft.rateStale`; okumaya da bu söylenir) ve okumadaki düğme gider. Boş sepette
  "Kur eskidi" çıkmaz, çünkü bayatlayacak satır yoktur; kasa eskiden bayat bir "Sepet kuru" ya da düğmesiz
  bir "Kur beslemesi yok" ile kalıyordu. Artık okuma tutulan kuru soluk göstermeye (kesintide uyarıyı ve kur
  girme alanını göstermeye) devam eder, kalan süre yazmaz ve yenileme düğmesini tutar. O dokunuş aynı
  yenilemedir: boş sepette yeni kilit açar, sepete hiçbir şey yazmaz. Kilit dolunca da sepet boşalınca da
  okumanın isteği yeniden anahtarlanmaz; saat yalnız ekran durumunu çevirir, istek atmaz.
- **Fiyat sorusu sırasını bekler ve sırasını tutar.** Okuyucu bir diyalog açıkken susar, ama yalnız kod
  kabul edilirken; kuyruktaki ya da yoldaki kod yine gelir. Bu yüzden okutulan ürün ancak kasada hiçbir
  diyalog (satır diyaloğu ya da sahibin zarar sorusu) açık değilken, sepetin o andaki haline göre ve yeni
  okutulmuş gibi değerlendirilir. Fiyatı sorulan okutma da diyaloğu kapanana kadar (kaydedilse de
  vazgeçilse de) bitmiş sayılmaz; okuyucunun kuyruğu arkadan gelenleri o zamana kadar bekletir. Eskiden
  fiyatsız bir ürünün arkasından okutulan ikinci ürün soru diyaloğunun yerini alıyor (ilk ürün hiçbir şey
  söylenmeden kayboluyordu) ya da diyaloğun arkasından sepete giriyordu.
- **Kasa sunucuya yalnız ekranda fiyat isteyen bir şey olduğunda sorar (2026-10-05).** Sahibi boş sepette
  "Havale"ye her basışta dört istek gördü; kilidin anlamı değişmedi, onu neyin istediği daraldı.
  - **Kilidi fiyat isteyen alır; ekranın açılması almaz.** § 4'teki "fiyatlama eylemi" daraldı: bir satır
    diyaloğu yalnız açıldığı şey fiyat istiyorsa kilit alır (`opensOnAQuote`). Fişin kendi parasındaki para
    (havale, kart, tezgâhtan alınan ya da üstü verilen lira) fiyat göstermez, kilit de almaz; boş sepette
    "Havale"ye her basış yeni bir kilit açıyor, iki fiyat tahtası ve kur okuması o kilitle yeniden
    okunuyordu. Açık diyalogda seçim fiyat isteyen bir şeye çevrilirse (lira → dolar) kilidi diyaloğun
    fiyat sorusu ister (`ValuableQuoteParams.lockNeeded`, her soru için bir kez): sepette satır varsa
    diyaloğa zaten sepetin kendi kilidi gösterilir ve bir şey istenmez; boş sepette, tutulan ne olursa
    olsun, yeni kilit açılır (`SaleDraft.lockForOpenLine`). "Boş sepette her fiyatlama eylemi yeni kilit
    açar" kuralı ve süresi dolmuş kurda her diyaloğun reddi ("Kur eskidi. Önce kuru yenile.") aynen
    duruyor.
  - **İçinde satır olan sepet, o sepet için alınmış bir kilit tutar.** İlk yazımda "yalnız liradan oluşan
    sepet kilidini fiş gönderilirken alır" denmişti; yanlıştı ve geri alındı. O halde gram borcun ekranda
    okunan karşılığı, ekran çizilirken okunmuş kilitsiz kurdan, fişe yazılanı ise "Tamamla"da açılan
    kilitten hesaplanıyordu; boş sepette bırakılmış süresi dolmuş bir kilit, lira havalesi sepete girer
    girmez "Kur eskidi" dedirtiyordu; bırakılmış canlı bir kilit de sepetin kilidi oluyordu. Kural:
    "Havale"ye basıp vazgeçmek hiçbir istek atmaz; kaydedilip sepetin ilk satırı olursa sepet, satır
    girerken yeni kilit alır (`SaleDraft.addTender` → `RateLockHolder.begin`), tutulan ne olursa olsun.
    Etiketi olan ilk satır sepetin kilidinden okunmuştur (karo, fiyat sorusu, okutulan ürün): bir şey
    değişmez. Fişin kendi parasındaki diyalog satırı her zaman yeni kilit alır. Etiketsiz öteki satır
    (parite karosu, kur yokken elle yazılan fiyat) kilidi zaten istemiş bir yerden gelir: canlı kilit
    kalır, canlı kilit yoksa yenisi alınır. Satır hemen girer, kilit arkadan gelir; o arada hiçbir şey
    fiyatlanmaz, sepet bayat sayılmaz ve "Tamamla" soluk bekler. `lockForSealing` artık kilit
    açmaz. Kilit açılamazsa sepet kilitsiz kalır ve kuru yenilenmesi gereken sepet gibi okunur
    (`rateStale`): alt çubuk "Kuru yenile" der, o dokunuş kilidi alana kadar hiçbir şey fiyatlanmaz ve
    fiş gönderilmez.
  - **Fiş ekrandaki kurla mühürlenir; değilse bekler.** "Tamamla", sepetin kilidi yoldayken ve bir istek
    daha, kur okuması rakamını sepetin tuttuğu kilitle okuyana kadar soluk kalır
    (`SaleDraft.sealsAtRateReadOn`; okuma hangi kilitle okuduğunu `PureGoldRate.rateReadOnChange` ile
    söyler). Okuma, yeni kilidin kuru sorulurken elindeki rakamı ekranda tutar (satır boşalmasın diye); o
    arada basılan "Tamamla" fişi ekrandakinden başka bir has kuruyla mühürlüyordu. Yenilemeden sonra,
    okuma yeni kilide geçene kadar da aynı. Bunun için cümle yazılmaz: bekleyiştir, satıcının düzelteceği
    bir şey değildir. Elinde rakam olmayan ve isteği hâlâ yolda olan okuma henüz hiçbir şey okumamıştır;
    kendisine verilen kilidi değil bunu söyler: önceki okuma hata verdikten sonra elle yazılmış kur o sırada
    hâlâ yürürlüktedir, sorulan kilidin ise kendi kuru olabilir. Takılı da kalmaz: açılamayan kilit alt
    çubuktaki yenilemeye bırakır, yoldaki istek ya cevapla ya hatayla biter, isteği hata veren okuma ise
    kur girme kutusunu gösterir; ekranda eski rakam kalmaz.
  - **Bırakılmış kilit hiçbir şeyi fiyatlamaz.** Boş sepet, sonucu olmamış bir fiyatlama eyleminin kilidini
    hâlâ tutuyor olabilir (açılıp kapatılmış tepsi, reddedilen ürün). Sonraki fiyatlama eylemi yeni kilit
    alır (`SaleDraft.lockForPricing` → `RateLockHolder.fresh`); yeni kilit açılamazsa sepet hiç kilit tutmaz.
    Eskiden, yenilemenin sepetin kendi kilidini tutması gibi, bırakılmış kilit de kalıyordu: açılış hata
    verir vermez yeniden canlı sayılıyor, yeni kilit istemiş tepsi ilk satırını onunla fiyatlıyordu. Hata
    genel bildirimle söylenir; tepsinin karoları fiyatsız kalır, kur okuması o anın kuruna döner, sonraki
    fiyatlama eylemi yeniden dener. Sepet bırakıldıktan sonra gelen bir açılış hatası hiçbir şeyi düşürmez:
    o sırada tutulan kilit sonraki sepetindir (`fresh` ve `begin`).
    Bırakılmış kilit satır diyaloğuna da gösterilmez. Boş sepette diyaloğa yalnız kendi istediği kilit
    gösterilir (`SaleDraft.lineLock`): fiyat isteyen bir şeyle açılırken (`lockForLine`) ya da fiyat sorusu
    istediğinde (`lockForOpenLine`). Eskiden tutulan ne ise o veriliyordu: dakikalar önce açılıp kapatılmış
    bir tepsinin kilidi üzerinde lirayla açılan "Havale" dolara çevrilince o kilidi canlı buluyor, kilit
    istemiyor ve satırı (etiketli olduğu için girerken kimse yeniden bakmadan) sepeti o kilitle
    başlatıyordu; sepetin ilk fiyatı on dakikaya kadar eski bir kurdan söyleniyordu. Kilit istememiş
    diyaloğa tutulandan hiçbir şey gösterilmez: ne başka bir eylemin yoldaki açılışı ne de süre dolumu;
    böylece kendisine gösterilmeyecek bir kilidi beklemez, ona "Kur eskidi" de demez. İstedikten sonra o
    açılıştaki her sonraki fiyat kilidini canlı bulur ve bir şey istemez. İstediği kilit yalnız açık olduğu
    sürece onundur: diyalog hangi yoldan kapanırsa kapansın ve sepet sıfırlanınca sepet bunu kendisi unutur
    (`SaleDraft.lineClosed`, `reset`). Kural böylece bir sonraki açılışın sepete haber vermesine bağlı
    kalmaz: sepete hiçbir şey söylenmeden ekrana getirilen diyaloğa da, kendi fiyat sorusu isteyene kadar,
    boş sepetin kilidi gösterilmez. Sepette satır varken diyaloğa sepetin kendi kilidi gösterilir; "kur
    yenilenmeli" de iki yoldan aynı söylenir: kilidin süresi dolmuştur ya da sepetin kendi kilidi
    açılamamıştır.
  - **Fiyat tahtası yalnız tepsisi açıkken okunur.** § 4 "tahta kilit yokken hiç sorulmaz" diyordu; tepsi
    kapalıyken de sorulmaz. Bir tarafın tahtası, o tarafın tepsisi açık ve ekrandayken (telefonda iki
    sepetin tepsisi sırayla görünür) ve sepetin canlı kilidi varken, kilit başına bir kez okunur
    (`boardQuestion`). Aynı kilitte kapatılıp yeniden açılan tepsi hiçbir şey sormaz: eldeki cevap o
    kilidindir ve kilitte değişmez. Tepsi kapalıyken alınan kilit (okutma, diyalog) hiçbir tahtayı
    okutmaz; eskiden her yeni kilit iki tahtayı da okutuyordu. Sepet başka kilide geçince eski cevap,
    tepsi kapalı olsa da, atılır: o kilidin fiyatı sepete girmez. Diyaloğun fiyat sorusu da aynı kurala
    bağlıdır: kilit başına soru başına bir istek. Aynı değerli üzerinde yeniden açılan diyalog ya da ikinci
    kez seçilen sikke hiçbir şey sormaz, rakamını hemen gösterir.
  - **Saat sunucuya hiçbir şey sormaz.** Açık tepsinin tahtası ve açık diyaloğun fiyatı 15 saniyede bir
    yeniden soruluyordu; kaldırıldı. Kilitte bir sorunun cevabı değişmez; yenilemenin yakalayabildiği tek
    şey sunucunun erken düşürdüğü kilitti (yeniden başlatma) ve onu, o kilidi taşıyan bir sonraki istek
    zaten bulur, kilidi süresi dolmuş sayar ve "Kur eskidi" der: okutma, fiyat sorusu, tahta, kur okuması,
    fiş. Yenileme eski kilidi hiç göndermez. Sürenin dolması istemcinin kendi sayacından bilinir. Cevabı
    *hata* yüzünden olmayan tahta ya da fiyat dokunuşla yeniden sorulur, zamanlayıcıyla değil: kendi
    yeniden dene düğmesi, tepsinin ya da diyaloğun bir sonraki açılışı, sorunun değişmesi (başka değerli,
    başka kilit). Global Constraints'teki "saat yalnız ekran durumunu çevirir, istek atmaz" artık
    istisnasız doğru: kasada çalışan tek zamanlayıcı geri sayımdır.
  - **Başarısız fiyat isteği "Kur yok" diye söylenmez.** İsteği hata veren fiyat sorusu kendi durumudur
    (`ValuableQuote.failed`): fiyat kutusunun altında "Fiyat alınamadı." ve yanında yeniden dene durur
    (`<app-load-error>`, tahtanınkiyle aynı); istek hatasını kendi üstlenir, ayrıca bildirim çıkmaz. "Kur
    yok — fiyatı elle girin" yalnız doğru olduğu yerde kalır: sunucu cevap verdi ve bu değerliyi kimse
    fiyatlamıyor. O cümle bir talimattır; uyan satıcı etiketsiz bir satır kaydeder ve yenileme o satıra hiç
    dokunmaz. Yenileme kalkmadan önce bu durum 15 saniyede kendiliğinden düzeliyordu. Fiyat kutusu iki
    durumda da yazılabilir.
    Açılamayan kilit de aynı biçimde söylenir: kilit yokken fiyat sorusu hiç gönderilmez, bu yüzden kopan
    bağlantı ilk satırla çoğu zaman fiyat isteğinde değil kilitte karşılaşır; o durum eskiden "Kur yok"
    okunuyordu. Yanındaki yeniden dene kilidi yeniden ister (`ValuableQuoteParams.lockNeeded`), kilit
    gelince fiyat sorulur; kilit açılışının hatasını, her açılış hatası gibi, genel bildirim söyler.
    Diyaloglar kendilerine gösterilen kilidi kasanın şablonunda bağlanmış üç değer olarak değil, sinyal
    olarak okur (`[lock]="draft.lineLock"`): değer, fiyat sorusunun kendi isteğine sepetin verdiği cevabın
    bir geçiş gerisinde kalıyordu ve o geçişte (fiyat isteniyor, kilit yok, yolda kilit yok) hata bildirimi
    çiziliyordu; bildirim çıkarken solarak kaybolur.
