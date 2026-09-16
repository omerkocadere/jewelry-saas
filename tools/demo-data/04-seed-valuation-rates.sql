/* =============================================================================
   Test DB — TenantScrapRates tablosunu doldurur (hurda milyemi).
   -----------------------------------------------------------------------------
   NE ICIN. Bu tablo bostken degerleme motoru hurdayi NOMINAL ayarindan
   fiyatliyor: alis ile satis ayni rakam, marj sifir. Kod dogru, girilmemis olan
   veri.

   SARRAFIYE BURADA YOK, OLMASI DA GEREKMIYOR. Sarrafiye artik kendi has
   carpanlarindan fiyatlaniyor (TenantCoinRates) ve satir yoksa katalogdaki
   piyasa carpanindan islem gorur: ceyrek 1,605 has, alis da satis da ayni.
   Yani sarrafiye tarafinin demo verisine ihtiyaci yok.

   RAKAMLAR YER TUTUCU - piyasa verisi DEGIL.
   Harem hurda fiyati YAYINLAMIYOR; tahtasindaki AYAR22 / AYAR14 satirlari
   sarrafiyenin ve kulcenin yaninda duruyor ve hurdayi degil baska bir seyi
   (isleme dahil taki) fiyatliyor. Bunlari hurda diye okumak, kuyumcuya hurdayi
   taki fiyatindan sattirirdi. O yuzden asagidaki milyemler makul, kendi icinde
   tutarli demo degerleridir; kuyumcunun kendi rakamlari geldiginde tek ekrandan
   uzerine yazilir: /admin/valuation-settings.

   SATIS MILYEMI NOMINALE ESIT birakildi. Hurdayi hurda olarak satarken ayarindan
   satmak olagan olan; iscilik barkodlu urunun kendi fiyatlamasinda.

   HAS MILYEMI ALIS MILYEMINE ESIT yazilir. Fisin kari giren ile cikanin has
   farki, yani kari olcen rakam bu. Alisa esitken alinan hurda tam odendigi
   kadar has yazar: kar sifir, kimsenin girmedigi bir rakam kar gorunmez.
   Kuyumcu kendi has milyemini ekrandan yukseltince fark oradan dogar.

   NOMINALE ESIT SATIR YAZILMAZ - ama buradaki satirlarin ALIS tarafi farkli
   oldugu icin hepsi anlamli. (Uygulamanin kaydetme yolu iki tarafi da nominale
   esit satirlari silip atiyor.)

   TENANT. Kurlar globaldi, bunlar degil. Varsayilan hedef @TenantId = 1.

   TEKRAR CALISTIRILABILIR. Hedef tenant'in satirlarini siler, sonra yazar.
   ========================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

/* --- Bariyer: yanlis veritabanina yazma ------------------------------------ */
DECLARE @Db sysname = DB_NAME();  /* RAISERROR argumana fonksiyon cagrisi kabul etmiyor. */

IF @Db <> N'KuyumSmartTest'
BEGIN
    RAISERROR (N'DURDURULDU: bu script yalnizca KuyumSmartTest icin. Bagli olunan veritabani: %s', 16, 1, @Db);
    RETURN;
END;

DECLARE @TenantId int = 1;
DECLARE @Now datetimeoffset(7) = SYSDATETIMEOFFSET();

IF NOT EXISTS (SELECT 1 FROM Tenants WHERE Id = @TenantId)
BEGIN
    RAISERROR (N'DURDURULDU: %d numarali tenant yok.', 16, 1, @TenantId);
    RETURN;
END;

/* -----------------------------------------------------------------------------
   Purity kolonu Karat enum'unun sayisal degeri (8..24 altin, 800..999 gumus) -
   Karat.cs ile ayni. Dusuk ayarda iskonto daha genis: rafinasyon kaybi ve
   karisim riski orada buyuk.
   -------------------------------------------------------------------------- */
DECLARE @Scrap TABLE (
    Purity       int NOT NULL PRIMARY KEY,
    BuyFineness  decimal(6, 4) NOT NULL,
    SellFineness decimal(6, 4) NOT NULL,
    Label        nvarchar(20) NOT NULL
);

/* PureFineness kolonunun tabloda DEFAULT 0 kisiti var: INSERT'te yazilmazsa
   sifir gider ve hurda hicbir has yazmaz. Bu yuzden asagida ACIKCA yazilir. */

