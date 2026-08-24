/* =============================================================================
   Test DB — ExchangeRates tablosunu doldurur.
   -----------------------------------------------------------------------------
   NE ICIN. Tabloyu dolduracak saglayici API'si henuz yok. Bos tabloyla urun
   fiyatlama, degerleme ve POS "altin kuru yok" ile duser; yani sifirdan kurulan
   bir test veritabani, bu script kosulmadan calismaz.

   NEDEN TEK SATIR DEGIL 10. Okuma yolu son N satiri (SnapshotRowsPerPair,
   varsayilan 10) alip anomali tabanini ONLARDAN kuruyor. Tabloda onceki bir
   beslemeden kalma, baska fiyat seviyesinde satirlar varsa yeni deger
   "Anomalous" damgasi yiyip REDDEDILIYOR - ve dogru davranis bu. Tabani bastan
   doldurmak, hicbir seyi bozuk olmayan bir makinede on dakika hata aramayi
   onler.

   TAZELIK. Okuma yolu QueryDate >= now - AnomalyWindowMinutes filtreliyor
   (appsettings.Development.json'da 1440 dk = 24 saat). Yani bu script'in yazdigi
   satirlar bir GUN gecerli; ertesi gun tekrar kos. Surekli taze kalmasi gereken
   senaryoda backend'in dev beslemesi var: ExchangeRate:UseDevFeed (Development'ta
   acik) dakikada bir ayni degerleri yaziyor. Bu script onun yerine gecmez,
   ONUNDEN gider: veritabani yeni kuruldugunda backend daha ayakta olmayabilir.

   FIYATLAR GERCEK. 2026-05-22T05:41Z Harem yakalamasi. Ons/gram donusumu
   ONCEDEN yapildi (asagidaki nota bak) - kolon (18,3), degerler o hassasiyette.

   TENANT YOK. Kurlar global; bu tabloda TenantId kolonu yok, hicbir tenant'a
   dokunulmaz.

   TEKRAR CALISTIRILABILIR. Satir siler, sonra yazar (asagida @Purge).
   ========================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

/* --- Bariyer: yanlis veritabanina yazma ------------------------------------
   run-seed-exchange-rates.ps1 baglanti dizesindeki Database adini ayrica
   dogruluyor. Ikisi birden degismedikce yanlis hedefe gidilmez. */
DECLARE @Db sysname = DB_NAME();  /* RAISERROR argumana fonksiyon cagrisi kabul etmiyor. */

IF @Db <> N'KuyumSmartTest'
BEGIN
    RAISERROR (N'DURDURULDU: bu script yalnizca KuyumSmartTest icin. Bagli olunan veritabani: %s', 16, 1, @Db);
    RETURN;
END;

/* Kac satir yazilacak: SnapshotRowsPerPair kadar. Buyutmenin faydasi yok,
   kucultmek anomali tabanini eksik birakir. */
DECLARE @Rows int = 10;

/* Ayni parite icin eski satirlari once temizle. Tabanin TAMAMI bu kosudan
   gelsin diye: kalanlar baska fiyat seviyesindeyse yeni degerler reddedilir. */
DECLARE @Purge bit = 1;

DECLARE @Provider int = 1;  /* Provider.Harem */
DECLARE @Now datetimeoffset(7) = SYSDATETIMEOFFSET();

/* CurrencyCode kolonu STRING olarak saklaniyor (HasConversion<string>), int degil.
   20 karakter, tabloyla ayni: sarrafiye kodlari paritelerden uzun - BESIBIRLIK_YENI on bes harf.
   Dar birakilirsa SQL kesmez, "String or binary data would be truncated" ile duser. */
DECLARE @Rates TABLE (
    CurrencyCode nvarchar(20) NOT NULL PRIMARY KEY,
    BuyingPrice  decimal(18, 3) NOT NULL,
    SellingPrice decimal(18, 3) NOT NULL
);

