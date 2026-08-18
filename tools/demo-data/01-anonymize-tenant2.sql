/* =============================================================================
   Tenant 2 — dokümantasyon ekran görüntüleri için kimlik temizliği + tarih dağıtımı
   -----------------------------------------------------------------------------
   Ne yapar:
     1. Kullanıcı adlarını, e-postalarını, kullanıcı adlarını, tenant ve mağaza
        adlarını Türkçe kurgu isimlerle değiştirir.
     2. Products.SoldByUserFullName snapshot'ını da değiştirir — rapor
        ekranlarındaki satıcı isimleri AspNetUsers'tan DEĞİL buradan geliyor.
     3. Ürünlerin bir kısmını başka kategorilere taşır. Categories tablosu GLOBAL
        (ITenantEntity değil), o yüzden kategori ADLARINA dokunulmaz — diğer
        tenantlar da aynı satırları kullanıyor.
     4. Satış ve stok giriş tarihlerini 2025-01-01 → bugün aralığına, mevsimsel
        ağırlıklarla yeniden dağıtır.

   Yedek almaz: bozulursa test DB prod'dan yeniden alınır (kullanıcının kararı).
   Onun yerine iki şeye güveniyoruz:

     - Tek transaction + sonda değişmez kontrolleri. Bir tanesi bile tutmazsa
       hiçbir değişiklik kalmaz.
     - Tam determinizm. Rastgelelik yalnızca Product.Id'den ve buradaki
       sabitlerden türetilir (HASHBYTES; NEWID() ve GETDATE() tabanlı dağıtım
       yok), ve hiçbir adım kendi çıktısını girdi olarak okumaz. Script'i ikinci
       kez çalıştırmak birebir aynı sonucu verir — yarıda kalırsa tekrar koş.

   Güvenlik: KuyumSmartTest dışında bir veritabanında çalışmayı reddeder. Prod
   aynı sunucuda ve bağlantı dizesinde tek kelime farkla duruyor.

   Çalıştırma — `-I` ve `-f 65001` zorunlu:

     sqlcmd -S <server> -d KuyumSmartTest -U <user> -P <pwd> -C -I -b -f 65001 \
            -i tools/demo-data/01-anonymize-tenant2.sql

     -I        QUOTED_IDENTIFIER ON. sqlcmd bunu varsayılan KAPALI açar ve
               Products üzerinde filtreli index'ler var; kapalıyken her UPDATE
               "Msg 1934 ... incorrect settings: 'QUOTED_IDENTIFIER'" ile düşer.
               Dosyanın içine SET yazmak çözmez: bu ayar batch ayrıştırılırken
               okunur, ve dosya tek batch (GO yok, DECLARE'ler sona kadar görünür
               kalsın diye).
     -f 65001  Dosya UTF-8; Türkçe karakterler bozulmasın.
     -b        Hata olursa sqlcmd sıfırdan farklı dönsün — yoksa başarısız koşu
               başarılı gibi görünür.
   ============================================================================= */

SET NOCOUNT ON;
SET XACT_ABORT ON;

/* --- Bariyer ------------------------------------------------------------- */
IF DB_NAME() <> N'KuyumSmartTest'
    THROW 50001, N'DURDURULDU: bu script yalnizca KuyumSmartTest uzerinde calisir.', 1;

DECLARE @TenantId int = 2;

IF NOT EXISTS (SELECT 1 FROM Tenants WHERE Id = @TenantId)
    THROW 50002, N'DURDURULDU: hedef tenant bulunamadi.', 1;

/* --- Parametreler -------------------------------------------------------- */
DECLARE @Now      datetimeoffset(7) = SYSDATETIMEOFFSET();
DECLARE @Today    date = CAST(@Now AS date);
/* Satislar bu tarihten itibaren. */
DECLARE @SalesFrom date = '2025-01-01';
/* Stok girisi satislardan once baslar — Ocak 2025'te satilan bir parca Ekim
   2024'te girmis olabilir. Raf suresi metrigi bunu gerektiriyor. */
DECLARE @StockFrom date = '2024-10-01';
/* Turkiye sabit +03:00. Sunucu UTC gunlerine kovaliyor; is saatleri (09-19)
   +03:00 ile ayni UTC gununde kaldigi icin takvim ve ritim grafikleri tutarli. */
DECLARE @Tz varchar(6) = '+03:00';
/* Yuzde kac urunun kategorisi degisecek. */
DECLARE @MoveShare int = 12;
/* Elde kalan en eski parca kac gundur bekliyor. "En uzun bekleyen urunler"
   listesinin ilk satiri tam olarak bu sayiyi gosterir. */
DECLARE @MaxStockAge int = 383;
/* Bugune kac satis dusecek. Sifir OLAMAZ: panelin "Bugun" secimi, "En cok satan
   kisi (Bugun)" ve "En cok satan kategori (Bugun)" kartlari ekran goruntusunun
   ta kendisi, ve bugun pazara denk gelirse (pazar agirligi 0.15) dagilim onlari
   bos birakiyor. */
DECLARE @TodaySales int = 6;
/* Bugunun satislari saticilar arasinda nasil bolunecek: en ustteki satici bir
   atlayarak (tek sirali) alir, gerisi asagi dogru sirayla. Duz dagitim herkesi
   BIR adette biraktigi icin "en cok satan kisi: 1 adet" cikiyordu — dogru sayi,
   ama ekranda bozuk veri gibi okunuyor. Yarisini bir kisiye vermek gercek bir
   gunun gorunumu: kidemli satici hem daha cok hem daha agir parca kapatir. */
DECLARE @TodayLeadEvery int = 2;
/* Grafikte kac satici gorunecek. Dokuz kisinin ucu neredeyse sifirda seyrediyordu:
   "Aylara gore satis - Satici kirilimi" yedi cizgiye cikinca okunmaz oluyor.
   Bunun altindaki saticilarin SATISLARI ust siradakilere devredilir; HESAPLAR
   silinmez, kullanici yonetimi ekrani oldugu gibi kalir. */
DECLARE @KeepSellers int = 4;

DECLARE @ProductCountBefore int = (SELECT COUNT(*) FROM Products WHERE TenantId = @TenantId);

PRINT CONCAT(N'Hedef: ', DB_NAME(), N' / tenant ', @TenantId,
             N' / urun ', @ProductCountBefore,
             N' / bugun ', CONVERT(varchar(10), @Today, 120));

BEGIN TRANSACTION;

/* =============================================================================
   1. ISIM HAVUZU
   -----------------------------------------------------------------------------
   Eski isimler bu dosyada hicbir yerde yazili degil — eslesme sirayla yapiliyor.
   Boylece scripti yazarken gercek isimleri repoya tasimis olmuyoruz.
   ============================================================================= */
