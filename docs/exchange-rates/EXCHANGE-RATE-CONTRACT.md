# ExchangeRates yazıcısına verilecek eşleme

`ExchangeRates` tablosunu dolduran SQL job bu dosyanın dışında. Uygulama tabloyu **sadece okuyor**, ve
`CurrencyCode` kolonundaki metni enum adıyla birebir eşliyor. Aşağıdaki liste sözleşmenin tamamı.

`datshop-currency.csv` (bu klasörde) `Kur.dbo.KurDatShop`'ta bulunan her `(category, source, symbol)`
üçlüsünün kataloğu — sağlayıcının ne yayınladığının tam listesi. Bu doküman o kataloğun bir alt
kümesini seçiyor ve her seçime neden onun seçildiğini yazıyor.

## Kaynak (source) satırı — sözleşmenin en kritik kuralı

Tek görünüm (`V_DatShopKur`), tek tablo (`KurDatShop`), ama içine **dört ayrı kaynak** akıyor,
`source` kolonuyla ayrılıyor. Aynı sembol adı birden fazla kaynakta tekrar edebiliyor — `ALTIN`,
`USDTRY`, `EURTRY`, `EURUSD` katalogda hem `eds` hem `galaxy2` altında var. Sembolle eşleyip kaynağı
belirtmeyen bir sorgu, "bu sembol için en yeni satır" dediği anda hangi kaynaktan geldiğini kontrol
edemez.

Ölçüm (2026-08-24, prod):

| `source` | `fallback` | 24s güncelleme (sembol başına) | en kötü boşluk |
| --- | --- | --- | --- |
| `galaxy2` | `0` | ~6.100 | 17 dk |
| `haremaltin-galaxy` | `NULL` | ~6.180 | 15 dk |
| `haremaltin-galaxy-iscilik` | `NULL` | ~6.180 | 15 dk (işçilik verisi, bu sözleşmenin kapsamı dışı) |
| `eds` | **`1`** | **50–930** (sembole göre) | **180 dk** |

`eds` sağlayıcının kendi etiketiyle `fallback = 1`. Ölçülen an itibarıyla `eds.ALTIN` 470 dakika
önce, `PLATIN`/`PALADYUM`/`XAGUSD` ise ~53 saat önce tikledi — `galaxy2` aynı anda 0 dakika. `eds`'in
`ALTIN`'i o anda 7042,38/7084,92 yazıyordu, `galaxy2` 7091,75/7143,26 — gramda ~49–58 TL fark.

**`eds` hiçbir satırda kaynak olarak kullanılmaz.** Aşağıdaki tablodaki her satır `source`'u
belirtiyor; yazıcının sorgusu o satır için **yalnızca o `source` değerine** bakar, "en yeni satır
hangi kaynaktan gelirse gelsin" mantığı hiçbir yerde kurulmaz. Katalogda `eds` altında `ALTIN`,
`USDTRY`, `EURTRY`, `PAREUR` gibi bizim de kullandığımız isimler var — kaynak filtrelenmezse bunlardan
biri sessizce `eds`'e kayabilir. Nitekim eski sözleşmenin `HAS_EUR ← PAREUR` eşlemesi tam bu hataya
düşüyordu: `PAREUR` katalogda yalnızca `eds` altında var, `galaxy2`'de hiç yok. Kaynak
belirtilmeden yazılsaydı `HAS_EUR` baştan beri yalnızca `eds`'ten gelecekti.

## Eşleme

`bid → BuyingPrice`, `ask → SellingPrice`. **Yazıcı değeri sağlayıcının yayınladığı gibi, bölmeden
yazar.** "İşlem" sütunundaki ÷1000'i uygulama okurken yapar (`FeedUnits.PerGram`, `SourceSymbol`'e
bakarak) — aşağıdaki "Kilo → gram istisnası" bölümüne bak.

| `CurrencyCode` | `source` | `SourceSymbol` (katalogdaki `symbol`) | İşlem | Birim |
| --- | --- | --- | --- | --- |
| `HAS_ALTIN` | `galaxy2` | `ALTIN` | — | TL / gram has |
| `HAS_USD` | `galaxy2` | `USDPURE` | — | USD / gram has |
| `HAS_EUR` | `haremaltin-galaxy` | `DS_EURPURE` | ÷1000 | EUR / gram has |
| `GRAM_ALTIN` | `galaxy2` | `KULCEALTIN` | — | TL / gram külçe (24 ayar) |
| `GRAM_USD` | `galaxy2` | `USDKG` | ÷1000 | USD / gram külçe |
| `GRAM_EUR` | `galaxy2` | `EURKG` | ÷1000 | EUR / gram külçe |
| `AYAR_22` | `galaxy2` | `AYAR22` | — | TL / gram, 22 ayar |
| `AYAR_14` | `galaxy2` | `AYAR14` | — | TL / gram, 14 ayar |
| `GUMUS_TL` | `galaxy2` | `GUMUSTRY` | — | TL / gram gümüş |
| `XAG_USD` | `galaxy2` | `GUMUSUSD` | ÷1000 | USD / gram gümüş |
| `USD_TRY` | `galaxy2` | `USDTRY` | — | — |
| `EUR_TRY` | `galaxy2` | `EURTRY` | — | — |
| `EUR_USD` | `galaxy2` | `EURUSD` | — | — |