/* -----------------------------------------------------------------------------
   BIRIMLER. Besleme birim karistiriyor ve hata sessiz:

     ALTIN / GUMTRY   Turk piyasasi, GRAM basina  -> oldugu gibi
     XAUUSD / XAUEUR  ONS basina (troy)           -> 31.1034768'e BOLUNDU

   ExchangeRate.BuyingPrice geri okundugunda dogrudan gram kuru sayiliyor; ons
   degeri ham konsaydi her gram fiyati 31 KAT yuksek cikardi ve yine fiyat gibi
   gorunurdu. Donusum dogrulamasi, beslemenin kendi caprazi ile:
       145.395 (USD/gram) x 45.619 (USDTRY) = 6632.78  ~ ALTIN 6627.34  OK

   GUMUS AYRIKSI. XAGUSD (ons -> 2.448/gram) beslemenin kendi
   GUMTRY/USDTRY'siyle UYUSMUYOR; GUMUSD (2.3193/gram) dort hanede tutuyor.
   Gram kotasi kullanildi:
       2.319 x 45.619 = 105.79  ~ GUMTRY 105.810  OK

   XAG_EUR beslemede HIC yok, GUMUSD / EURUSD ile turetildi. Eksik birakmak
   asagida "gumus kuru yok" diye okunurdu - farkli ve yanlis bir cevap.
   -------------------------------------------------------------------------- */
INSERT INTO @Rates (CurrencyCode, BuyingPrice, SellingPrice)
VALUES
    (N'HAS_ALTIN', 6627.340, 6667.350), -- ALTIN,   "has fiyati" TRY/gram
    (N'HAS_USD',  145.275,  145.753),   -- USDPURE, USD/gram (XAUUSD DEGIL: o ons)
    (N'HAS_EUR',  125.291,  125.469),   -- PAREUR,  EUR/gram (XAUEUR ons, EURKG kilo)

    /* KULCE. Has DEGIL: basilmis gram altin (24 ayar) ayri bir urun, Harem'de
       ayri sembol ve ayri makas. Alisi has'in altinda, satisi ustunde - has'tan
       fiyatlamak kuyumcuya iki yonde de kaybettiriyordu. Sadece TL; baska para
       birimindeki fis capraz kurdan cevrilir, sarrafiyede oldugu gibi. */
    (N'GRAM_ALTIN', 6594.180, 6687.450), -- KULCEALTIN, TRY/gram

    /* AYAR22 / AYAR14. Bitmis taki fiyati, hurda DEGIL - kuyumcunun kendi
       milyemi hurdada gecerliligini koruyor (04 numarali script). Bunlar
       24 ayarin yaninda ikinci ve ucuncu gram-altin katmani: carpan yok,
       saglayici dogrudan bu ayarda kote ediyor. */
    (N'AYAR_22', 6028.550, 6313.750), -- AYAR22, TRY/gram
    (N'AYAR_14', 3621.110, 4833.620), -- AYAR14, TRY/gram

    (N'GUMUS_TL',  105.810,  114.993),   -- GUMTRY, TRY/gram
    (N'XAG_USD',    2.319,    2.514),   -- GUMUSD, USD/gram (XAGUSD DEGIL)
    (N'XAG_EUR',    2.000,    2.164),   -- turetildi: GUMUSD / EURUSD
    (N'USD_TRY',   45.619,   45.744),
    (N'EUR_TRY',   52.896,   53.140),
    (N'EUR_USD',    1.160,    1.162),

    /* -------------------------------------------------------------------------
       SARRAFIYE. Ayni yakalamanin SARRAFIYE satirlari, TL/adet.

       BIRIM YOK, DONUSUM YOK. Bir ceyrek bir ceyrektir; fiyati oldugu gibi
       yaziliyor. Gramindan hesaplanmiyor - piyasa basilmis altini icindeki
       altindan pahaliya isler ve o fark her sarrafiyede farklidir.

       ISIMLER BIZIM. Harem tam'a TEK, besibirlige ATA5 diyor ve gremseyi fazla
       e ile yaziyor; cevirisi HaremFeedMapper'da. Buradaki adlar katalogla
       ayni olmali, yoksa satir hicbir sarrafiyeye baglanmaz.

       ESKI/YENI AYRI. Piyasa ikisini ayri fiyatliyor - ceyrekte 113 TL fark.
       Ayni yazilirsa tezgahtaki her sarrafiye yanlis fiyattan gecer.

       RESAT ve HAMIT YOK. Harem onlari kote etmiyor; kalici olarak elle
       fiyatlaniyorlar. Buraya uydurma bir satir koymak, olmayan bir kotasyonu
       varmis gibi gostermek olurdu.
       ---------------------------------------------------------------------- */
    (N'CEYREK_ESKI',      10690.000,  10806.000),
    (N'CEYREK_YENI',      10803.000,  10900.000),
    (N'YARIM_ESKI',       21207.000,  21446.000),
    (N'YARIM_YENI',       21605.000,  21793.000),
    (N'TAM_ESKI',         42514.000,  42858.000),   -- Harem: TEK_ESKI
    (N'TAM_YENI',         43078.000,  43445.000),   -- Harem: TEK_YENI
    (N'ATA_ESKI',         43840.000,  44225.000),
    (N'ATA_YENI',         44204.000,  44579.000),
    (N'GREMSE_ESKI',     106037.000, 107396.000),   -- Harem: GREMESE_ESKI
    (N'GREMSE_YENI',     107363.000, 108729.000),
    (N'BESIBIRLIK_ESKI', 219364.000, 221743.000),   -- Harem: ATA5_ESKI
    (N'BESIBIRLIK_YENI', 220027.000, 223410.000);

