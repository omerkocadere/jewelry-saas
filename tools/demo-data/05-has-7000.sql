/* =============================================================================
   Karlilik testleri icin sabit rakamlar: HAS altin kuru 7000 TL, tenant 1'de
   14 ayar hurda ve ceyrek carpanlari.
   -----------------------------------------------------------------------------
   KUR. Alis = satis: senaryolar tek bir "HAS 7.000" varsayiyor. Metal gram kuru
   okuma yolunda BuyingPrice'tan geliyor, hurdanin standart alis degeri de ayni
   taraftan; iki tarafi ayirmak elle dogrulamayi imkansiz kilardi.

   NEDEN 10 SATIR, 1 DEGIL. Okuma yolu her parite icin son 10 satiri aliyor:
   1. satir gecerli kur, 2-10 anomali tabani. Tek satir yazarsan taban eski
   6.627'lik satirlardan kurulur, 7.000 %5,6 sapar, esik %5 -- deger "Anomalous"
   damgasi yiyip REDDEDILIR ve ekranda "altin kuru yok" yazar.
   On satir yazinca eskiler pencereden dusuyor, silmeye gerek kalmiyor.

   TAZELIK. Satirlar MaxRateAgeMinutes kadar gecerli: Development'ta 1440 dk
   (24 saat). Ertesi gun tekrar kos. Kurlar global; baska pariteye dokunmaz.

   HURDA (tenant 1, 14 ayar): alis 0,5700 / satis 0,5850 / has 0,5700.
   Senaryo: 2,60 gr 14 ayar hurdayi fis 0,570 x 2,60 = 1,482 has sayar; alis
   fiyati 0,570 x 2,60 x 7.000 = 10.374 TL.

   SARRAFIYE (tenant 1, eski ve yeni ceyrek): alis 1,585 / has 1,605 /
   satis 1,625 has gram. 7.000'den satis 11.375 TL, alis 11.095 TL; satilan her
   ceyrek 0,020 has kazandirir. Ekrandan da girilir (Urunler > Sarrafiye).

   Iki ayar tablosu da onbellekte (TenantRateSheet, surumlu anahtar; bellekte en fazla 10 dk).
   Dogrudan SQL ile yazmak surumu artirmaz: ekran eski rakamlari API yeniden baslayana,
   ayarlar ekrandan bir kez kaydedilene ya da 10 dk dolana kadar gosterir.

   TEKRAR CALISTIRILABILIR. Kur satirlari eklenir (eskiler pencereden duser),
   ayar satirlari varsa guncellenir, yoksa eklenir.

   Calistirma (-I sart: filtreli index'ler var):
     sqlcmd -S <sunucu> -d KuyumSmartTest -U <kullanici> -P <sifre> -C -I -b -i tools/demo-data/05-has-7000.sql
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

/* Ceyrek katalog satirlari GoldCoinSeeder'dan gelir: backend bir kez acilmis olmali. */
IF (SELECT COUNT(*) FROM GoldCoins WHERE Code IN (N'CEYREK_ESKI', N'CEYREK_YENI')) <> 2
BEGIN
    RAISERROR (N'DURDURULDU: ceyrek katalog satirlari yok - once backend''i bir kez calistir.', 16, 1);
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    /* --- HAS altin 7000 ------------------------------------------------------ */
    INSERT INTO ExchangeRates (Provider, CurrencyCode, SourceSymbol, BuyingPrice, SellingPrice, RateDate, QueryDate)
    VALUES
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -9, SYSDATETIMEOFFSET()), DATEADD(second, -9, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -8, SYSDATETIMEOFFSET()), DATEADD(second, -8, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -7, SYSDATETIMEOFFSET()), DATEADD(second, -7, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -6, SYSDATETIMEOFFSET()), DATEADD(second, -6, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -5, SYSDATETIMEOFFSET()), DATEADD(second, -5, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -4, SYSDATETIMEOFFSET()), DATEADD(second, -4, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -3, SYSDATETIMEOFFSET()), DATEADD(second, -3, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -2, SYSDATETIMEOFFSET()), DATEADD(second, -2, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000, DATEADD(second, -1, SYSDATETIMEOFFSET()), DATEADD(second, -1, SYSDATETIMEOFFSET())),
        (1, 'HAS_ALTIN', 'ALTIN', 7000.000, 7000.000,                    SYSDATETIMEOFFSET(),                     SYSDATETIMEOFFSET());

    /* --- 14 ayar altin ------------------------------------------------------- */
    UPDATE TenantGoldRates
    SET BuyFineness = 0.5700, SellFineness = 0.5850, PureFineness = 0.5700, LastModified = @Now
    WHERE TenantId = @TenantId AND Purity = 14;

    INSERT INTO TenantGoldRates (TenantId, Purity, BuyFineness, SellFineness, PureFineness, Created)
    SELECT @TenantId, 14, 0.5700, 0.5850, 0.5700, @Now
    WHERE NOT EXISTS (SELECT 1 FROM TenantGoldRates WHERE TenantId = @TenantId AND Purity = 14);

    /* --- Ceyrek, eski ve yeni ------------------------------------------------ */
    UPDATE r
    SET BuyPureGoldGrams = 1.585, PureGoldGrams = 1.605, SellPureGoldGrams = 1.625, LastModified = @Now
    FROM TenantCoinRates AS r
    INNER JOIN GoldCoins AS c ON c.Id = r.GoldCoinId
    WHERE r.TenantId = @TenantId AND c.Code IN (N'CEYREK_ESKI', N'CEYREK_YENI');

    INSERT INTO TenantCoinRates (TenantId, GoldCoinId, PureGoldGrams, BuyPureGoldGrams, SellPureGoldGrams, Created)
    SELECT @TenantId, c.Id, 1.605, 1.585, 1.625, @Now
    FROM GoldCoins AS c
    WHERE c.Code IN (N'CEYREK_ESKI', N'CEYREK_YENI')
      AND NOT EXISTS (SELECT 1 FROM TenantCoinRates AS r WHERE r.TenantId = @TenantId AND r.GoldCoinId = c.Id);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

/* --- Kontrol ------------------------------------------------------------------ */
SELECT TOP 3 CurrencyCode, BuyingPrice, SellingPrice, QueryDate
FROM ExchangeRates WHERE CurrencyCode = 'HAS_ALTIN' ORDER BY QueryDate DESC, Id DESC;

SELECT Purity, BuyFineness, SellFineness, PureFineness
FROM TenantGoldRates WHERE TenantId = @TenantId AND Purity = 14;

SELECT c.Code, r.BuyPureGoldGrams, r.PureGoldGrams, r.SellPureGoldGrams
FROM TenantCoinRates AS r INNER JOIN GoldCoins AS c ON c.Id = r.GoldCoinId
WHERE r.TenantId = @TenantId AND c.Code IN (N'CEYREK_ESKI', N'CEYREK_YENI')
ORDER BY c.Code;
