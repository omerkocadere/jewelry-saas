/* =============================================================================
   HAS altin kurunu 7000 TL'ye sabitler. Karlilik testleri icin.
   -----------------------------------------------------------------------------
   Alis = satis: senaryolar tek bir "HAS 7.000" varsayiyor. Metal gram kuru
   okuma yolunda BuyingPrice'tan geliyor, hurdanin standart alis degeri de ayni
   taraftan; iki tarafi ayirmak elle dogrulamayi imkansiz kilardi.

   NEDEN 10 SATIR, 1 DEGIL. Okuma yolu her parite icin son 10 satiri aliyor:
   1. satir gecerli kur, 2-10 anomali tabani. Tek satir yazarsan taban eski
   6.627'lik satirlardan kurulur, 7.000 %5,6 sapar, esik %5 -- deger "Anomalous"
   damgasi yiyip REDDEDILIR ve ekranda "altin kuru yok" yazar.
   On satir yazinca eskiler pencereden dusuyor, silmeye gerek kalmiyor.

   TAZELIK. Satirlar MaxRateAgeMinutes kadar gecerli: Development'ta 1440 dk
   (24 saat). Ertesi gun tekrar kos.

   Baska pariteye dokunmaz, tenant'a dokunmaz (kurlar global).
   ========================================================================== */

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


/* Senaryo 2 icin: 14 ayar hurdanin ALIS milyemi 0,570 olmali.
   Ekrandan da yapilir (/admin/valuation-settings). SQL ile: */
-- UPDATE TenantScrapRates SET BuyFineness = 0.5700 WHERE TenantId = 1 AND Purity = 14;


/* Kontrol: */
-- SELECT TOP 12 CurrencyCode, BuyingPrice, SellingPrice, QueryDate
-- FROM ExchangeRates WHERE CurrencyCode = 'HAS_ALTIN' ORDER BY QueryDate DESC, Id DESC;