DECLARE @Names TABLE (No int PRIMARY KEY, FirstName nvarchar(60), LastName nvarchar(60), Slug varchar(40));
INSERT INTO @Names (No, FirstName, LastName, Slug) VALUES
    ( 1, N'Serkan',  N'Doğan',     'serkan'),
    ( 2, N'Selin',   N'Karaca',    'selin'),
    ( 3, N'Barış',   N'Ergün',     'baris'),
    ( 4, N'Deniz',   N'Akın',      'deniz'),
    ( 5, N'Tolga',   N'Bilir',     'tolga'),
    ( 6, N'Pınar',   N'Yavuz',     'pinar'),
    ( 7, N'Onur',    N'Demirtaş',  'onur'),
    ( 8, N'Kerem',   N'Yalçın',    'kerem'),
    ( 9, N'Kaan',    N'Sarıoğlu',  'kaan'),
    (10, N'Emre',    N'Kılıç',     'emre'),
    (11, N'Ayça',    N'Toprak',    'ayca'),
    (12, N'Volkan',  N'Şahin',     'volkan'),
    (13, N'Ceren',   N'Aydın',     'ceren'),
    (14, N'Mert',    N'Özkan',     'mert'),
    (15, N'Gizem',   N'Ulusoy',    'gizem'),
    (16, N'Burak',   N'Tunç',      'burak'),
    (17, N'Sinem',   N'Korkmaz',   'sinem'),
    (18, N'Hakan',   N'Uçar',      'hakanu'),
    (19, N'Elif',    N'Başaran',   'elif'),
    (20, N'Uğur',    N'Kaplan',    'ugur'),
    (21, N'Nazlı',   N'Erdoğan',   'nazli'),
    (22, N'Tuna',    N'Güneş',     'tuna'),
    (23, N'Melis',   N'Arı',       'melis'),
    (24, N'Cem',     N'Balcı',     'cem'),
    (25, N'İrem',    N'Sezer',     'irem'),
    (26, N'Ozan',    N'Yıldırım',  'ozan'),
    (27, N'Beril',   N'Çetin',     'beril'),
    (28, N'Arda',    N'Polat',     'arda'),
    (29, N'Sude',    N'Kaya',      'sude'),
    (30, N'Efe',     N'Duman',     'efe');

/* Kuyumcunun adi. Ekranin ust seridinde ve magaza filtresinde gorunur. */
DECLARE @NewTenantName nvarchar(100) = N'KuyumSmart';
DECLARE @Domain varchar(60) = 'kuyumsmart.com';

/* --- Satici snapshot'lari -------------------------------------------------
   Anahtar (SoldByUserId, SoldByUserFullName) ciftinin kendisi: ayni kullanici
   id'si altinda iki farkli snapshot ismi var (kullanici bir kez yeniden
   adlandirilmis) ve ikisi de raporlarda ayri satici olarak gorunuyor. Sadece
   id'ye gore eslersek iki satici tek kisiye cokerdi.

   Siralama satis adedine gore — adet bu script'te degismedigi icin ikinci kosu
   ayni sirayi, dolayisiyla ayni isimleri uretir.                              */
DECLARE @SellerMap TABLE (
    UserId int NULL, OldName nvarchar(200), No int, NewName nvarchar(120),
    Sales int, IsPrimaryForUser bit
);

INSERT INTO @SellerMap (UserId, OldName, No, NewName, Sales, IsPrimaryForUser)
SELECT s.SoldByUserId, s.SoldByUserFullName, s.rn,
       CONCAT(n.FirstName, N' ', n.LastName), s.Sales,
       CASE WHEN s.rnInUser = 1 THEN 1 ELSE 0 END
FROM (
    SELECT SoldByUserId, SoldByUserFullName, COUNT(*) AS Sales,
           ROW_NUMBER() OVER (ORDER BY COUNT(*) DESC, SoldByUserId, SoldByUserFullName) AS rn,
           ROW_NUMBER() OVER (PARTITION BY SoldByUserId
                              ORDER BY COUNT(*) DESC, SoldByUserFullName) AS rnInUser
    FROM Products
    WHERE TenantId = @TenantId AND SoldByUserFullName IS NOT NULL AND SoldByUserFullName <> N''
    GROUP BY SoldByUserId, SoldByUserFullName
) s
LEFT JOIN @Names n ON n.No = s.rn;

IF EXISTS (SELECT 1 FROM @SellerMap WHERE NewName IS NULL)
    THROW 50003, N'DURDURULDU: isim havuzu satici sayisina yetmedi.', 1;

/* --- Kullanicilar ---------------------------------------------------------
   Satan bir kullanici, en cok sattigi snapshot ismini alir: hesap adi ile satis
   gecmisi ayni kisiyi gostersin. Hic satmamis olanlar havuzun kalanindan Id
   sirasiyla isim alir.                                                        */
DECLARE @UserMap TABLE (Id int PRIMARY KEY, FirstName nvarchar(60), LastName nvarchar(60), Slug varchar(40));

INSERT INTO @UserMap (Id, FirstName, LastName, Slug)
SELECT u.Id, n.FirstName, n.LastName, n.Slug
FROM AspNetUsers u
JOIN @SellerMap sm ON sm.UserId = u.Id AND sm.IsPrimaryForUser = 1
JOIN @Names n ON n.No = sm.No
WHERE u.TenantId = @TenantId;

INSERT INTO @UserMap (Id, FirstName, LastName, Slug)
SELECT x.Id, n.FirstName, n.LastName, n.Slug
FROM (
    SELECT u.Id, ROW_NUMBER() OVER (ORDER BY u.Id) AS rn
    FROM AspNetUsers u
    WHERE u.TenantId = @TenantId AND u.Id NOT IN (SELECT Id FROM @UserMap)
) x
JOIN (
    /* Satici haritasinda gecen HER No dislanir, sadece birincil olanlar degil:
       ayni kullanici id'si altindaki ikinci snapshot ismi de raporlarda ayri bir
       kisi olarak goruluyor, ve o ismi satmamis bir kullaniciya da verirsek
       ekranda iki farkli insan ayni adi tasir. */
    SELECT FirstName, LastName, Slug, ROW_NUMBER() OVER (ORDER BY No) AS rn
    FROM @Names
    WHERE No NOT IN (SELECT sm.No FROM @SellerMap sm)
) n ON n.rn = x.rn;

IF (SELECT COUNT(*) FROM @UserMap) <> (SELECT COUNT(*) FROM AspNetUsers WHERE TenantId = @TenantId)
    THROW 50004, N'DURDURULDU: her kullaniciya isim atanamadi.', 1;

/* =============================================================================
   2. KULLANICILAR — ad, soyad, e-posta, kullanici adi, telefon
   -----------------------------------------------------------------------------
   NormalizedEmail / NormalizedUserName da yazilir; yoksa giris calismaz.
   Sifreler DEGISMEZ.
   ============================================================================= */
UPDATE u
SET u.FirstName          = m.FirstName,
    u.LastName           = m.LastName,
    u.Email              = CONCAT(m.Slug, '@', @Domain),
    u.NormalizedEmail    = UPPER(CONCAT(m.Slug, '@', @Domain)),
    u.UserName           = CONCAT(m.Slug, '@', @Domain),
    u.NormalizedUserName = UPPER(CONCAT(m.Slug, '@', @Domain)),
    u.PhoneNumber        = NULL,
    /* Adres degisince eskisiyle denenen her giris bir basarisiz deneme sayilir
       ve hesabi kilitler. Yeni bir kimlikle basliyoruz, sayaci da sifirla. */
    u.LockoutEnd         = NULL,
    u.AccessFailedCount  = 0
FROM AspNetUsers u
JOIN @UserMap m ON m.Id = u.Id
WHERE u.TenantId = @TenantId;

PRINT CONCAT(N'Kullanici guncellendi: ', @@ROWCOUNT);

/* =============================================================================
   3. SATICI SNAPSHOT'LARI — raporlardaki isimlerin asil kaynagi
   ============================================================================= */
UPDATE p
SET p.SoldByUserFullName = sm.NewName
FROM Products p
JOIN @SellerMap sm
  ON sm.OldName = p.SoldByUserFullName
 AND (sm.UserId = p.SoldByUserId OR (sm.UserId IS NULL AND p.SoldByUserId IS NULL))