INSERT INTO @Scrap (Purity, BuyFineness, SellFineness, Label)
VALUES
    (  8, 0.3000, 0.3330, N'8K'),
    ( 10, 0.3800, 0.4170, N'10K'),
    ( 14, 0.5450, 0.5850, N'14K'),
    ( 18, 0.7150, 0.7500, N'18K'),
    ( 21, 0.8450, 0.8750, N'21K'),
    ( 22, 0.8900, 0.9160, N'22K'),
    ( 24, 0.9850, 0.9990, N'24K'),
    (800, 0.7400, 0.8000, N'800 gumus'),
    (835, 0.7750, 0.8350, N'835 gumus'),
    (925, 0.8600, 0.9250, N'925 gumus'),
    (999, 0.9400, 0.9990, N'999 gumus');

BEGIN TRY
    BEGIN TRANSACTION;

    DELETE FROM TenantScrapRates WHERE TenantId = @TenantId;

    INSERT INTO TenantScrapRates (TenantId, Purity, BuyFineness, SellFineness, PureFineness, Created, CreatedBy)
    SELECT @TenantId, s.Purity, s.BuyFineness, s.SellFineness, s.BuyFineness, @Now, NULL
    FROM @Scrap AS s;

    /* --- Degismezler --------------------------------------------------------
       Tutmazsa hicbir sey yazilmaz. */
    DECLARE @Written int = (SELECT COUNT(*) FROM TenantScrapRates WHERE TenantId = @TenantId);

    IF @Written <> (SELECT COUNT(*) FROM @Scrap)
        RAISERROR (N'Hurda milyemi satir sayisi tutmadi (%d).', 16, 1, @Written);

    IF EXISTS (SELECT 1 FROM @Scrap WHERE BuyFineness >= SellFineness)
        RAISERROR (N'Bir ayarda alis milyemi satis milyemine esit veya ondan buyuk - marj ters.', 16, 1);

    /* Dusuk ayar daha ucuza alinmali. Siralama bozuksa bir satir yanlis
       yazilmistir ve fiyat listesi gozle bakinca dogru gorunur. */
    IF EXISTS (
        SELECT 1 FROM @Scrap a JOIN @Scrap b ON b.Purity > a.Purity
        WHERE a.Purity <= 24 AND b.Purity <= 24 AND a.BuyFineness >= b.BuyFineness
    )
        RAISERROR (N'Altin hurda alis milyemleri ayara gore artan sirada degil.', 16, 1);

    IF EXISTS (
        SELECT 1 FROM @Scrap a JOIN @Scrap b ON b.Purity > a.Purity
        WHERE a.Purity > 24 AND a.BuyFineness >= b.BuyFineness
    )
        RAISERROR (N'Gumus hurda alis milyemleri ayara gore artan sirada degil.', 16, 1);

    COMMIT TRANSACTION;

    /* --- Ne oldu ------------------------------------------------------------
       100 gram uzerinden canli kurla: milyem farkinin ne demek oldugu tek
       bakista. Gumus altin kuruyla fiyatlanmaz, o yuzden listede yok. */
    DECLARE @Gram decimal(18, 3) = (
        SELECT TOP 1 BuyingPrice FROM ExchangeRates
        WHERE CurrencyCode = 'HAS_ALTIN' ORDER BY QueryDate DESC, Id DESC
    );

    IF @Gram IS NULL
    BEGIN
        SELECT N'Gram altin kuru yok - once 03-seed-exchange-rates.sql kos.' AS [Uyari];
    END
    ELSE
    BEGIN
        SELECT
            s.Label                                                                  AS [Hurda 100 gr],
            CAST(CAST(100 * s.BuyFineness  * @Gram AS decimal(18, 2)) AS varchar(20)) AS [Alis],
            CAST(CAST(100 * s.SellFineness * @Gram AS decimal(18, 2)) AS varchar(20)) AS [Satis],
            CAST(CAST(100 * (s.SellFineness - s.BuyFineness) * @Gram AS decimal(18, 2)) AS varchar(20)) AS [Marj]
        FROM @Scrap AS s
        WHERE s.Purity <= 24
        ORDER BY s.Purity;
    END;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