**Mağazanın kendi has fiyatı yalnız stoku sayar.** `TenantFineRate` bugün için bir satır taşıyorsa kasadaki
ve varlıklardaki has değeri o rakamdan hesaplanır; satır silinince ya da gün dönünce yine beslemeye
dönülür. Fiş bu rakamı hiç okumaz: her zaman beslemeden, sepetin kur kilidindeki kopyadan mühürlenir. Fişte
elle girilen kur yalnız beslemenin sustuğu anda geçerlidir (`PureGoldRateSource`).

**Kur kilidi.** `POST /api/Valuations/rate-locks` o isteğin okuduğu kur kopyasını
`ExchangeRate:RateLockMinutes` (10) dakika bir kimlik altında saklar; kimliği taşıyan istekler o kopyadan
okur, fiş o kopyadan mühürlenir. Kilitler süreç belleğindedir. Ayrıntı:
`docs/pos/VALUABLES-AND-VALUATION.md` § 3c.

**Coinler artık bu tabloda yok.** Sarrafiye fiyatı kiracının kendi has çarpanı (`TenantCoinRate`) ×
`HAS_ALTIN` — bir sağlayıcı kotasyonuna hiç bakmıyor (bkz.
[VALUABLES-AND-VALUATION.md](../pos/VALUABLES-AND-VALUATION.md) § invariant 3). Eskiden buradaki
oniki satır (`CEYREK_ESKI/YENI`, `YARIM_ESKI/YENI`, `TAM_ESKI/YENI`, `ATA_ESKI/YENI`,
`GREMSE_ESKI/YENI`, `ATA5_ESKI/YENI`) `GoldCoin.RateSymbol`'e eşleniyordu; o kolon kalktı, ve
`CurrencyCode` enum'unda bu oniki üye tamamen silindi — kod artık böyle bir sembolü isteyemez bile.

**Sözleşme bu oniki kodu artık istemiyor — yazıcı onları yazmayı bırakmalı.** Bu doküman ne
yazılacağının tam listesidir, ve coinler artık listede değil. Geçiş sırasında yazıcı bunları yazmaya
devam etse bile uygulama tarafı zararsız: `RateStore` sorgusu `Enum.GetNames<CurrencyCode>()`'ten
kurulur (bkz. aşağıdaki "Aynı enum'un ikinci tablosu" bölümü), enum'da üyesi olmayan bir
`CurrencyCode` metni sorguya hiç girmez — elle bir filtre listesi tutmaya gerek yok. Stoktaki eski
satırları sahip kendisi temizler, script yok — 5.000 satırın altında kümeler halinde, daha büyüğü
tabloyu kilitliyor. Bkz. [VAULT-CASH-SYSTEM.md](../pos/VAULT-CASH-SYSTEM.md) § Deploying this model.

Bütün semboller `galaxy2` altında `datshop-currency.csv`'de birebir bu adlarla var — döviz çiftleri
`DOVIZ`, metaller `MADEN` kategorisinde (kategori sadece kataloglamak için, yazıcı okumaz — aşağıya
bak).

