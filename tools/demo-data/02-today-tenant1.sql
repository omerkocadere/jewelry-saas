/* =============================================================================
   Prod tenant 1 — bugunu doldurur: satis + stok girisi.
   -----------------------------------------------------------------------------
   NEDEN AYRI DOSYA. CloneToTenant1 tarihleri kaynaktan BIREBIR kopyalar; yani
   tenant 1'in "Bugun" kartlari yalnizca klonun atildigi gun dolu gelir, ertesi
   gun bos. Butun klonu undo/commit ile yenilemek 4380 satiri silip yeniden
   yazmak demek — canli demo icin otuz satirin tarihini kaydirmak yeterli.

   NE YAPAR. 01-anonymize-tenant2.sql'in 8e / 8e2 / 8f adimlarinin tenant 1'e
   daraltilmis hali, ustune giris tarafi:
     - 2-4  bugun @TodaySales adet SATIS olmasini saglar (ustune eklemez,
            eksigi tamamlar), saatleri is saatlerine yayar, saticilari
            "En cok satan kisi (Bugun)" karti tek adette kalmayacak sekilde
            dagitir — kaynak, once son @SalesSafeDays gunun satislari
     - 4b   bugunun satislarinda eksik has altin muhrunu (SoldFineValue)
            tamamlar — dolu olana dokunmaz
     - 5    bugun STOK GIRISI olmasini saglar: @TodayIntake parca ve en az
            @TodayIntakeGramsMin gram has altin. "Eklenen has altin" karti
            SoldAt'i degil `Created`'i okuyor, yani satisi tasimak onu
            DOLDURMUYOR — ayri adim olmasinin sebebi bu

   NE YAPMAZ. Satir eklemez, silmez; State, fiyat, gram, ayar, kategori
   degismez. Yalnizca SoldAt / SoldByUserId / SoldByUserFullName, bos kalmis
   SoldFineValue (satis) ve Created / LastModified (giris) kolonlarina
   dokunur. Baska tenant'a tek bir yazma ifadesi gitmez.

   TEKRAR CALISTIRILABILIR. Gun icinde tekrar kosarsan sayilar yine hedefte
   kalir: ustune eklemez, eksigi tamamlar. Yalnizca saatler o ana kadarki
   pencereye yeniden yayilir. Sabah erken kosup demo saatinde tekrar kosmak
   beklenen kullanim.

   HAVUZ NEDEN PENCERE DEGIL, TERCIH SIRASI.
   Ilk surumde iki havuz da sabit genislikte bir pencereydi: "son 14 gun".
   Bu sessizce KENDINI YIYEN bir tasarim. O pencereye giren satirlar yalnizca
   onceki kosunun oraya damgaladigi satirlar — script bir kohortu her gun
   yeniden "bugun" diye muhurluyor. 14 gun kosulmazsa kohort pencereden
   dusuyor, havuz bosaliyor ve kosu 50105/50106/50107 ile tamamen geri
   aliniyor. Olculdu: 2026-09-03'te iki havuz da tek gune (08-21) yiginmisti,
   pencereden dusmesine BIR gun kalmisti.

   Asil hata sayinin kucuklugu degil, tek sayinin IKI is birden yapmasiydi:
   bir kalite tercihi ("taze stoktan cek ki kovalar kaymasin") ve bir canlilik
   sarti ("bu script 14 gunde bir kosmazsa olur"). Ikincisi birincinin
   istenmeyen yan etkisi.

   Simdi pencere yok, SIRALAMA var. Aday kumesi tum uygun satirlar; secim
   uc anahtarla siralanip tepeden aliniyor:

     1  KUSAK   guvenli aralikta mi (satis 90 gun, giris 30 gun — ikisi de
                kaynaktan turetildi, bkz. parametreler). Guvenli olanlar once.
     2  YAS     yalnizca guvenli aralik BITTIGINDE devreye girer; orada en
                tazeden basliyor ki mecbur kalinan bozulma en kucuk olsun.
     3  HASH    guvenli aralik icinde belirleyici ama degisken secim; ayni
                bilezik her gun "bugun geldi" diye cikmasin.

   Normal kullanimda (guvenli aralikta yeterli satir var) 1 ve 2 sabit kalir,
   secimi yalnizca 3 yapar — yani davranis eski surumle BIREBIR ayni. Fark
   sadece havuz tukendiginde ortaya cikiyor: kosu artik patlamak yerine
   uzaniyor ve ne kadar uzandigini basiyor. Cliff yerine egim.
   ========================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

/* --- Bariyer. run-today-tenant1.ps1 baglanti dizesindeki veritabani adina
   bakiyor; burasi ikinci kilit. Test DB ayni sunucuda (KuyumSmartTest).      */
IF DB_NAME() <> N'KuyumSmart'
    THROW 50101, N'DURDURULDU: bu script yalnizca KuyumSmart (prod) uzerinde calisir.', 1;

DECLARE @TenantId int = 1;

IF NOT EXISTS (SELECT 1 FROM Tenants WHERE Id = @TenantId)
    THROW 50102, N'DURDURULDU: hedef tenant bulunamadi.', 1;

/* --- Parametreler -------------------------------------------------------- */
DECLARE @Now datetimeoffset(7) = SYSDATETIMEOFFSET();
/* Turkiye sabit +03:00; yazilan saatler bu offset ile isaretlenir. */
DECLARE @Tz  varchar(6) = '+03:00';
/* @Tz'i dakikaya cozer — elle substring yerine SQL Server'in kendi offset
   ayristiricisini kullaniyor, TODATETIMEOFFSET/DATEPART @Tz DEGISSE de dogru
   deger uretir. @Tz sabit oldugu icin bugun hep 180 cikar. */