BEGIN TRY
    BEGIN TRANSACTION;

    IF @Purge = 1
    BEGIN
        DELETE er
        FROM ExchangeRates AS er
        WHERE er.Provider = @Provider
          AND er.CurrencyCode IN (SELECT CurrencyCode FROM @Rates);
    END;

    /* Her parite icin @Rows satir. Fiyatlar arasinda +-%0.2'lik kucuk bir
       dalgalanma var: ekranda donmus bir rakam gorulurse beslemenin durdugu
       anlasilsin diye. Anomali esigi %5, cok uzaginda.
       RAND()/NEWID() yok - satir numarasinin sinusu, yani tekrar kosunca ayni. */
    ;WITH Seq AS (
        SELECT TOP (@Rows) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS n
        FROM sys.all_objects
    )
    INSERT INTO ExchangeRates (Provider, CurrencyCode, BuyingPrice, SellingPrice, RateDate, QueryDate)
    SELECT
        @Provider,
        r.CurrencyCode,
        CAST(r.BuyingPrice  * (1 + 0.002 * SIN(s.n / 6.0)) AS decimal(18, 3)),
        CAST(r.SellingPrice * (1 + 0.002 * SIN(s.n / 6.0)) AS decimal(18, 3)),
        /* Yakalamanin kendi zaman damgasi aylar oncesine ait; oldugu gibi
           yazilsa "sessizlesmis saglayici" diye okunurdu. Her iki tarih de simdi:
           satir gercekten iddia ettigi kadar taze.
           Satirlar arasinda saniye farki var ki (QueryDate, Id) siralamasi
           belirgin olsun. */
        DATEADD(second, s.n - @Rows, @Now),
        DATEADD(second, s.n - @Rows, @Now)
    FROM @Rates AS r
    CROSS JOIN Seq AS s;

    /* --- Degismezler --------------------------------------------------------
       Tutmazsa hicbir sey yazilmaz. */
    DECLARE @Written int = (
        SELECT COUNT(*)
        FROM ExchangeRates
        WHERE Provider = @Provider
          AND QueryDate >= DATEADD(minute, -1, @Now)
    );

    IF @Written <> (SELECT COUNT(*) FROM @Rates) * @Rows
    BEGIN
        RAISERROR (N'Beklenen satir sayisi yazilmadi (%d).', 16, 1, @Written);
    END;

    /* @Rates icindeki her sembol yazilmali: eksik kalan biri asagida
       "saglayici coktu" diye okunur, "bu dosyada bosluk var" diye degil. */
    IF EXISTS (
        SELECT 1 FROM @Rates AS r
        WHERE NOT EXISTS (
            SELECT 1 FROM ExchangeRates AS er
            WHERE er.Provider = @Provider AND er.CurrencyCode = r.CurrencyCode
        )
    )
    BEGIN
        RAISERROR (N'En az bir parite yazilamadi.', 16, 1);
    END;

    COMMIT TRANSACTION;

    SELECT
        er.CurrencyCode                          AS [Parite],
        CAST(MAX(er.BuyingPrice) AS varchar(20)) AS [Alis],
        CAST(MAX(er.SellingPrice) AS varchar(20)) AS [Satis],
        CAST(COUNT(*) AS varchar(6))             AS [Satir]
    FROM ExchangeRates AS er
    WHERE er.Provider = @Provider
      AND er.QueryDate >= DATEADD(minute, -1, @Now)
    GROUP BY er.CurrencyCode
    ORDER BY er.CurrencyCode;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