`XAG_EUR` bu tabloda yok — katalogda gümüşün euro karşılığı **hiçbir kaynakta, hiçbir ölçekte** kote
edilmiyor (eds/galaxy2/haremaltin-galaxy'nin hiçbirinde `*XAGEUR*`, `*GUMUSEUR*` gibi bir sembol yok).
Türetmek bir çapraz kur gerektirir ve türetilen hiçbir satır bu sözleşmede yazılmıyor (aşağıya bak).
`DisplayCurrency.EUR` ile gümüş seçildiğinde satıcı fiyatı elle yazar.

## Kilo → gram istisnası

"Hiçbir dönüşüm yazılmaz" kuralı mutlak değil: **ons dönüşümü yasak** (`XAUUSD`/`XAUEUR`/`XAGUSD`/
`DS_ALTIN_XAUUSD`/`DS_XAUEUR`/`DS_XAGUSD` — katalogda "Ons Fiyatı" diye açıkça etiketli olanlar dahil
— hiçbir satırda kullanılmaz), ama **kilo → gram (÷1000) tek istisna** — yukarıdaki tabloda `USDKG`,
`EURKG`, `GUMUSUSD`, `DS_EURPURE` için. Sebep: `galaxy2` bu dört enstrümanı yalnızca kilo ölçeğinde
yayınlıyor, gram karşılığı hiçbir sembolde yok. Yazmamak `HAS_EUR`, `GRAM_USD`, `GRAM_EUR`,
`XAG_USD`'yi tamamen boş bırakmak demek.

**÷1000'i uygulama yapar, yazıcı değil (2026-09-23).** Sözleşme bu bölmeyi önceden yazıcıdan
istiyordu; dev ve prod'da ölçüldü, yazıcı hiç bölmemiş — dört sembolün 24.08'den beri her satırı kilo
ölçeğinde (`DS_EURPURE` ~120.680, `GUMUSUSD` ~1.955). Bu yüzden tablo artık sağlayıcının yayınladığını
tutar ve bölme tek yerde, okurken yapılır: `Domain/ExchangeRates/FeedUnits.cs`. **Yazıcı bu dört sembolü
bölmeye başlarsa değer 1000 kat küçülür** — yazıcı tarafında bir değişiklik bu dosyayla birlikte
yapılmalı.

Her biri bağımsız bir çapraz kurla doğrulandı (2026-08-24, birden çok saatte örneklenmiş prod
verisi):

| Satır | Doğrulama | Sapma |
| --- | --- | --- |
| `USDKG÷1000 × USDTRY` | `KULCEALTIN` (külçe, TL) ile | ~0,015% |
| `EURKG÷1000 × EURTRY` | `USDKG÷1000 × USDTRY` (aynı külçe, USD→EUR çaprazı) ile | ~0,03% |
| `GUMUSUSD÷1000 × USDTRY` | `GUMUSTRY` (gümüş, TL) ile | ~0,003% |
| `DS_EURPURE÷1000 × EURTRY` | `USDPURE × USDTRY` (aynı has, USD→EUR çaprazı) ile | ~0,1% |

`USDKG`/`EURKG` **külçenin** (bar) dolar/euro fiyatı — has'ın değil. `USDPURE` zaten gram cinsinden ve
has'ın kendisi; `USDKG`'yi ÷1000 sonrası `HAS_USD`'ye yazmak, dokümanın hep uyardığı has/külçe
karışmasının aynısını dolar tarafında tekrarlar (gramda ~%0,5, has'ın altında). Bu yüzden `USDKG`/
`EURKG` `GRAM_USD`/`GRAM_EUR`'a gidiyor, `HAS_USD`/`HAS_EUR`'a değil.

`HAS_EUR` için `galaxy2`'de hiçbir aday yok (`PAREUR` yalnızca `eds`'te — yukarı bak). Tek güvenilir
aday `haremaltin-galaxy` kaynağındaki `DS_EURPURE`: `fallback` etiketi `NULL` (yani `eds` gibi
kendini yedek ilan etmiyor), kadansı `galaxy2`'den bile sık (24 saatte ~6.179 tik, en kötü boşluk 15
dk), ve has'ın USD fiyatından türetilen çapraz kurla ~%0,1 içinde tutuyor.

**Ölçek `DS_` önekine değil, sembole bağlı — genellemeyin.** `haremaltin-galaxy`'nin `DS_EURPURE`/
`DS_USDPURE`/`DS_GUMUSUSD` sembolleri kilo ölçeğinde (÷1000 gerekir), ama aynı kaynaktaki
`DS_HAUGTRY` (gümüş/TRY) **ölçeklenmemiş** — `galaxy2.GUMUSTRY` ile doğrudan aynı büyüklükte
(~101, %0,6 içinde). "`DS_` ile başlıyorsa ×1000'dir" varsayımı yanlış; her sembol kendi başına
bir üstteki tabloyla doğrulanmadan kullanılmaz.

## Değişmeyecek kurallar

**Has ile külçe ayrı enstrümandır.** `ALTIN` madenin kendisi, hurdanın referansı. `KULCEALTIN`
basılmış bir ürün; sağlayıcı onu `SARRAFIYE` kategorisinde, sarrafiyenin yanında yayınlıyor. Alışı
has'ın altında, satışı üstünde. Külçeyi `ALTIN`'dan fiyatlamak kuyumcuya gramda ~27 TL, iki yönde de
kaybettiriyordu. Aynı ayrım artık USD ve EUR'da da var — bir üstteki bölüme bak.