DECLARE @TzMinutes int = DATEPART(TZoffset, TODATETIMEOFFSET(SYSDATETIME(), @Tz));
DECLARE @NowLocal datetime2(7) = CAST(SWITCHOFFSET(@Now, @Tz) AS datetime2(7));
/* Bugune kac satis dusecek. Panelin "Bugun" secimi, "En cok satan kisi
   (Bugun)" ve "En cok satan kategori (Bugun)" kartlari bunu okuyor.
   Son 90 gunun gunluk ortalamasi 4.3, en yogun gunu 12 — 10 bugunu son
   haftalarin en iyi gunu yapar ama olculen tavanin altinda kalir.            */
DECLARE @TodaySales int = 10;
/* Bugune ne kadar STOK GIRISI dusecek — nabizdaki "Eklenen has altin" karti
   bunu okuyor ve kaynagi SoldAt degil `Created`. Ayrintisi 5. adimda; ozeti,
   kart GRAM basiyor ama seri ADET de ciziyor, o yuzden iki hedef birden var.

   Olculen komsu gunler: 15-39 parca, 45/66/67/93/155 gr.                     */
DECLARE @TodayIntake         int           = 20;   /* adet hedefi  */
DECLARE @TodayIntakeGramsMin decimal(18, 3) = 70;  /* gram tabani  */
DECLARE @TodayIntakeMax      int           = 40;   /* adet tavani  */
/* Girisler hangi araliktan gelirse "stok yasi" kovalari HIC kaymaz.
   GetTenantReportQuery.AgeBuckets = (0,30) (31,90) (91,180) (181,-): en genc
   kova 30 gun. 30 gunden TAZE bir parcayi bugune cekmek onu ayni kovada
   birakiyor, yani kova sayilari birebir ayni kaliyor — olculdu (340/258/270/
   402 degismedi). "En uzun bekleyen urunler" listesi de en ESKI stogu
   gosterdigi icin bu araliktan hic etkilenmiyor.

   Bu bir TERCIH, bariyer degil: havuz yetmezse asagisi 30 gunun otesine
   uzaniyor (bkz. "Havuz neden pencere degil, tercih sirasi").                */
DECLARE @IntakeSafeDays int = 30;
/* Ust siradaki satici bir atlayarak alir. Duz dagitim dort saticinin hepsini
   bir-iki adette birakiyor ve "en cok satan kisi: 1 adet" cikiyor: sayi
   dogru, ekranda bozuk veri gibi okunuyor.                                   */
DECLARE @TodayLeadEvery int = 2;
/* Eksik satislar hangi araliktan gelirse stok yeterliligi HIC kaymaz.
   GetTenantReportQuery.MaxRecentSalesDays = 90 ve yeterlilik = aktif stok /
   (son 90 gunun satisi / 3). 90 gunun ICINDEKI bir satisi bugune tasimak o
   pencerede kalmak demek: pay da payda da degismiyor. 90'in disindan cekmek
   pencereye satis EKLER ve yeterlilik tablosu kayar.

   Bu da bir TERCIH, bariyer degil — asagiya bak.                             */
DECLARE @SalesSafeDays int = 90;

DECLARE @ProductCountBefore int = (SELECT COUNT(*) FROM Products WHERE TenantId = @TenantId);
DECLARE @SoldCountBefore    int = (SELECT COUNT(*) FROM Products WHERE TenantId = @TenantId AND State = 4);

/* --- "Bugun" UTC gunudur, yerel gun DEGIL ---------------------------------
   Application/Reports/.../SalesCalendar.cs: Today = DateOnly.FromDateTime(
   now.UtcDateTime) ve DayStartUtc = o gunun UTC gece yarisi. Yani panelin
   "Bugun" kartlari SoldAt >= bugunun UTC gece yarisi olan satirlari sayiyor.
   +03:00'da bu, YEREL saat 03:00 demek: 01:00'de yazilan bir satis panelde
   DUNE dusuyor. Ilk surumde taban yerel gece yarisiydi ve kosu tam bu yuzden
   50112 ile geri alindi — 09-19 arasinda calisirken hic gorunmeyen bir sinir.

   Bu yuzden hem karsilastirmalarin hem yazilan saatlerin tabani @DayStart:
   bugunun UTC gece yarisi, offset'iyle birlikte.                             */
DECLARE @NowUtc   datetime2(7) = CAST(SWITCHOFFSET(@Now, '+00:00') AS datetime2(7));
DECLARE @UtcDay   date = CAST(@NowUtc AS date);
DECLARE @DayStart datetimeoffset(7) = TODATETIMEOFFSET(CAST(@UtcDay AS datetime2(7)), '+00:00');
/* Ayni anin yerel karsiligi — saat aritmetigi burada yapiliyor. */
DECLARE @DayFloor datetime2(7) = DATEADD(minute, @TzMinutes, CAST(@UtcDay AS datetime2(7)));
DECLARE @DayLocal date = CAST(@DayFloor AS date);

PRINT CONCAT(N'Hedef: ', DB_NAME(), N' / tenant ', @TenantId,
             N' / urun ', @ProductCountBefore,
             N' / yerel saat ', CONVERT(varchar(19), @NowLocal, 120));

/* --- Zaman penceresi ------------------------------------------------------
   Iki sinir birlikte: yazilan hicbir saat "simdi"yi gecemez (gelecege tarihli
   satir sondaki degismezi patlatir) ve @DayFloor'un altina inemez (UTC gunu
   kayar, satis panelde dune duser).

   Tercih edilen pencere is saatleri 09-19. Script 03:00-09:00 yerel arasi
   kosarsa o pencere hic yok; taban @DayFloor'a (yerel 03:00, AYNI takvim
   gununde) cekiliyor — saatler erken cikar ama sayilar dogru olur.

   00:00-03:00 yerel arasi FARKLI bir durum: @DayLocal hala bir onceki takvim
   gunu (UTC gunu henuz donmedi), yani @OpenAt/@CloseAt da o gune ait — ve
   "simdi" (bugunun tarihi) onlarin ikisinden de sonra geldigi icin @WinStart
   asla @DayFloor'a cekilmiyor: script sessizce TAM bir is gunu (dunku takvim
   tarihiyle 09-19) yaziyor. Bu YANLIS degil — panelin "Bugun"u de ayni UTC
   gunu oldugu icin dogru veri — ama yerel saatten bakan biri "dun" sanabilir.
   Gercek bos pencere yalnizca @DayFloor'un kendisinde, ~1 dakikalik dilimde
   (yerel 03:00-03:01) olusuyor; asagidaki THROW 50103 sadece o an tetiklenir.*/
