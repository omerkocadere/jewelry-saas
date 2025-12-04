-- Altın Kaynak ve Harem'in son altın alış fiyatlarını karşılaştırır
-- Eğer fark 20'den fazla ise tüm kurlar 0, değilse Harem'in tüm para birimi değerlerini döndürür
WITH LatestRates AS (
    SELECT 
        Source,
        CurrencyCode,
        CurrencyName,
        BuyingPrice,
        SellingPrice,
        RateDate,
        QueryDate,
        ROW_NUMBER() OVER (PARTITION BY Source, CurrencyCode ORDER BY QueryDate DESC) AS RowNum
    FROM Rates
    WHERE CurrencyCode IN ('XAU', 'XAG', 'USD', 'EUR')
),
PriceCheck AS (
    SELECT 
        ABS(Harem_XAU.BuyingPrice - AltinKaynak_XAU.BuyingPrice) AS PriceDiff,
        Harem_XAU.QueryDate AS QueryDate,
        CASE 
            WHEN ABS(Harem_XAU.BuyingPrice - AltinKaynak_XAU.BuyingPrice) > 20 THEN 1
            WHEN DATEDIFF(MINUTE, Harem_XAU.QueryDate, GETUTCDATE()) > 15 THEN 1
            ELSE 0
        END AS ShouldZeroOut
    FROM LatestRates Harem_XAU
    LEFT JOIN LatestRates AltinKaynak_XAU 
        ON AltinKaynak_XAU.Source = 'Altın Kaynak' 
        AND AltinKaynak_XAU.CurrencyCode = 'XAU' 
        AND AltinKaynak_XAU.RowNum = 1
    WHERE Harem_XAU.Source = 'Harem' 
        AND Harem_XAU.CurrencyCode = 'XAU' 
        AND Harem_XAU.RowNum = 1
)
SELECT 
    CASE WHEN PriceCheck.ShouldZeroOut = 1 THEN 0 ELSE Harem_XAU.BuyingPrice END AS XAU,
    CASE WHEN PriceCheck.ShouldZeroOut = 1 THEN 0 ELSE Harem_XAG.BuyingPrice END AS XAG,
    CASE WHEN PriceCheck.ShouldZeroOut = 1 THEN 0 ELSE Harem_USD.BuyingPrice END AS USD,
    CASE WHEN PriceCheck.ShouldZeroOut = 1 THEN 0 ELSE Harem_EUR.BuyingPrice END AS EUR,
    PriceCheck.PriceDiff AS Diff,
    Harem_XAU.RateDate AS RateDate,
    PriceCheck.QueryDate AS QueryDate,
    CASE 
        WHEN PriceCheck.ShouldZeroOut = 1 AND PriceCheck.PriceDiff > 20 THEN 'Fark çok büyük - Kurlar sıfırlandı'
        WHEN PriceCheck.ShouldZeroOut = 1 THEN 'QueryDate 15 dakikadan eski - Kurlar sıfırlandı'
        ELSE 'Normal - Harem değerleri kullanılıyor'
    END AS Durum
FROM PriceCheck
LEFT JOIN LatestRates Harem_XAU
    ON Harem_XAU.Source = 'Harem' 
    AND Harem_XAU.CurrencyCode = 'XAU' 
    AND Harem_XAU.RowNum = 1
LEFT JOIN LatestRates Harem_XAG 
    ON Harem_XAG.Source = 'Harem' 
    AND Harem_XAG.CurrencyCode = 'XAG' 
    AND Harem_XAG.RowNum = 1
LEFT JOIN LatestRates Harem_USD 
    ON Harem_USD.Source = 'Harem' 
    AND Harem_USD.CurrencyCode = 'USD' 
    AND Harem_USD.RowNum = 1
LEFT JOIN LatestRates Harem_EUR 
    ON Harem_EUR.Source = 'Harem' 
    AND Harem_EUR.CurrencyCode = 'EUR' 
    AND Harem_EUR.RowNum = 1;