WHERE p.TenantId = @TenantId;

PRINT CONCAT(N'Satici snapshot guncellendi: ', @@ROWCOUNT);

/* =============================================================================
   3b. SATICI SAYISINI SINIRLA
   -----------------------------------------------------------------------------
   Elenen saticilarin satislari ust siradakilere dagitilir. Dagitim duz degil,
   siraya gore agirlikli (4/3/2/1 kova): esit bolmek dort cizgiyi ust uste
   bindirir, agirlikli bolmek net bir birinci ve gerisinde bir merdiven birakir.

   Anahtar KULLANICI degil ISIM: ayni kullanici id'si altinda iki farkli satici
   adi var (biri bir kez yeniden adlandirilmis) ve grafik isme gore grupluyor.
   Kullaniciya gore filtreleseydik ekranda ayni hesabin iki kisisi kalirdi.
   ============================================================================= */
CREATE TABLE #Sellers (rn int PRIMARY KEY, UserId int, NewName nvarchar(120), Buckets int);

INSERT INTO #Sellers (rn, UserId, NewName, Buckets)
SELECT TOP (@KeepSellers)
       ROW_NUMBER() OVER (ORDER BY sm.Sales DESC, sm.No),
       sm.UserId, sm.NewName,
       CASE ROW_NUMBER() OVER (ORDER BY sm.Sales DESC, sm.No)
            WHEN 1 THEN 4 WHEN 2 THEN 3 WHEN 3 THEN 2 ELSE 1 END
FROM @SellerMap sm
WHERE sm.IsPrimaryForUser = 1 AND sm.UserId IS NOT NULL
ORDER BY sm.Sales DESC, sm.No;