DECLARE @Latest   datetime2(7) = DATEADD(minute, -1, @NowLocal);
DECLARE @OpenAt   datetime2(7) = DATEADD(hour,  9, CAST(@DayLocal AS datetime2(7)));
DECLARE @CloseAt  datetime2(7) = DATEADD(hour, 19, CAST(@DayLocal AS datetime2(7)));

DECLARE @WinEnd   datetime2(7) = CASE WHEN @Latest  < @CloseAt THEN @Latest  ELSE @CloseAt END;
DECLARE @WinStart datetime2(7) = CASE WHEN @OpenAt  > @DayFloor THEN @OpenAt ELSE @DayFloor END;

IF @WinStart >= @WinEnd
    SET @WinStart = @DayFloor;

IF @WinEnd <= @WinStart
    THROW 50103, N'DURDURULDU: bugunun UTC gunu daha yeni acildi, yazilacak pencere yok. Birkac dakika sonra dene.', 1;

DECLARE @WinMinutes int          = DATEDIFF(minute, @WinStart, @WinEnd);
DECLARE @Base       datetime2(7) = @WinStart;
DECLARE @Span       int          = CASE WHEN @WinMinutes > 0 THEN @WinMinutes ELSE 1 END;

PRINT CONCAT(N'Saat penceresi (yerel): ', CONVERT(varchar(19), @WinStart, 120),
             N' .. ', CONVERT(varchar(19), @WinEnd, 120),
             N'  [UTC gunu ', CONVERT(varchar(10), @UtcDay, 120), N']');

BEGIN TRANSACTION;

/* --- 1. Saticilar ---------------------------------------------------------
   Tenant 1'in kendi satis gecmisinden. Isim ve Id birlikte tasiniyor: rapor
   ekranlari SoldByUserFullName snapshot'ini okuyor, ikisi ayrisirsa panelde
   olmayan bir satici belirir.                                                */
CREATE TABLE #Sellers (rn int PRIMARY KEY, UserId int NOT NULL, FullName nvarchar(200) NOT NULL);

INSERT INTO #Sellers (rn, UserId, FullName)
SELECT ROW_NUMBER() OVER (ORDER BY s.Sales DESC, s.SoldByUserId), s.SoldByUserId, s.FullName
FROM (
    SELECT p.SoldByUserId,
           MIN(p.SoldByUserFullName) AS FullName,
           COUNT(*)                  AS Sales
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
      AND p.SoldByUserId IS NOT NULL AND p.SoldByUserFullName IS NOT NULL
    GROUP BY p.SoldByUserId
) s;