**Uygulama külçeyi artık bu sembollerden fiyatlamıyor (2026-09).** Gram altın (24 ayar) dahil her altın
ayarı ve gümüş külçe, dükkânın kendi alış/satış milyemi × canlı has kuruyla fiyatlanıyor (bkz.
[VALUABLES-AND-VALUATION.md](../pos/VALUABLES-AND-VALUATION.md) § invariant 2). `GRAM_ALTIN`,
`AYAR_22`, `AYAR_14` yazılmaya devam eder — başka ekranlar okuyor — ama bir kıymetin ya da fiyat
ekranı satırının fiyatına girmez.

**`AYAR22` ve `AYAR14` sağlayıcının bitmiş takı katmanıdır.** Sağlayıcı bu ayarları doğrudan kote
ediyor, çarpan uygulanmıyor — `KULCEALTIN` (24 ayar) ile aynı mantık, bir ve iki ayar aşağıda.
Uygulama hiçbirini fiyata katmaz: 22 ve 14 ayar da dükkânın kendi milyemiyle fiyatlanır, ve tezgâh
altını yalnız 24 ayarda gram olarak verir.
Katalogda `haremaltin-galaxy` altında `DS_14AYAR`/`DS_22AYAR` olarak da tekrarlanıyorlar — aynı
enstrümanın ikinci bir kaynağı; kod başına tek `(source, symbol)` çifti seçildiğinden ve `galaxy2`
zaten aynı ailenin (`ALTIN`, `KULCEALTIN`) kaynağı olduğundan o ikinci kaynak kullanılmaz.

**`category` okunmaz.** Aynı `ALTIN` bir yakalamada `MADEN`, diğerinde `GRAM ALTIN` geldi; bir
sarrafiye birinde `SARRAFIYE`, diğerinde `DOVIZ`. Kategori sağlayıcının sunumu ve değişiyor; sembol
kimliktir ve değişmiyor. `datshop-currency.csv`'deki `category` sütunu sadece kataloglama amaçlı,
yazıcının filtre kriteri değil.

**`0` gelen satır yazılmaz.** Sağlayıcı veri bulamadığı sembolü sıfırlıyor. Sıfır ucuz fiyat değildir:
tezgâha sıfır fiyatlı çeyrek düşürür ve bakmayan satıcı onu o fiyattan verir. `bid > 0 AND ask > 0`.

**`SourceSymbol` doldurulur.** Hangi sembolden geldiğini yazan tek kayıt bu — kaynak artık her
`CurrencyCode` için yukarıdaki tabloyla sabitlendiğinden (bir üstteki bölüm), `SourceSymbol` tek
başına köken belirsizliği yaratmaz; sadece adı taşır. `eds`'in tabloda satır üretmeye devam etmesi
sorun değil — hiçbir `CurrencyCode` onu okumadığı sürece.

**`Provider` yazılır ve değer sırası öncelik sırasıdır.** Birincil besleme `1`. Uygulama önce `1`'i
okur; kullanılamazsa bir sonrakine düşer. İkinci bir besleme eklenirse `2` yazar — enum üyesi bilerek
adsız (`Secondary`), çünkü ikinci beslemenin olup olmadığı kuruluma ait bir olgu. `2`'ye hiç
yazılmayan bir kurulumda uygulama o slotu hiç raporlamaz; boş göstermez. Sütun sayıyı saklıyor, adı
değil: üye adları koda ait, sayılar bu sözleşmeye.

**Fiyat değişmediyse yeni satır atılmayabilir**; mevcut en yeni satırın tarihleri tazelenir. Şart
değil, ama mevcut tempoda ayda ~155 bin satır birikiyor.

**Fiyat değiştiğinde her zaman yeni satır yazılır; mevcut satırın fiyatı yerinde güncellenmez.**
Uygulamanın gözcüsü (`RateFeedWatcher`) yeni `Id`'yi fiyat değişikliği sayar; yerinde güncellenen bir
fiyat TV'ye ancak 5 sn'lik yedekle, ~10 sn'de ulaşır.

## Adlandırma — migration'a bağlandı

> **Artık elle çalıştırılacak bir şey yok.** `20260825094500_NormalizeRenamedCurrencyCodes`
> aşağıdaki eşlemenin tamamını **her iki tabloda** uyguluyor ve arkasından eşleşmeyen kalıntıyı
> süpürüyor. Bu bölüm ne yaptığının kaydı olarak duruyor; aşağıdaki SQL blokları da migration'ın
> ürettiği ifadelerin okunabilir hâli, ayrıca koşturulacak adımlar değil.