DECLARE @SellerCount int = (SELECT COUNT(*) FROM #Sellers);
IF @SellerCount = 0 THROW 50020, N'DURDURULDU: satici havuzu bos.', 1;

/* Kova -> sira eslemesi. rn=1 dort kova alir, rn=4 bir kova. */
CREATE TABLE #SellerBucket (b int PRIMARY KEY, rn int);
;WITH n AS (SELECT TOP 64 ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects)
INSERT INTO #SellerBucket (b, rn)
SELECT ROW_NUMBER() OVER (ORDER BY s.rn, n.i), s.rn
FROM #Sellers s JOIN n ON n.i <= s.Buckets;

DECLARE @BucketCount int = (SELECT COUNT(*) FROM #SellerBucket);

UPDATE p
SET p.SoldByUserId       = s.UserId,
    p.SoldByUserFullName = s.NewName
FROM Products p
JOIN #SellerBucket b
  ON b.b = (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|sl'))) & 0x7FFFFFFF)
          % @BucketCount + 1
JOIN #Sellers s ON s.rn = b.rn
WHERE p.TenantId = @TenantId
  AND p.SoldAt IS NOT NULL
  AND (p.SoldByUserFullName IS NULL
       OR p.SoldByUserFullName NOT IN (SELECT NewName FROM #Sellers));

PRINT CONCAT(N'Satisi devredilen urun: ', @@ROWCOUNT,
             N' (kalan satici: ', @SellerCount, N')');

/* =============================================================================
   4. TENANT VE MAGAZA ADLARI
   ============================================================================= */
UPDATE Tenants
SET Name = @NewTenantName,
    ContactEmail = CASE WHEN ContactEmail IS NULL THEN NULL ELSE CONCAT('info@', @Domain) END,
    ContactPhone = NULL,
    /* Bugun bos, ama restore sonrasi dolu gelebilir ve serbest metin — icinde
       gercek unvan, adres, telefon ne olsa cikabilir. */
    Description = NULL,
    LogoImageKey = NULL
WHERE Id = @TenantId;

DECLARE @StoreNames TABLE (rn int PRIMARY KEY, Name nvarchar(100));
INSERT INTO @StoreNames (rn, Name) VALUES
    (1, N'Merkez'),        (2, N'Çarşı Şubesi'),  (3, N'Online Satış'),
    (4, N'Sahil Şubesi'),  (5, N'AVM Şubesi'),    (6, N'Kapalıçarşı'),
    (7, N'Bulvar Şubesi'), (8, N'Atölye'),        (9, N'Depo'),
    (10, N'İkinci Şube');

DECLARE @StoreCount int = (SELECT COUNT(*) FROM Stores WHERE TenantId = @TenantId);

/* Havuz yetmezse JOIN fazla magazayi sessizce atlar ve gercek adi ekranda
   birakirdi — sizinti tam olarak boyle olur. Once patlat. */
IF @StoreCount > (SELECT COUNT(*) FROM @StoreNames)
    THROW 50006, N'DURDURULDU: magaza adi havuzu magaza sayisina yetmedi.', 1;

UPDATE s
SET s.Name = sn.Name,
    s.Description = NULL
FROM Stores s
JOIN (SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) AS rn
      FROM Stores WHERE TenantId = @TenantId) x ON x.Id = s.Id
JOIN @StoreNames sn ON sn.rn = x.rn
WHERE s.TenantId = @TenantId;

IF @@ROWCOUNT <> @StoreCount
    THROW 50007, N'DURDURULDU: her magazaya yeni ad verilemedi.', 1;

PRINT CONCAT(N'Magaza guncellendi: ', @StoreCount);

/* =============================================================================
   5. KATEGORI YENIDEN DAGITIMI
   -----------------------------------------------------------------------------
   Hedef kategori, tenant'in kullandigi kategoriler arasindan Id sirasina gore
   hash ile secilir — mevcut dagilima BAKMAZ. Bakmasi cazipti ("bosaltip
   seyreklere ver") ama o script'i kendi ciktisini okur hale getirirdi: ikinci
   kosu farkli bir sonuc verirdi. Duzgun dagilim zaten kendiliginden geliyor,
   cunku dolu kategoriden orantili olarak cok urun cikip herkese esit donuyor:
   1200'luk kategori ~144 verip ~%10'unu geri alir, 1'lik kategori hic vermeden
   ayni payi alir.
   ============================================================================= */
DECLARE @Cats TABLE (rn int PRIMARY KEY, CategoryId int);
INSERT INTO @Cats (rn, CategoryId)
SELECT ROW_NUMBER() OVER (ORDER BY CategoryId), CategoryId
FROM (SELECT DISTINCT CategoryId FROM Products WHERE TenantId = @TenantId) c;

DECLARE @CatCount int = (SELECT COUNT(*) FROM @Cats);

;WITH Picked AS (
    SELECT p.Id,
           (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|cat'))) & 0x7FFFFFFF) AS h
    FROM Products p WHERE p.TenantId = @TenantId
)
UPDATE p
SET p.CategoryId = t.CategoryId
FROM Products p
JOIN Picked k ON k.Id = p.Id
JOIN @Cats t ON t.rn = (k.h / 97) % @CatCount + 1
WHERE p.TenantId = @TenantId
  AND k.h % 100 < @MoveShare;

PRINT CONCAT(N'Kategori atamasi yenilenen urun: ', @@ROWCOUNT);

/* =============================================================================
   6. ÜRÜN ADLARI
   -----------------------------------------------------------------------------
   Gercek dukkanın kendi girdigi adlar kimlik tasiyor — sadece ne olduklari degil,
   NASIL yazildiklari da ("KABURGA KELEPÇE" hepsi buyuk, "14k sıfır yüzük
   zikzaklı" serbest yazim). Bir ekran goruntusunde bu, isim listesi kadar
   tanitici.

   Yerine ayar + metal + model + kategori'den kurulu duzenli bir ad uretiliyor.
   Kategori adi Categories'ten geldigi icin urun ile kategorisi hep tutarli.
   ============================================================================= */
DECLARE @Models TABLE (rn int PRIMARY KEY, W nvarchar(40));
INSERT INTO @Models (rn, W) VALUES
    ( 1, N'Halka'),   ( 2, N'Burgu'),   ( 3, N'Zincir'),  ( 4, N'Tektaş'),
    ( 5, N'Fantezi'), ( 6, N'Klasik'),  ( 7, N'Örgü'),    ( 8, N'Dorika'),
    ( 9, N'Kalp'),    (10, N'Yıldız'),  (11, N'Çiçek'),   (12, N'Düğüm'),
    (13, N'Vida'),    (14, N'Küre'),    (15, N'Şerit'),   (16, N'Gurmet'),
    (17, N'Bombeli'), (18, N'Taşlı'),   (19, N'Sade'),    (20, N'Örme');

DECLARE @ModelCount int = (SELECT COUNT(*) FROM @Models);

UPDATE p
SET p.ProductName = LTRIM(CONCAT(
        /* Ayar 800'un altindaysa karat (altin), degilse binde (gumus). MetalType
           yerine bunu okuyoruz: FixedCost modundaki urunlerde metal bos olabilir
           ama ayar dolu kalabiliyor, tersi de gecerli. */
        CASE WHEN p.Purity IS NULL THEN N''
             WHEN p.Purity < 800  THEN CONCAT(CAST(p.Purity AS nvarchar(8)), N' Ayar Altın ')
             ELSE                      CONCAT(CAST(p.Purity AS nvarchar(8)), N' Ayar Gümüş ')
        END,
        m.W, N' ', c.Name))
FROM Products p
JOIN Categories c ON c.Id = p.CategoryId
JOIN @Models m ON m.rn = (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|nm')))
                          & 0x7FFFFFFF) % @ModelCount + 1
WHERE p.TenantId = @TenantId;

PRINT CONCAT(N'Urun adi yenilenen: ', @@ROWCOUNT);

/* =============================================================================
   7. STOK / SATIŞ DENGESİ — yeterlilik tablosunun her satırı "Fazla" demesin
   -----------------------------------------------------------------------------
   Yeterlilik = aktif stok ÷ (son 90 gunun satisi ÷ 3). Satislari 20 aya yayinca
   90 gunluk dilime dusen pay kucultu, stok ise oldugu gibi kaldi: her kategori
   6 ayin uzerine cikti ve tablo tek kelime tekrar eder oldu.

   Iki kaldirac var ve ikisi de burada kullaniliyor:

     a) Kategori basina "son 90 gunde kac satis olacak" hedefi (asagida 8c bunu
        uyguluyor: her kategorinin satislarindan tam olarak o kadari son 90 gune
        yerlesiyor, gerisi daha eskiye).
     b) Aktif stok sayisi — hedefe gore fazlasi Satildi'ya cevriliyor.

   Satir SILINMIYOR, eklenmiyor: yalnizca State'i 1 (Aktif) olan bir urun 4
   (Satildi) oluyor. InventoryStocks urune FK ile bagli degil (o tablo sayim
   ozeti tutuyor, urun satiri degil), bu yuzden baska bir yeri kirmiyor.

   Hedef kapsama kategori BUYUKLUGUNE gore veriliyor, adina gore degil: en buyuk
   hat en fazla stok tutar, en kucuk hat once tukenir. Restore sonrasi kategoriler
   degisse de kural ayni sekilde isler.
   ============================================================================= */
/* Buyukten kucuge kategori sirasina karsilik hedef yeterlilik (ay). Esikler
   stock-coverage.ts'te: 1.5 ayin altı Kritik, 6 ayin ustu Fazla. Liste bilerek
   ucunu de doldurup ortayi agirlikli birakiyor — ekranda uc durumun da gorunmesi
   gerekiyor, ama gercek bir dukkanin cogu hattı ortada olur.

   Son iki deger kucuk hatlar icin: 7 satislik bir kategoride tavan yuvarlamasi
   bir parcaya kadar cikabildigi icin 1.0 hedefi 1.5 esigine yapisiyordu. */
DECLARE @Cov TABLE (rn int PRIMARY KEY, C decimal(5,2));
INSERT INTO @Cov (rn, C) VALUES
    (1, 11.0), (2, 8.5), (3, 6.8), (4, 5.4), (5, 4.5),
    (6,  3.6), (7, 2.8), (8, 2.2), (9, 1.2), (10, 0.8);

DECLARE @CovCount int = (SELECT COUNT(*) FROM @Cov);
/* Kategorinin toplam urununun ne kadari son 90 gune dusecek. 90/593 gun ~ %15
   duz dagilim; %11.5 biraz altinda kaliyor cunku eski aylar da dolu olmali. */
DECLARE @RecentShare decimal(5,3) = 0.115;

CREATE TABLE #CatTarget (
    CategoryId   int PRIMARY KEY,
    Total        int,
    ActiveNow    int,
    TargetCover  decimal(5,2),
    TargetRecent int,
    TargetActive int,
    ToConvert    int
);

INSERT INTO #CatTarget (CategoryId, Total, ActiveNow, TargetCover, TargetRecent, TargetActive, ToConvert)
SELECT b.CategoryId, b.Total, b.ActiveNow, v.C, b.Recent,
       /* Hedef stok = kapsama x aylik hiz. Mevcut aktif stogu asamaz: bu script
          urun uretmiyor, sadece satiyor. */
       CASE WHEN b.WantActive > b.ActiveNow THEN b.ActiveNow ELSE b.WantActive END,
       CASE WHEN b.WantActive > b.ActiveNow THEN 0 ELSE b.ActiveNow - b.WantActive END
FROM (
    SELECT a.CategoryId, a.Total, a.ActiveNow, a.rn, a.Recent,
           CAST(CEILING(v0.C * a.Recent / 3.0) AS int) AS WantActive
    FROM (
        SELECT CategoryId, Total, ActiveNow, rn,
               CASE WHEN CAST(CEILING(Total * @RecentShare) AS int) < 1
                    THEN 1 ELSE CAST(CEILING(Total * @RecentShare) AS int) END AS Recent
        FROM (
            SELECT CategoryId,
                   COUNT(*) AS Total,
                   SUM(CASE WHEN State = 1 THEN 1 ELSE 0 END) AS ActiveNow,
                   ROW_NUMBER() OVER (ORDER BY COUNT(*) DESC, CategoryId) AS rn
            FROM Products
            WHERE TenantId = @TenantId AND IsDeleted = 0
            GROUP BY CategoryId
        ) g
    ) a
    JOIN @Cov v0 ON v0.rn = (a.rn - 1) % @CovCount + 1
) b
JOIN @Cov v ON v.rn = (b.rn - 1) % @CovCount + 1;

/* Satici havuzu 3b'de kuruldu; cevrilen urunler de oradan satici alir. */

/* Fiyat, mevcut satislarin gram basi ortalamasindan turetiliyor — cevrilen urun
   fiyatsiz kalirsa urun ekraninda bos bir satis fiyati gorunur. */
DECLARE @PricePerGram decimal(18,4) = (
    SELECT AVG(SoldPrice / NULLIF(NetWeight, 0))
    FROM Products
    WHERE TenantId = @TenantId AND SoldPrice > 0 AND NetWeight > 0);

DECLARE @Currency nvarchar(10) = (
    SELECT TOP 1 SoldCurrencyCode FROM Products
    WHERE TenantId = @TenantId AND SoldCurrencyCode IS NOT NULL
    GROUP BY SoldCurrencyCode ORDER BY COUNT(*) DESC);

;WITH pick AS (
    SELECT p.Id, p.CategoryId, p.NetWeight,
           (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|cv'))) & 0x7FFFFFFF) AS h,
           ROW_NUMBER() OVER (
               PARTITION BY p.CategoryId
               ORDER BY (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|cv'))) & 0x7FFFFFFF),
                        p.Id) AS rn
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.State = 1 AND p.IsDeleted = 0
)
UPDATE p
SET p.State              = 4,
    /* Tarih bolumu bunun uzerine yazacak; simdilik "satildi" isareti olarak
       duruyor, cunku 8c satirlari SoldAt'in dolu olmasina gore ayiriyor. */
    p.SoldAt             = @Now,
    p.SoldByUserId       = s.UserId,
    p.SoldByUserFullName = s.NewName,
    p.SoldCurrencyCode   = ISNULL(p.SoldCurrencyCode, @Currency),
    p.SoldPrice          = CASE WHEN @PricePerGram IS NULL OR k.NetWeight IS NULL THEN p.SoldPrice
                                ELSE ROUND(k.NetWeight * @PricePerGram, 0) END
FROM Products p
JOIN pick k         ON k.Id = p.Id
JOIN #CatTarget t   ON t.CategoryId = k.CategoryId
JOIN #SellerBucket bk ON bk.b = (k.h / 31) % @BucketCount + 1
JOIN #Sellers s     ON s.rn = bk.rn
WHERE k.rn <= t.ToConvert;

PRINT CONCAT(N'Aktif -> Satildi cevrilen urun: ', @@ROWCOUNT);

/* =============================================================================
   8. TARİHLER
   ============================================================================= */

/* --- 8a. Gunluk agirlik tablosu ------------------------------------------
   Aylik mevsimsellik x haftanin gunu. Kuyumcuda dugun sezonu agir, ocak-subat
   hafif; cumartesi yogun, pazar neredeyse kapali. 2026 hafif yukari trendli ki
   "onceki yila gore" rozetleri bos kalmasin.                                  */
DECLARE @MonthW TABLE (Y int, M int, W float, PRIMARY KEY (Y, M));
INSERT INTO @MonthW (Y, M, W) VALUES
    (2025, 1, 0.60), (2025, 2, 0.85), (2025, 3, 0.70), (2025, 4, 0.95),
    (2025, 5, 1.30), (2025, 6, 1.50), (2025, 7, 1.45), (2025, 8, 1.60),
    (2025, 9, 1.25), (2025,10, 0.90), (2025,11, 0.80), (2025,12, 1.05),
    (2026, 1, 0.70), (2026, 2, 1.00), (2026, 3, 0.80), (2026, 4, 1.10),
    (2026, 5, 1.50), (2026, 6, 1.75), (2026, 7, 1.70), (2026, 8, 1.85),
    (2026, 9, 1.45), (2026,10, 1.05), (2026,11, 0.95), (2026,12, 1.20);

CREATE TABLE #Days (D date PRIMARY KEY, W float NOT NULL, CumHi float NULL);

;WITH seq AS (
    SELECT TOP (DATEDIFF(day, @SalesFrom, @Today) + 1)
           ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS i
    FROM sys.all_objects a CROSS JOIN sys.all_objects b
)
INSERT INTO #Days (D, W)
SELECT d.D,
       mw.W * CASE DATEDIFF(day, '19000101', d.D) % 7   /* 0 = Pazartesi */
                WHEN 5 THEN 1.35                        /* Cumartesi */
                WHEN 6 THEN 0.15                        /* Pazar — cogu kapali */
                ELSE 1.00
              END
FROM seq
CROSS APPLY (SELECT DATEADD(day, seq.i, @SalesFrom) AS D) d
JOIN @MonthW mw ON mw.Y = YEAR(d.D) AND mw.M = MONTH(d.D);

IF (SELECT COUNT(*) FROM #Days) <> DATEDIFF(day, @SalesFrom, @Today) + 1
    THROW 50005, N'DURDURULDU: ay agirlik tablosu pencereyi kapsamiyor.', 1;

;WITH c AS (SELECT D, SUM(W) OVER (ORDER BY D ROWS UNBOUNDED PRECEDING) AS cum FROM #Days)
UPDATE d SET d.CumHi = c.cum FROM #Days d JOIN c ON c.D = d.D;

CREATE INDEX IX_Days_Cum ON #Days (CumHi) INCLUDE (D);

DECLARE @TotalW float = (SELECT MAX(CumHi) FROM #Days);

/* Yeterlilik tablosunun okudugu 90 gunluk pencerenin siniri. Agirlik ekseninde
   nereye dustugunu bir kez hesaplayip iki araliga boluyoruz: bu noktanin altinda
   kalan gunler "eski", ustunde kalanlar "son 90 gun". */
DECLARE @RecentFrom date  = DATEADD(day, -89, @Today);
DECLARE @CumAtCut   float = (SELECT ISNULL(MAX(CumHi), 0) FROM #Days WHERE D < @RecentFrom);

IF @CumAtCut <= 0 OR @CumAtCut >= @TotalW
    THROW 50021, N'DURDURULDU: 90 gunluk pencere agirlik ekseninde ayrilamadi.', 1;

/* --- 8b. Saat agirliklari — ritim grafigi bunu okuyor --------------------- */
CREATE TABLE #Hours (H int PRIMARY KEY, W float, CumHi float NULL);
INSERT INTO #Hours (H, W) VALUES
    (9, 0.35), (10, 0.70), (11, 0.95), (12, 0.80), (13, 0.65), (14, 1.00),
    (15, 1.10), (16, 1.05), (17, 0.85), (18, 0.55), (19, 0.25);

;WITH c AS (SELECT H, SUM(W) OVER (ORDER BY H ROWS UNBOUNDED PRECEDING) AS cum FROM #Hours)
UPDATE h SET h.CumHi = c.cum FROM #Hours h JOIN c ON c.H = h.H;

DECLARE @TotalH float = (SELECT MAX(CumHi) FROM #Hours);

/* --- 8c. Satilan urunler --------------------------------------------------
   Her kategorinin satislarindan tam olarak TargetRecent tanesi son 90 gune,
   gerisi daha eskiye dusuyor. Yeterlilik tablosunun kategoriler arasinda farkli
   sonuc vermesini saglayan sey bu: kucuk hatlar satislarinin buyuk kismini son
   ceyrege koyup hizli gorunuyor, buyuk hatlar eskiye yayilip yavas.

   Raf suresi saga carpik (POWER(u, 2.2)): cogu parca hizli gider, bir kismi
   aylarca bekler. Ust sinir kategoriye gore degisir.                          */
;WITH src AS (
    SELECT p.Id, p.CategoryId,
           (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|d'))) & 0x7FFFFFFF) AS hD,
           (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|h'))) & 0x7FFFFFFF) AS hH,
           (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|s'))) & 0x7FFFFFFF) AS hS,
           /* Siralama hash'i, konum hash'inden AYRI olmak zorunda. Ikisi de '|d'
              iken, "son 90 gune giren" satirlar en kucuk hD'liler oluyordu ve ayni
              hD onlari pencerenin en basina yigiyordu: butun ceyregin satisi tek
              aya dusuyor, eski taraf da simetrik olarak son ayina sikisip Ocak
              2025'e hic ulasmiyordu. Secim ile yerlestirme bagimsiz olmali. */
           p.IsDeleted,
           /* PARTITION'a IsDeleted de giriyor: kota yalnizca GORUNEN satirlardan
              dolmali. Silinmis bir urun de son 90 gune dusebiliyordu, ama panel
              onu saymadigi icin kategori hedefinin altinda kaliyor ve yeterlilik
              bir esik yukari kayiyordu. */
           ROW_NUMBER() OVER (
               PARTITION BY p.CategoryId, p.IsDeleted
               ORDER BY (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|rk'))) & 0x7FFFFFFF),
                        p.Id) AS rn
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.SoldAt IS NOT NULL
),
placed AS (
    SELECT s.*,
           /* Silinmis urunlerin kategorisi hedef tablosunda olmayabilir (hedefler
              IsDeleted = 0 uzerinden kuruluyor); onlar eski araliga duser. */
           CASE WHEN s.IsDeleted = 0 AND s.rn <= ISNULL(t.TargetRecent, 0)
                THEN @CumAtCut + (CAST(s.hD AS float) / 2147483647.0) * (@TotalW - @CumAtCut)
                ELSE               (CAST(s.hD AS float) / 2147483647.0) * @CumAtCut
           END AS cum
    FROM src s
    LEFT JOIN #CatTarget t ON t.CategoryId = s.CategoryId
),
pick AS (
    SELECT k.Id, k.CategoryId, k.hS,
           d.D AS SoldDay, hr.H AS SoldHour, (k.hH / 7) % 60 AS SoldMinute
    FROM placed k
    CROSS APPLY (SELECT TOP 1 D FROM #Days WHERE CumHi >= k.cum ORDER BY CumHi) d
    CROSS APPLY (SELECT TOP 1 H FROM #Hours
                 WHERE CumHi >= (CAST(k.hH AS float) / 2147483647.0) * @TotalH ORDER BY CumHi) hr
),
shelved AS (
    SELECT k.*,
           1 + CAST(POWER(CAST(k.hS AS float) / 2147483647.0, 2.2)
                    * (55 + (k.CategoryId * 37) % 150) AS int) AS ShelfDays
    FROM pick k
)
UPDATE p
SET p.SoldAt = TODATETIMEOFFSET(
        DATEADD(minute, x.SoldMinute,
        DATEADD(hour, x.SoldHour, CAST(x.SoldDay AS datetime2(7)))), @Tz),
    p.Created = TODATETIMEOFFSET(
        DATEADD(minute, x.SoldMinute,
        DATEADD(hour, 10,
        CAST(CASE WHEN DATEADD(day, -x.ShelfDays, x.SoldDay) < @StockFrom
                  THEN @StockFrom
                  ELSE DATEADD(day, -x.ShelfDays, x.SoldDay) END AS datetime2(7)))), @Tz)
FROM Products p
JOIN shelved x ON x.Id = p.Id
WHERE p.TenantId = @TenantId;

PRINT CONCAT(N'Satis tarihi dagitilan urun: ', @@ROWCOUNT);

/* --- 8d. Satilmamis urunler ----------------------------------------------
   Bekleme suresi 0 ile @MaxStockAge arasinda, POWER(u, 2.0) ile one yiginli:
   stogun cogu yakin zamanda girmis, kuyrugu eskiye uzaniyor. Ust sinir sabit
   oldugu icin "En uzun bekleyen urunler" listesi de sinirli.                  */
;WITH src AS (
    SELECT p.Id,
           (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|in'))) & 0x7FFFFFFF) AS hD,
           (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|im'))) & 0x7FFFFFFF) AS hM
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.SoldAt IS NULL
)
UPDATE p
SET p.Created = TODATETIMEOFFSET(
        DATEADD(minute, (s.hM / 7) % 60,
        DATEADD(hour, 9 + (s.hM % 8),
        CAST(DATEADD(day,
             -CAST(POWER(CAST(s.hD AS float) / 2147483647.0, 2.0) * @MaxStockAge AS int),
             @Today) AS datetime2(7)))), @Tz)
FROM Products p
JOIN src s ON s.Id = p.Id
WHERE p.TenantId = @TenantId;

PRINT CONCAT(N'Stok giris tarihi dagitilan urun: ', @@ROWCOUNT);

/* En eski stok satiri tam olarak @MaxStockAge gunde sabitleniyor. Ust sinir
   yukarida zaten var, ama bir guc dagiliminin en buyuk ornegi sinira hicbir zaman
   tam degmez — listenin basindaki sayi da o yuzden hep birkac gun eksik cikardi. */
;WITH oldest AS (
    SELECT TOP 1 Id FROM Products
    WHERE TenantId = @TenantId AND SoldAt IS NULL AND IsDeleted = 0 AND State = 1
    ORDER BY Created ASC
)
UPDATE p
SET p.Created = TODATETIMEOFFSET(
        DATEADD(hour, 10, CAST(DATEADD(day, -@MaxStockAge, @Today) AS datetime2(7))), @Tz)
FROM Products p JOIN oldest o ON o.Id = p.Id;

/* --- 8e. Bugune garanti satis ---------------------------------------------
   Zaten son iki haftaya dusmus satirlardan @TodaySales tanesi bugune tasiniyor.
   Yeni satis URETILMIYOR, var olanlar kaydiriliyor: 90 gunluk pencerenin icinde
   kaldiklari icin yeterlilik tablosunun sayilari degismiyor. Created her zaman
   SoldAt'tan once oldugu icin ileri kaydirmak bir degismezi de bozmuyor.

   Saatler 09-17 arasina yayiliyor ki gunun ritmi tek saate yigilmasin.          */
;WITH recent AS (
    SELECT TOP (@TodaySales) p.Id,
           ROW_NUMBER() OVER (
               ORDER BY (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|td'))) & 0x7FFFFFFF)
           ) AS rn
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
      AND p.SoldAt >= CAST(DATEADD(day, -14, @Today) AS datetimeoffset(7))
      AND p.SoldAt <  CAST(@Today AS datetimeoffset(7))
    ORDER BY (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|td'))) & 0x7FFFFFFF)
)
UPDATE p
SET p.SoldAt = TODATETIMEOFFSET(
        DATEADD(minute, (r.rn * 17) % 60,
        DATEADD(hour, 9 + (r.rn * 3) % 9, CAST(@Today AS datetime2(7)))), @Tz)
FROM Products p JOIN recent r ON r.Id = p.Id;

PRINT CONCAT(N'Bugune tasinan satis: ', @@ROWCOUNT);

/* --- 8e2. Bugunun saticilari ----------------------------------------------
   3b'nin karma tabanli dagitimi bir gunluk dilimde duz cikiyor: alti satis dort
   saticiya bolununce herkes bir-iki adette kaliyor ve nabizdaki "En cok satan
   kisi (Bugun)" karti TEK adetle birinci gosteriyor. Sayi dogru, gorunum bozuk.

   Bugune dusen satirlar (yalnizca bugun) agirliga gore siralanip ust siradaki
   saticiya bir atlayarak veriliyor: yarisini o alir ve en agir parca da onda
   olur, yani hem adet hem gram kartinda net birinci cikar. Geri kalanlar asagi
   dogru sirayla dagilir. Yirmi ayin toplaminda yedi satirin yeri degistigi icin
   aylik satici kirilimi olculebilir sekilde etkilenmiyor.

   Siralama duz agirliga gore DEGIL, kategoriler arasinda donusumlu: bilezik bu
   tenant'in en agir hatti, duz agirlik siralamasinda ilk ucu de bilezik cikiyor
   ve hepsi bir kisiye gidince "En cok satan kisi" ile "En cok satan kategori"
   kartlari birebir ayni rakami basiyordu (16,92 gr - 3 adet). Once her
   kategorinin en agiri, sonra ikincileri: birinci hala en agir parcayi alir,
   ama sepeti karisik olur.

   NetWeight, has altinin kendisi degil; ayar carpani burada tekrarlanmiyor.
   Ayni tenant'ta ayarlar birbirine yakin oldugu icin siralama pratikte ayni
   cikiyor — dogrulanacak yer kartin kendisi.                                  */
;WITH todayRanked AS (
    SELECT p.Id, p.NetWeight,
           ROW_NUMBER() OVER (PARTITION BY p.CategoryId
                              ORDER BY p.NetWeight DESC, p.Id) AS catRank
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
      AND p.SoldAt >= CAST(@Today AS datetimeoffset(7))
), todaySold AS (
    SELECT Id, ROW_NUMBER() OVER (ORDER BY catRank, NetWeight DESC, Id) AS rn
    FROM todayRanked
)
UPDATE p
SET p.SoldByUserId       = s.UserId,
    p.SoldByUserFullName = s.NewName
FROM Products p
JOIN todaySold t ON t.Id = p.Id
JOIN #Sellers s ON s.rn = CASE
        WHEN @SellerCount = 1 OR t.rn % @TodayLeadEvery = 1 THEN 1
        ELSE (t.rn / @TodayLeadEvery - 1) % (@SellerCount - 1) + 2 END;

PRINT CONCAT(N'Bugunun satisi saticilara dagitildi: ', @@ROWCOUNT);

/* --- 8f. Gunun henuz gelmemis saatlerini simdiye cek -----------------------
   Iki adim ileri saat uretebiliyor ve ikisi de bugune denk gelebiliyor:
     - 8c: #Days bugunu de kapsiyor, #Hours 09-19 arasi  -> SoldAt
     - 8d: satilmamis stok girisi 09-16 arasi            -> Created
   Script gun icinde kosunca bu satirlar henuz gelmemis bir saate dusuyor ve
   asagidaki 50011 degismezi butun kosuyu geri aliyordu. Yani script pratikte
   yalnizca 19:00'dan sonra calisabiliyordu; 2026-08-18 17:50'de tam bu yuzden
   dustu. Saat sinirini kaldirmak yerine bugunu simdiye kadar sikistiriyoruz.

   Iki kume ayrik: Created'i ileri kacan satirlarin SoldAt'i NULL, SoldAt'i ileri
   kacanlarin Created'i ise en az bir gun once (ShelfDays >= 1, saat 10:00). Bu
   yuzden ikisini bagimsiz sikistirmak SoldAt >= Created degismezini bozmuyor.

   Yerlesim yine Id hash'inden turedigi icin determinizm korunuyor: ayni dakika
   icinde tekrar kosmak ayni sonucu verir.                                      */
DECLARE @NowLocal datetime2(7) = CAST(SWITCHOFFSET(@Now, @Tz) AS datetime2(7));
DECLARE @WinEnd   datetime2(7) = DATEADD(minute, -1, @NowLocal);
DECLARE @WinStart datetime2(7) = DATEADD(hour, 9, CAST(@Today AS datetime2(7)));

/* 09:00'dan once kosulursa is saatleri penceresi hic yok: gun basindan simdiye al. */
IF @WinStart >= @WinEnd
    SET @WinStart = CAST(@Today AS datetime2(7));

DECLARE @WinMinutes int  = DATEDIFF(minute, @WinStart, @WinEnd);
/* Gece yarisindan hemen sonra kosuldu: yayacak dakika yok, hepsi @WinEnd'e duser. */
DECLARE @ClampBase datetime2(7) = CASE WHEN @WinMinutes > 0 THEN @WinStart ELSE @WinEnd END;
DECLARE @ClampSpan int          = CASE WHEN @WinMinutes > 0 THEN @WinMinutes ELSE 1 END;

UPDATE p
SET p.SoldAt = TODATETIMEOFFSET(
        DATEADD(minute,
            (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|tc'))) & 0x7FFFFFFF) % @ClampSpan,
            @ClampBase), @Tz)
FROM Products p
WHERE p.TenantId = @TenantId AND p.SoldAt > @Now;

PRINT CONCAT(N'Simdiye cekilen satis: ', @@ROWCOUNT);

UPDATE p
SET p.Created = TODATETIMEOFFSET(
        DATEADD(minute,
            (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|cc'))) & 0x7FFFFFFF) % @ClampSpan,
            @ClampBase), @Tz)
FROM Products p
WHERE p.TenantId = @TenantId AND p.Created > @Now;

PRINT CONCAT(N'Simdiye cekilen stok girisi: ', @@ROWCOUNT);

/* --- 8g. Turev tarihler tutarli kalsin ------------------------------------ */
UPDATE Products
SET LastModified = CASE WHEN LastModified IS NULL THEN NULL ELSE ISNULL(SoldAt, Created) END,
    DeletedAt    = CASE WHEN DeletedAt    IS NULL THEN NULL ELSE ISNULL(SoldAt, Created) END
WHERE TenantId = @TenantId;

/* =============================================================================
   9. DEĞİŞMEZ KONTROLLERİ — biri bile tutmazsa hiçbir değişiklik kalmaz
   ============================================================================= */
DECLARE @Bad int;

SELECT @Bad = COUNT(*) FROM Products
WHERE TenantId = @TenantId AND SoldAt IS NOT NULL AND SoldAt < Created;
IF @Bad > 0 THROW 50010, N'DURDURULDU: SoldAt < Created olan satir var.', 1;

SELECT @Bad = COUNT(*) FROM Products
WHERE TenantId = @TenantId AND (SoldAt > @Now OR Created > @Now);
IF @Bad > 0 THROW 50011, N'DURDURULDU: gelecege tarihli satir var.', 1;

SELECT @Bad = COUNT(*) FROM Products
WHERE TenantId = @TenantId AND Created < CAST(@StockFrom AS datetimeoffset(7));
IF @Bad > 0 THROW 50012, N'DURDURULDU: pencere oncesine dusen Created var.', 1;

/* Bu script hicbir sey silmez/eklemez. */
IF (SELECT COUNT(*) FROM Products WHERE TenantId = @TenantId) <> @ProductCountBefore
    THROW 50013, N'DURDURULDU: urun sayisi degismis.', 1;

/* State ile SoldAt birbirini tutmali: satildi isaretli her urunun tarihi olmali. */
SELECT @Bad = COUNT(*) FROM Products
WHERE TenantId = @TenantId AND State = 4 AND SoldAt IS NULL;
IF @Bad > 0 THROW 50017, N'DURDURULDU: Satildi isaretli ama tarihsiz urun var.', 1;

SELECT @Bad = COUNT(*) FROM Products
WHERE TenantId = @TenantId AND State = 1 AND SoldAt IS NOT NULL;
IF @Bad > 0 THROW 50018, N'DURDURULDU: Aktif ama satis tarihli urun var.', 1;

/* Istenen ust sinir: en uzun bekleyen stok tam olarak @MaxStockAge gun. */
SELECT @Bad = MAX(DATEDIFF(day, Created, @Now)) FROM Products
WHERE TenantId = @TenantId AND SoldAt IS NULL AND IsDeleted = 0 AND State = 1;
IF @Bad <> @MaxStockAge
    THROW 50019, N'DURDURULDU: en uzun bekleyen stok istenen gun sayisinda degil.', 1;

/* Satici sayisi sinirin ustune cikmasin — grafik okunmaz olur. */
SELECT @Bad = COUNT(DISTINCT SoldByUserFullName) FROM Products
WHERE TenantId = @TenantId AND IsDeleted = 0 AND SoldAt IS NOT NULL;
IF @Bad > @KeepSellers THROW 50023, N'DURDURULDU: beklenenden fazla satici kalmis.', 1;

/* Bugun bos kalmamali — panelin "Bugun" secimi ekran goruntusunun kendisi. */
SELECT @Bad = COUNT(*) FROM Products
WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
  AND SoldAt >= CAST(@Today AS datetimeoffset(7));
IF @Bad = 0 THROW 50022, N'DURDURULDU: bugune hic satis dusmedi.', 1;

/* Bugunun birincisi tek adetle birinci olmamali. Kart aynen boyle basiyor
   ("Serkan Dogan - 9,09 gr - 1 adet") ve bakan kisi veriyi bozuk saniyor. */
SELECT @Bad = MAX(n) FROM (
    SELECT COUNT(*) AS n FROM Products
    WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
      AND SoldAt >= CAST(@Today AS datetimeoffset(7))
    GROUP BY SoldByUserFullName) t;
IF @Bad < 2 THROW 50024, N'DURDURULDU: bugunun en cok satani tek adetle birinci.', 1;

/* Birincinin sepeti tek kategoriden olmamali: oyle olunca "En cok satan kisi"
   ile "En cok satan kategori" kartlari birebir ayni gram ve ayni adedi basiyor,
   iki farkli olcum ayni sayiyi gosterince ekran hatali gorunuyor. Bugun zaten
   tek kategori satildiysa kacinilmaz — o durumda kontrol atlanir. */
IF (SELECT COUNT(DISTINCT CategoryId) FROM Products
    WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
      AND SoldAt >= CAST(@Today AS datetimeoffset(7))) > 1
BEGIN
    SELECT @Bad = COUNT(DISTINCT p.CategoryId)
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
      AND p.SoldAt >= CAST(@Today AS datetimeoffset(7))
      AND p.SoldByUserFullName = (SELECT TOP 1 SoldByUserFullName FROM Products
                                  WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
                                    AND SoldAt >= CAST(@Today AS datetimeoffset(7))
                                  GROUP BY SoldByUserFullName ORDER BY COUNT(*) DESC);
    IF @Bad < 2 THROW 50025, N'DURDURULDU: bugunun birincisi tek kategoriden satmis.', 1;
END

/* Hicbir yerde eski alan adi kalmasin. */
SELECT @Bad = COUNT(*) FROM AspNetUsers
WHERE TenantId = @TenantId AND (Email NOT LIKE CONCAT('%@', @Domain)
                             OR UserName NOT LIKE CONCAT('%@', @Domain));
IF @Bad > 0 THROW 50014, N'DURDURULDU: eski e-posta / kullanici adi kalmis.', 1;

/* Ayni e-postayi iki kullaniciya vermis olmayalim — Identity essiz index istiyor. */
IF EXISTS (SELECT NormalizedEmail FROM AspNetUsers WHERE TenantId = @TenantId
           GROUP BY NormalizedEmail HAVING COUNT(*) > 1)
    THROW 50015, N'DURDURULDU: ayni e-posta birden fazla kullaniciya atanmis.', 1;

/* Baska tenantlarin kullanicilariyla da cakismasin. */
IF EXISTS (SELECT 1 FROM AspNetUsers a
           JOIN AspNetUsers b ON b.NormalizedEmail = a.NormalizedEmail AND b.Id <> a.Id
           WHERE a.TenantId = @TenantId)
    THROW 50016, N'DURDURULDU: yeni e-posta baska bir tenant kullanicisiyla cakisiyor.', 1;

COMMIT TRANSACTION;
PRINT N'--- TAMAMLANDI ---';

/* =============================================================================
   10. RAPOR
   ============================================================================= */
PRINT N'';
PRINT N'YENI GIRIS BILGILERI (sifreler degismedi):';
SELECT Id, FirstName + N' ' + LastName AS AdSoyad, Email AS Giris
FROM AspNetUsers WHERE TenantId = @TenantId ORDER BY Id;

PRINT N'STOK YETERLILIGI (ekrandaki tablonun aynisi):';
SELECT c.Name AS Kategori,
       t.TargetActive AS Stok,
       s.Son90Gun,
       CAST(s.Son90Gun / 3.0 AS decimal(8,1)) AS AylikHiz,
       CAST(t.TargetActive / NULLIF(s.Son90Gun / 3.0, 0) AS decimal(8,1)) AS YeterlilikAy,
       CASE WHEN t.TargetActive / NULLIF(s.Son90Gun / 3.0, 0) < 1.5 THEN N'Kritik'
            WHEN t.TargetActive / NULLIF(s.Son90Gun / 3.0, 0) > 6.0 THEN N'Fazla'
            ELSE N'Normal' END AS Durum
FROM #CatTarget t
JOIN Categories c ON c.Id = t.CategoryId
CROSS APPLY (
    SELECT COUNT(*) AS Son90Gun FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.CategoryId = t.CategoryId
      AND p.SoldAt >= CAST(@RecentFrom AS datetimeoffset(7))
) s
ORDER BY YeterlilikAy;

PRINT N'AY BAZINDA SATIS:';
SELECT FORMAT(SoldAt, 'yyyy-MM') AS Ay, COUNT(*) AS Satis,
       CAST(AVG(CAST(DATEDIFF(day, Created, SoldAt) AS float)) AS decimal(6,1)) AS OrtRafGunu
FROM Products
WHERE TenantId = @TenantId AND SoldAt IS NOT NULL AND IsDeleted = 0
GROUP BY FORMAT(SoldAt, 'yyyy-MM') ORDER BY Ay;

PRINT N'SATICI DAGILIMI:';
SELECT SoldByUserFullName AS Satici, COUNT(*) AS Satis
FROM Products WHERE TenantId = @TenantId AND IsDeleted = 0 AND SoldAt IS NOT NULL
GROUP BY SoldByUserFullName ORDER BY COUNT(*) DESC;

PRINT N'BUGUN:';
SELECT CONVERT(varchar(5), SoldAt, 108) AS Saat, ProductName AS Urun, SoldByUserFullName AS Satici
FROM Products
WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
  AND SoldAt >= CAST(@Today AS datetimeoffset(7))
ORDER BY SoldAt;

PRINT N'EN UZUN BEKLEYEN STOK:';
SELECT TOP 5 Code, ProductName, DATEDIFF(day, Created, @Now) AS BeklemeGunu
FROM Products
WHERE TenantId = @TenantId AND SoldAt IS NULL AND IsDeleted = 0 AND State = 1
ORDER BY Created ASC;

DROP TABLE #Days;
DROP TABLE #Hours;
DROP TABLE #CatTarget;
DROP TABLE #Sellers;
DROP TABLE #SellerBucket;