DECLARE @SellerCount int = (SELECT COUNT(*) FROM #Sellers);
IF @SellerCount = 0
    THROW 50104, N'DURDURULDU: tenant 1 icin satici bulunamadi.', 1;

/* --- 2. Bugunun eksigini tamamla ------------------------------------------
   Yeni satis URETILMIYOR: gecmis satislardan gerektigi kadari bugune
   kaydiriliyor. Once son @SalesSafeDays gunden — 90 gunluk yeterlilik
   penceresinin ICINDE kalan bir satisi bugune tasimak o pencerede kalmak
   demek, yani stok yeterliligi tablosunun sayilari hic degismiyor. Created
   her zaman SoldAt'tan once oldugu icin ileri kaydirmak bir degismezi de
   bozmuyor.

   Havuz yetmezse 90 gunun otesine uzanir ve uyarir; bariyer degil tercih
   sirasi (bkz. basliktaki "Havuz neden pencere degil, tercih sirasi").

   Secim Product.Id hash'inden; NEWID() yok, ayni girdi ayni sonucu verir.    */
DECLARE @TodayHave int = (
    SELECT COUNT(*) FROM Products
    WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
      AND SoldAt >= @DayStart);

DECLARE @Need int = CASE WHEN @TodaySales > @TodayHave THEN @TodaySales - @TodayHave ELSE 0 END;

PRINT CONCAT(N'Bugun mevcut: ', @TodayHave, N' / hedef: ', @TodaySales, N' / tasinacak: ', @Need);

IF @Need > 0
BEGIN
    /* Once ne kadarini guvenli araliktan karsilayabilecegimizi olc — tek is
       bunu basabilmek. Uzanmak zorunda kalinca sessiz kalmamali.             */
    DECLARE @SalesSafeAvail int = (
        SELECT COUNT(*) FROM Products
        WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
          AND SoldAt >= DATEADD(day, -@SalesSafeDays, @DayStart)
          AND SoldAt <  @DayStart);

    IF @SalesSafeAvail < @Need
        PRINT CONCAT(N'  UYARI: son ', @SalesSafeDays, N' gunde yalnizca ',
                     @SalesSafeAvail, N' satis var, ', @Need, N' gerekiyor — ',
                     @Need - @SalesSafeAvail, N' tanesi daha eskisinden alinacak. ',
                     N'Stok yeterliligi tablosu bu kadar satis kadar kayar.');

    /* Gecici deger: adim 3 bugunun tamamini pencereye yeniden yayacak.
       Siralama: guvenli kusak once, sonra en yeni satis, sonra hash
       (bkz. basliktaki "Havuz neden pencere degil, tercih sirasi").          */
    ;WITH pool AS (
        SELECT TOP (@Need) p.Id
        FROM Products p
        WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
          AND p.SoldAt <  @DayStart
        ORDER BY
            CASE WHEN p.SoldAt >= DATEADD(day, -@SalesSafeDays, @DayStart)
                 THEN 0 ELSE 1 END,
            /* Guvenli kusakta sabit (hepsi esit derecede zararsiz), disinda
               en yeniden basla — kaydirilan satis pencereye ne kadar yakinsa
               yeterlilik o kadar az kayar.                                   */
            CASE WHEN p.SoldAt >= DATEADD(day, -@SalesSafeDays, @DayStart)
                 THEN 0 ELSE DATEDIFF(day, p.SoldAt, @DayStart) END,
            (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|t1td'))) & 0x7FFFFFFF)
    )
    UPDATE p
    SET p.SoldAt = TODATETIMEOFFSET(@WinEnd, @Tz)
    FROM Products p JOIN pool q ON q.Id = p.Id;

    /* Artik yalnizca tenant'in TUM gecmisi yetmiyorsa duser — pratikte
       "bu tenant'in @TodaySales kadar satisi hic olmamis" demek.             */
    IF @@ROWCOUNT <> @Need
        THROW 50105, N'DURDURULDU: tenant''in gecmisinde tasinacak kadar satis yok.', 1;
END

/* --- 3. Bugunun saatleri --------------------------------------------------
   Bugune dusen TUM satirlar (tasinanlar + zaten bugun olanlar) pencereye
   yeniden yayiliyor. Esit araliklara bolup her araliga hash jitter ekliyoruz:
   dagilim duzgun olur ama saatler yuvarlak degerlere yigilmaz, gunun ritmi
   grafigi duz cikmaz.                                                        */
DECLARE @TodayRows int = (
    SELECT COUNT(*) FROM Products
    WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
      AND SoldAt >= @DayStart);

DECLARE @Bucket int = CASE WHEN @TodayRows > 0 AND @Span / @TodayRows > 0
                           THEN @Span / @TodayRows ELSE 1 END;

;WITH todayRows AS (
    SELECT p.Id,
           ROW_NUMBER() OVER (
               ORDER BY (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|t1hr'))) & 0x7FFFFFFF)
           ) AS rn
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
      AND p.SoldAt >= @DayStart
)
/* Ek '% @Span': @TodayRows pencereden (@Span) fazlaysa @Bucket 1'e duser ve satir
   sayisi kadar dakika ((rn-1)*1) @Span'i asabilir — yazilan saat @Now'i gecer ve
   sondaki gelecege-tarih degismezi butun kosuyu geri alir. Normal durumda (@Bucket
   gercek bolum oldugunda) ust sinir zaten @Span'in altinda kaliyor, o yuzden bu
   mod hicbir seyi degistirmiyor; yalnizca dar-pencere kacisini kapatiyor. */
UPDATE p
SET p.SoldAt = TODATETIMEOFFSET(
        DATEADD(minute,
            (((t.rn - 1) * @Bucket)
          + ((CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|t1jt'))) & 0x7FFFFFFF) % @Bucket))
            % @Span,
            @Base), @Tz)
FROM Products p JOIN todayRows t ON t.Id = p.Id;

PRINT CONCAT(N'Bugune yayilan satis: ', @@ROWCOUNT);

/* --- 4. Bugunun saticilari ------------------------------------------------
   Siralama duz agirliga gore DEGIL, kategoriler arasinda donusumlu: en agir
   hat ust uste gelince "En cok satan kisi" ile "En cok satan kategori"
   kartlari birebir ayni rakami basiyor. Once her kategorinin en agiri, sonra
   ikincileri — birinci hala en agir parcayi alir, ama sepeti karisik olur.   */
;WITH todayRanked AS (
    SELECT p.Id, p.NetWeight,
           ROW_NUMBER() OVER (PARTITION BY p.CategoryId
                              ORDER BY p.NetWeight DESC, p.Id) AS catRank
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
      AND p.SoldAt >= @DayStart
), todaySold AS (
    SELECT Id, ROW_NUMBER() OVER (ORDER BY catRank, NetWeight DESC, Id) AS rn
    FROM todayRanked
)
UPDATE p
SET p.SoldByUserId       = s.UserId,
    p.SoldByUserFullName = s.FullName
FROM Products p
JOIN todaySold t ON t.Id = p.Id
JOIN #Sellers  s ON s.rn = CASE
        WHEN @SellerCount = 1 OR t.rn % @TodayLeadEvery = 1 THEN 1
        ELSE (t.rn / @TodayLeadEvery - 1) % (@SellerCount - 1) + 2 END;

PRINT CONCAT(N'Bugunun satisi saticilara dagitildi: ', @@ROWCOUNT);

/* --- 4b. Has altin muhru ---------------------------------------------------
   GetSalesReportQuery "Satilan has altin" karti ve satici/kategori liderleri
   icin NetWeight'ten YENIDEN HESAPLAMIYOR — sadece Product.SoldFineValue
   kolonunu okuyor (Product.MarkSold'un kendi urettigi deger, ProductCost.FineOf
   ile ayni formul: (milyem + iscilik) x net gram). Bu betik SoldAt'i tasiyor
   ama bu kolona hic dokunmuyordu, o yuzden SealHasWhenAPieceIsMarkedSold
   (2026-09-19) oncesinden kalma ya da baska sebeple hic muhurlenmemis bir
   satir bugune tasinirsa "adet" kartlari dolar, "has altin" kartlari ve
   "en cok satan kisi/kategori" (deger <= 0 satiri eler, bkz. pulse-metrics.ts
   pickLeader) SIFIR/BOS kalir — adet 10, gram 0,00 gibi. Once tenant 1'in
   PROD verisinde boyle yakalandi: satici/kategori kartlari "Henuz satis yok"
   basiyordu.

   Formul Product.MarkSold ile birebir — ayar katsayilari Karat.cs'teki
   tablo (24 ayar 0,995; 21 ayar 0,875); NULL olani doldurur, doluyu
   degistirmez.*/
UPDATE p
SET p.SoldFineValue = ROUND((CASE p.Purity
                                 WHEN  8 THEN 0.333 WHEN 10 THEN 0.417
                                 WHEN 14 THEN 0.585 WHEN 18 THEN 0.750
                                 WHEN 21 THEN 0.875 WHEN 22 THEN 0.916 WHEN 24 THEN 0.995
                             END + ISNULL(p.Workmanship, 0)) * p.NetWeight, 3)
FROM Products p
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
  AND p.SoldAt >= @DayStart
  AND p.SoldFineValue IS NULL
  AND p.PricingMode = 0 AND p.MetalType = 0 AND p.Purity IS NOT NULL AND p.NetWeight IS NOT NULL;

PRINT CONCAT(N'Bugunun has altin muhru tamamlanan: ', @@ROWCOUNT);

/* --- 5. Bugune stok girisi ------------------------------------------------
   Nabizdaki "Eklenen has altin" / "Eklenen has gumus" kartlari SoldAt'i degil
   `Created`'i okuyor (GetTenantReportQuery, intakeData). Satisi bugune tasimak
   bu karti DOLDURMUYOR — klon girisi de kaynaktaki tarihiyle kopyaladigi icin
   seri klon gununde duruyor. Olculdu: 8-19'da 55 parca, 8-20 ve 8-21'de sifir.

   Yine satir uretmiyoruz: en taze satilmamis stoktan bir kismi bugune cekiliyor.
   Kaynak gunler 15-39 parca tasidigi icin ~20 satirin cikmasi gune ~1,5 dusuyor.

   IKI KOTA, cunku kart GRAM basiyor ama seri ADET de cizdiriyor:

     5a  gram tabani — havuzun en agir parcalarindan, taban dolana kadar
     5b  adet tamamlama — kalanini hash sirasiyla

   Tek kota yetmiyor. Sadece adet hedeflenince hash sirasi hafif 14 ayarlari
   one cekti ve 22 parca yalnizca 29 gr etti — haftanin en zayifi (komsular
   45/66/67/93/155 gr). Sadece gram hedeflenince de bu sefer 5 parca 70 gr
   ediyor ve gun adet serisinde bombos gorunuyor. Havuz ortalamasi 3,5 gr ama
   dagilim carpik: 26 adet 22 ayar ortalama 14,5 gr, 159 adet 14 ayar 1,96 gr.

   Havuz bilerek DAR: en taze satilmamis stok. 40 gunluk bir parcayi bugune
   tasimak onu genc gosterir ve "stok yasi" kovalari ile "en uzun bekleyen
   urunler" listesi bozulur. SoldAt IS NULL hem gercekci (yeni gelen mal
   satilmamistir) hem de `SoldAt >= Created` degismezini korumanin en ucuz yolu.

   Havuz kart ile ayni yuzu tasimali: PricingMode=GramBased, MetalType=Gold,
   Purity ve NetWeight dolu. PureGrams tam bu dortlu uzerinden topluyor, biri
   eksik olan satir karta sifir katkiyla girer ve "20 parca eklendi ama 0 gr"
   diye okunur.                                                               */
DECLARE @IntakeHaveCount int, @IntakeHaveGrams decimal(18, 3);

SELECT @IntakeHaveCount = COUNT(*),
       @IntakeHaveGrams = ISNULL(SUM(f.PureGold), 0)
FROM Products p
CROSS APPLY (VALUES (p.NetWeight * CASE p.Purity
                                       WHEN  8 THEN 0.333 WHEN 10 THEN 0.417
                                       WHEN 14 THEN 0.585 WHEN 18 THEN 0.750
                                       WHEN 21 THEN 0.875 WHEN 22 THEN 0.916 WHEN 24 THEN 0.995
                                       ELSE 0 END)) f(PureGold)
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.SoldAt IS NULL
  AND p.Created >= @DayStart
  AND p.PricingMode = 0 AND p.MetalType = 0 AND p.Purity IS NOT NULL;

PRINT CONCAT(N'Giris mevcut: ', @IntakeHaveCount, N' parca / ', @IntakeHaveGrams, N' gr',
             N'  |  hedef: ', @TodayIntake, N' parca / ', @TodayIntakeGramsMin, N' gr');

/* --- Guvenli kusak yetiyor mu -----------------------------------------------
   Tek olcum, iki adimi birden kapsiyor: 5a gram tabanini, 5b adet hedefini
   ayni havuzdan cekiyor. Yetmiyorsa kosu durmaz — 30 gunun otesine uzanir ve
   ne kadar uzandigini burada bir kez soyler.                                 */
DECLARE @IntakeSafeCount int, @IntakeSafeGrams decimal(18, 3);

SELECT @IntakeSafeCount = COUNT(*),
       @IntakeSafeGrams = ISNULL(SUM(f.PureGold), 0)
FROM Products p
CROSS APPLY (VALUES (p.NetWeight * CASE p.Purity
                                       WHEN  8 THEN 0.333 WHEN 10 THEN 0.417
                                       WHEN 14 THEN 0.585 WHEN 18 THEN 0.750
                                       WHEN 21 THEN 0.875 WHEN 22 THEN 0.916 WHEN 24 THEN 0.995
                                       ELSE 0 END)) f(PureGold)
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.SoldAt IS NULL
  AND p.PricingMode = 0 AND p.MetalType = 0
  AND p.Purity IS NOT NULL AND p.NetWeight IS NOT NULL
  AND p.Created >= DATEADD(day, -@IntakeSafeDays, @DayStart)
  AND p.Created <  @DayStart;

IF @IntakeSafeCount < @TodayIntake - @IntakeHaveCount
   OR @IntakeSafeGrams < @TodayIntakeGramsMin - @IntakeHaveGrams
    PRINT CONCAT(N'  UYARI: son ', @IntakeSafeDays, N' gunun taze stogu (',
                 @IntakeSafeCount, N' parca / ', @IntakeSafeGrams, N' gr) hedefi ',
                 N'karsilamiyor — eksik kadari daha eski stoktan alinacak ve o ',
                 N'parcalar stok yasi kovalarinda bir ust kovadan (0,30)''a kayar.');

/* --- 5a. Gram tabani -------------------------------------------------------
   Adaylar havuzun en agir @HeavyPoolSize parcasi; secim onlarin ICINDE hash
   ile. Duz "en agiri al" ayni bilezigi her gun yeniden "bugun geldi" diye
   gosterirdi — parca satilmadigi icin ertesi gun havuza geri duser.          */
DECLARE @HeavyPoolSize int = 12;

IF @IntakeHaveGrams < @TodayIntakeGramsMin
BEGIN
    DECLARE @GramsNeeded decimal(18, 3) = @TodayIntakeGramsMin - @IntakeHaveGrams;

    ;WITH heavyPool AS (
        SELECT TOP (@HeavyPoolSize) p.Id, f.PureGold
        FROM Products p
        CROSS APPLY (VALUES (p.NetWeight * CASE p.Purity
                                               WHEN  8 THEN 0.333 WHEN 10 THEN 0.417
                                               WHEN 14 THEN 0.585 WHEN 18 THEN 0.750
                                               WHEN 21 THEN 0.875 WHEN 22 THEN 0.916 WHEN 24 THEN 0.995
                                               ELSE 0 END)) f(PureGold)
        WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.SoldAt IS NULL
          AND p.PricingMode = 0 AND p.MetalType = 0
          AND p.Purity IS NOT NULL AND p.NetWeight IS NOT NULL
          AND p.Created <  @DayStart
          AND f.PureGold > 0
        /* Once guvenli kusagin agirlari; kusak tukendiginde disaridan, yine
           agirdan hafife. Burada YAS'a gore degil AGIRLIGA gore uzaniyoruz —
           bu adimin tek isi gram tabanini doldurmak, ve tabani karsilamak
           icin daha az parca tasimak daha az bozulma demek.                  */
        ORDER BY CASE WHEN p.Created >= DATEADD(day, -@IntakeSafeDays, @DayStart)
                      THEN 0 ELSE 1 END,
                 f.PureGold DESC, p.Id
    ), shuffled AS (
        SELECT Id, PureGold,
               ROW_NUMBER() OVER (
                   ORDER BY (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(Id AS varchar(20)), '|t1hv'))) & 0x7FFFFFFF)
               ) AS rn
        FROM heavyPool
    ), running AS (
        SELECT Id, rn, PureGold,
               SUM(PureGold) OVER (ORDER BY rn ROWS UNBOUNDED PRECEDING) AS cum
        FROM shuffled
    )
    /* Esigi asan satir da alinir; altinda kalmak karti hep hedefin biraz
       altinda birakirdi. Adet tavani burada da geciyor.                      */
    UPDATE p
    SET p.Created = TODATETIMEOFFSET(@WinEnd, @Tz)
    FROM Products p
    JOIN running r ON r.Id = p.Id
    WHERE r.cum - r.PureGold < @GramsNeeded
      AND r.rn <= @TodayIntakeMax - @IntakeHaveCount;

    /* PRINT @@ROWCOUNT'u sifirliyor — once degiskene al, sonra bas. */
    DECLARE @HeavyMoved int = @@ROWCOUNT;
    PRINT CONCAT(N'  5a gram tabani icin tasinan: ', @HeavyMoved, N' parca');

    IF @HeavyMoved = 0
        THROW 50106, N'DURDURULDU: tenant''in satilmamis gram-altin stogu yok, gram tabani karsilanamiyor.', 1;
END

/* --- 5b. Adet tamamlama ---------------------------------------------------
   5a'da tasinanlar artik Created >= @DayStart oldugu icin havuzdan kendiliginden
   dusuyor; burada yalnizca eksik adet kadari aliniyor.                       */
DECLARE @IntakeCountNow int = (
    SELECT COUNT(*) FROM Products
    WHERE TenantId = @TenantId AND IsDeleted = 0 AND SoldAt IS NULL
      AND Created >= @DayStart);

DECLARE @CountNeeded int = CASE WHEN @TodayIntake > @IntakeCountNow
                                THEN @TodayIntake - @IntakeCountNow ELSE 0 END;

IF @CountNeeded > 0
BEGIN
    ;WITH intakePool AS (
        SELECT TOP (@CountNeeded) p.Id
        FROM Products p
        WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.SoldAt IS NULL
          AND p.PricingMode = 0 AND p.MetalType = 0
          AND p.Purity IS NOT NULL AND p.NetWeight IS NOT NULL
          AND p.Created <  @DayStart
        /* Guvenli kusak once; disinda en TAZEDEN basla, cunku 30 gunun
           otesinde bir parcayi bugune cekmek onu bir ust kovadan (0,30)'a
           tasiyor — 35 gunluk bir parca (31,90)'dan cikar, 300 gunluk parca
           (181,-)'den. Ikisi de bir satir oynatir ama ikincisi "en uzun
           bekleyen" tarafini zayiflatir. Taze olan ucuz olandir.             */
        ORDER BY CASE WHEN p.Created >= DATEADD(day, -@IntakeSafeDays, @DayStart)
                      THEN 0 ELSE 1 END,
                 CASE WHEN p.Created >= DATEADD(day, -@IntakeSafeDays, @DayStart)
                      THEN 0 ELSE DATEDIFF(day, p.Created, @DayStart) END,
                 (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|t1in'))) & 0x7FFFFFFF)
    )
    UPDATE p
    SET p.Created = TODATETIMEOFFSET(@WinEnd, @Tz)
    FROM Products p JOIN intakePool q ON q.Id = p.Id;

    DECLARE @CountMoved int = @@ROWCOUNT;
    PRINT CONCAT(N'  5b adet icin tasinan: ', @CountMoved, N' parca');

    IF @CountMoved <> @CountNeeded
        THROW 50107, N'DURDURULDU: tenant''in satilmamis gram-altin stogu adet hedefini karsilamiyor.', 1;
END


/* Girislerin saatleri. Satislarla ayni pencere, ayri hash tuzu — ikisi ayni
   dakikaya yigilmasin.                                                       */
DECLARE @IntakeRows int = (
    SELECT COUNT(*) FROM Products
    WHERE TenantId = @TenantId AND IsDeleted = 0 AND SoldAt IS NULL
      AND Created >= @DayStart);

DECLARE @IntakeBucket int = CASE WHEN @IntakeRows > 0 AND @Span / @IntakeRows > 0
                                 THEN @Span / @IntakeRows ELSE 1 END;

;WITH intakeRows AS (
    SELECT p.Id,
           ROW_NUMBER() OVER (
               ORDER BY (CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|t1ih'))) & 0x7FFFFFFF)
           ) AS rn
    FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.SoldAt IS NULL
      AND p.Created >= @DayStart
)
/* Ayni '% @Span' korumasi (yukaridaki 3. adimdaki not) — @IntakeRows @Span'i
   asarsa @IntakeBucket 1'e duser ve toplam ofset pencereyi asip @Now'i gecebilir. */
UPDATE p
SET p.Created = TODATETIMEOFFSET(
        DATEADD(minute,
            (((t.rn - 1) * @IntakeBucket)
          + ((CHECKSUM(HASHBYTES('MD5', CONCAT(CAST(p.Id AS varchar(20)), '|t1ij'))) & 0x7FFFFFFF) % @IntakeBucket))
            % @Span,
            @Base), @Tz)
FROM Products p JOIN intakeRows t ON t.Id = p.Id;

PRINT CONCAT(N'Bugune yayilan stok girisi: ', @@ROWCOUNT);

/* --- 5b. LastModified'i Created'in gerisinde birakma ----------------------
   `Created`'i ileri tasimak, satirin eski `LastModified`'ini kendisinden once
   birakiyor: urun listesinde "olusturulmadan once guncellenmis" bir kayit
   cikiyor. Olculdu — ilk kosuda tam olarak tasidigimiz 22 satir bu duruma
   dustu. Girise cekilen parca zaten "bugun geldi" demek, o yuzden damgayi
   Created'a esitliyoruz; NULL olanlara dokunmuyoruz.                        */
UPDATE Products
SET LastModified = Created
WHERE TenantId = @TenantId AND IsDeleted = 0 AND SoldAt IS NULL
  AND Created >= @DayStart
  AND LastModified IS NOT NULL AND LastModified < Created;

PRINT CONCAT(N'LastModified duzeltilen: ', @@ROWCOUNT);

/* =============================================================================
   DEGISMEZLER — biri tutmazsa hicbir degisiklik kalmaz
   ========================================================================== */

IF (SELECT COUNT(*) FROM Products WHERE TenantId = @TenantId) <> @ProductCountBefore
    THROW 50110, N'DEGISMEZ: urun sayisi degisti.', 1;

IF (SELECT COUNT(*) FROM Products WHERE TenantId = @TenantId AND State = 4) <> @SoldCountBefore
    THROW 50111, N'DEGISMEZ: satilmis urun sayisi degisti.', 1;

IF (SELECT COUNT(*) FROM Products
    WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
      AND SoldAt >= @DayStart) <> @TodaySales
    THROW 50112, N'DEGISMEZ: bugunku satis sayisi hedefi tutmuyor.', 1;

/* Kartin kendi hesabiyla olculuyor: PureGrams yalnizca GramBased + Gold +
   Purity dolu satirlari topluyor, ayar katsayilari Karat.cs'teki tabloyla
   ayni. Adedin tutup gramin sifir cikmasi mumkun — kart "22 parca eklendi,
   0 gr" diye okunurdu, o yuzden olculen sey gram.                           */
DECLARE @IntakeFinalCount int, @IntakeFinalGrams decimal(18, 3);

SELECT @IntakeFinalCount = COUNT(*),
       @IntakeFinalGrams = ISNULL(SUM(p.NetWeight * CASE p.Purity
                                                        WHEN  8 THEN 0.333 WHEN 10 THEN 0.417
                                                        WHEN 14 THEN 0.585 WHEN 18 THEN 0.750
                                                        WHEN 21 THEN 0.875 WHEN 22 THEN 0.916 WHEN 24 THEN 0.995
                                                        ELSE 0 END), 0)
FROM Products p
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0
  AND p.Created >= @DayStart
  AND p.PricingMode = 0 AND p.MetalType = 0 AND p.Purity IS NOT NULL;

IF @IntakeFinalGrams < @TodayIntakeGramsMin
    THROW 50119, N'DEGISMEZ: bugun eklenen has altin gram tabaninin altinda.', 1;

IF @IntakeFinalCount < @TodayIntake OR @IntakeFinalCount > @TodayIntakeMax
    THROW 50120, N'DEGISMEZ: bugunku giris adedi hedef araliginin disinda.', 1;

/* Girise cekilen satirlarda LastModified, Created'in gerisinde kalmamali. */
IF EXISTS (SELECT 1 FROM Products
           WHERE TenantId = @TenantId AND IsDeleted = 0
             AND Created >= @DayStart
             AND LastModified IS NOT NULL AND LastModified < Created)
    THROW 50121, N'DEGISMEZ: bugun giris yapan satirda LastModified < Created.', 1;

/* Gunun ust sinirini ayrica kontrol etmeye gerek yok: pencerenin tavani
   @Latest ya da 19:00 yerel (16:00 UTC), ikisi de bugunun UTC gunu icinde. */
IF EXISTS (SELECT 1 FROM Products
           WHERE TenantId = @TenantId AND (SoldAt > @Now OR Created > @Now))
    THROW 50113, N'DEGISMEZ: geleceye tarihli satir var.', 1;

IF EXISTS (SELECT 1 FROM Products
           WHERE TenantId = @TenantId AND SoldAt IS NOT NULL AND SoldAt < Created)
    THROW 50114, N'DEGISMEZ: SoldAt, Created''dan once.', 1;

/* Yalnizca bu iki yon tutarsizlik sayilir — 01-anonymize (50017/50018) ve
   CloneWriter ayni dar formu kullaniyor. "State <> 4 ise SoldAt bos olmali"
   YANLIS olurdu: satilmis bir urun copune atilinca State 4'ten 3'e (Deleted)
   geciyor ama satis bilgisi duruyor; GetSalesReportQuery bunu acikca istiyor
   ("filtering on state would erase last March's sale"). Tenant 1'de bu sekilde
   352 mesru satir var ve genis form butun kosuyu geri aliyordu.              */
IF EXISTS (SELECT 1 FROM Products
           WHERE TenantId = @TenantId
             AND ((State = 4 AND SoldAt IS NULL) OR (State = 1 AND SoldAt IS NOT NULL)))
    THROW 50115, N'DEGISMEZ: State ile SoldAt tutarsiz.', 1;

/* Bugune atanan her satici gercekten tenant 1'in kullanicisi olmali. */
IF EXISTS (
    SELECT 1 FROM Products p
    WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
      AND p.SoldAt >= @DayStart
      AND NOT EXISTS (SELECT 1 FROM AspNetUsers u
                      WHERE u.Id = p.SoldByUserId AND u.TenantId = @TenantId))
    THROW 50116, N'DEGISMEZ: bugunun saticisi tenant 1 kullanicisi degil.', 1;

/* Kart formuna (GramBased+Gold+Purity+NetWeight) uyan hicbir bugunku satis
   muhursuz kalmamali — kalirsa "adet dolu, gram sifir" karti geri gelir. */
IF EXISTS (SELECT 1 FROM Products
           WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
             AND SoldAt >= @DayStart
             AND PricingMode = 0 AND MetalType = 0 AND Purity IS NOT NULL AND NetWeight IS NOT NULL
             AND SoldFineValue IS NULL)
    THROW 50122, N'DEGISMEZ: bugunku satisin has altin muhru eksik.', 1;

/* "En cok satan kisi (Bugun)" karti berabere kalmamali: ust sirada tek kisi. */
IF @SellerCount > 1 AND (
    SELECT COUNT(*) FROM (
        SELECT TOP (1) WITH TIES COUNT(*) AS c
        FROM Products
        WHERE TenantId = @TenantId AND IsDeleted = 0 AND State = 4
          AND SoldAt >= @DayStart
        GROUP BY SoldByUserId
        ORDER BY COUNT(*) DESC
    ) x) > 1
    THROW 50117, N'DEGISMEZ: bugunun en cok satan kisisi berabere.', 1;

COMMIT TRANSACTION;

DROP TABLE #Sellers;

PRINT N'';
PRINT N'--- Bugunun satislari (yerel saat) ---';

SELECT CONVERT(varchar(5), SWITCHOFFSET(p.SoldAt, @Tz), 108) AS Saat,
       p.SoldByUserFullName                                  AS Satici,
       c.Name                                                AS Kategori,
       CAST(p.NetWeight AS decimal(10, 2))                   AS Gram,
       p.ProductName                                         AS Urun
FROM Products p
JOIN Categories c ON c.Id = p.CategoryId
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
  AND p.SoldAt >= @DayStart
ORDER BY p.SoldAt;

PRINT N'';
PRINT N'--- Satici kirilimi (bugun) ---';

SELECT p.SoldByUserFullName                     AS Satici,
       COUNT(*)                                 AS Adet,
       CAST(SUM(p.NetWeight) AS decimal(10, 2)) AS ToplamGram
FROM Products p
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
  AND p.SoldAt >= @DayStart
GROUP BY p.SoldByUserFullName
ORDER BY COUNT(*) DESC, SUM(p.NetWeight) DESC;

PRINT N'';
PRINT N'--- Bugunun ozeti (nabiz kartlari bunu gosterecek) ---';

SELECT N'Satilan' AS Kalem,
       COUNT(*)   AS Adet,
       CAST(SUM(p.NetWeight * CASE p.Purity
                                  WHEN  8 THEN 0.333 WHEN 10 THEN 0.417
                                  WHEN 14 THEN 0.585 WHEN 18 THEN 0.750
                                  WHEN 21 THEN 0.875 WHEN 22 THEN 0.916 WHEN 24 THEN 0.995
                                  ELSE 0 END) AS decimal(10, 2)) AS HasAltinGr
FROM Products p
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.State = 4
  AND p.SoldAt >= @DayStart
  AND p.PricingMode = 0 AND p.MetalType = 0 AND p.Purity IS NOT NULL
UNION ALL
SELECT N'Eklenen',
       COUNT(*),
       CAST(SUM(p.NetWeight * CASE p.Purity
                                  WHEN  8 THEN 0.333 WHEN 10 THEN 0.417
                                  WHEN 14 THEN 0.585 WHEN 18 THEN 0.750
                                  WHEN 21 THEN 0.875 WHEN 22 THEN 0.916 WHEN 24 THEN 0.995
                                  ELSE 0 END) AS decimal(10, 2))
FROM Products p
WHERE p.TenantId = @TenantId AND p.IsDeleted = 0
  AND p.Created >= @DayStart
  AND p.PricingMode = 0 AND p.MetalType = 0 AND p.Purity IS NOT NULL;