Prod'daki `ExchangeRates` bu migration'dan önce hâlâ eski adlarla yazıyordu (`XAU_TRY`, `XAG_TRY`,
`USD_TRY`, `EUR_TRY` — 2026-08-24'te doğrulandı, sadece bu dört kod vardı). Aşağıdaki eşleme daha
önce plana girmişti ve bir deploy adımı olarak bekliyordu. `HAS_TRY` ve `XAG_TRY` de bu sözleşmenin
önceki bir taslağıydı — asla prod'a çıkmadılar, doğrudan aşağıdaki son adlara gidiliyor, ara adım
yok; taslak adlar eşlemeye girmiyor, süpürme onları siliyor.

| Prod'daki eski ad | Yeni ad |
| --- | --- |
| `XAU_TRY` | `HAS_ALTIN` |
| `XAU_USD` | `HAS_USD` |
| `XAU_EUR` | `HAS_EUR` |
| `XAG_TRY` | `GUMUS_TL` |
| — | `GRAM_ALTIN` |
| — | `AYAR_22` (bu sürümde yeni) |
| — | `AYAR_14` (bu sürümde yeni) |
| — | `GRAM_USD` (bu sürümde yeni) |
| — | `GRAM_EUR` (bu sürümde yeni) |
| — | `XAG_USD` (bu sürümde yeni — daha önce sözleşmede hiç yoktu) |
| `BESIBIRLIK_ESKI` | `ATA5_ESKI` |
| `BESIBIRLIK_YENI` | `ATA5_YENI` |

Kolon **adı** saklıyor, sayıyı değil. Yazıcı eski adı yazmaya devam ettiği sürece o satırlar
okunmayacak; altın bayatlar ve satıcı fiyatı elle yazar. Uygulama **çökmez** — tanımadığı kodları
SQL'de eleyip geçiyor (`RateStore`). Bu koruma yeni: öncesinde tek bir bilinmeyen kod bütün kur
okumasını 500'e düşürüyordu, altını değil gümüşü, doları, sarrafiyeyi de.

Migration'ın `ExchangeRates` üzerinde ürettiği ifadeler:

```sql
UPDATE dbo.ExchangeRates SET CurrencyCode = N'HAS_ALTIN' WHERE CurrencyCode = N'XAU_TRY';
UPDATE dbo.ExchangeRates SET CurrencyCode = N'HAS_USD'   WHERE CurrencyCode = N'XAU_USD';
UPDATE dbo.ExchangeRates SET CurrencyCode = N'HAS_EUR'   WHERE CurrencyCode = N'XAU_EUR';
UPDATE dbo.ExchangeRates SET CurrencyCode = N'GUMUS_TL'  WHERE CurrencyCode = N'XAG_TRY';
UPDATE dbo.ExchangeRates SET CurrencyCode = N'ATA5_ESKI' WHERE CurrencyCode = N'BESIBIRLIK_ESKI';
UPDATE dbo.ExchangeRates SET CurrencyCode = N'ATA5_YENI' WHERE CurrencyCode = N'BESIBIRLIK_YENI';
-- ve ardından: eşlemenin tutmadığı ne kaldıysa (taslak adlar) silinir
```

Geçmiş **çevriliyor, silinmiyor**: uygulama yalnızca tazelik penceresi içindeki satırlara bakıyor ama
anomali karşılaştırması pencere içindeki *geçmiş* satırlara dayanıyor, ve tabloyu boşaltmak her kuru
bir pencere boyunca temelsiz bırakır.

## `GoldCoin` artık `CurrencyCode`'dan bağımsız

`GoldCoin.RateSymbol` kalktı — coinler artık bir sağlayıcı kotasyonuna hiç bağlanmıyor (yukarıya
bak), yani `CurrencyCode` enum'unun ikinci bir tablosu kalmadı. `GoldCoinSeeder` her açılışta
`GoldCoins` tablosunu tümüyle okur ve senkronlar, ama artık `CurrencyCode` string'i eşlemez —
`GoldCoin.Code` (i18n anahtarı, `goldCoin.CEYREK_ESKI` gibi) `CurrencyCode` enum'undan tamamen ayrı
bir kimlik ve hiç değişmedi.

> **`CurrencyCode` üyesi yeniden adlandırmak hâlâ bir veri migration'ıdır.** Enum'u değiştiren commit,
> `NormalizeRenamedCurrencyCodes` şeklinde bir migration'ı da içermelidir — eşlemeyi ve donmuş
> `KnownNames` listesini o sürümün üyeleriyle güncelleyerek. Deploy notuna bırakılan bir SQL,
> unutulduğu gün her kuru bir pencere boyunca temelsiz bırakır.
