-- Altın Kaynak ve Harem'in 4 para birimi için son kurları ve Altın farkını gösteren sorgu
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
)
SELECT 
    -- Para Birimi Bilgileri
    Harem_XAU.CurrencyCode AS CurrencyCode,
    Harem_XAU.CurrencyName AS CurrencyName,
    
    -- Altın (XAU) Kurları
    Harem_XAU.BuyingPrice AS Harem_XAU_BuyingPrice,
    AltinKaynak_XAU.BuyingPrice AS AltinKaynak_XAU_BuyingPrice,
    (Harem_XAU.BuyingPrice - AltinKaynak_XAU.BuyingPrice) AS XAU_BuyingPrice_Diff,
    
    -- Gümüş (XAG) Kurları
    Harem_XAG.BuyingPrice AS Harem_XAG_BuyingPrice,
    AltinKaynak_XAG.BuyingPrice AS AltinKaynak_XAG_BuyingPrice,
    
    -- Dolar (USD) Kurları
    Harem_USD.BuyingPrice AS Harem_USD_BuyingPrice,
    AltinKaynak_USD.BuyingPrice AS AltinKaynak_USD_BuyingPrice,
    
    -- Euro (EUR) Kurları
    Harem_EUR.BuyingPrice AS Harem_EUR_BuyingPrice,
    AltinKaynak_EUR.BuyingPrice AS AltinKaynak_EUR_BuyingPrice,
    
    -- Son Güncelleme Tarihleri
    Harem_XAU.QueryDate AS Harem_LastUpdate,
    AltinKaynak_XAU.QueryDate AS AltinKaynak_LastUpdate
FROM LatestRates Harem_XAU
LEFT JOIN LatestRates AltinKaynak_XAU 
    ON AltinKaynak_XAU.Source = 'Altın Kaynak' 
    AND AltinKaynak_XAU.CurrencyCode = 'XAU' 
    AND AltinKaynak_XAU.RowNum = 1
LEFT JOIN LatestRates Harem_XAG 
    ON Harem_XAG.Source = 'Harem' 
    AND Harem_XAG.CurrencyCode = 'XAG' 
    AND Harem_XAG.RowNum = 1
LEFT JOIN LatestRates AltinKaynak_XAG 
    ON AltinKaynak_XAG.Source = 'Altın Kaynak' 
    AND AltinKaynak_XAG.CurrencyCode = 'XAG' 
    AND AltinKaynak_XAG.RowNum = 1
LEFT JOIN LatestRates Harem_USD 
    ON Harem_USD.Source = 'Harem' 
    AND Harem_USD.CurrencyCode = 'USD' 
    AND Harem_USD.RowNum = 1
LEFT JOIN LatestRates AltinKaynak_USD 
    ON AltinKaynak_USD.Source = 'Altın Kaynak' 
    AND AltinKaynak_USD.CurrencyCode = 'USD' 
    AND AltinKaynak_USD.RowNum = 1
LEFT JOIN LatestRates Harem_EUR 
    ON Harem_EUR.Source = 'Harem' 
    AND Harem_EUR.CurrencyCode = 'EUR' 
    AND Harem_EUR.RowNum = 1
LEFT JOIN LatestRates AltinKaynak_EUR 
    ON AltinKaynak_EUR.Source = 'Altın Kaynak' 
    AND AltinKaynak_EUR.CurrencyCode = 'EUR' 
    AND AltinKaynak_EUR.RowNum = 1
WHERE Harem_XAU.Source = 'Harem' 
    AND Harem_XAU.CurrencyCode = 'XAU' 
    AND Harem_XAU.RowNum = 1;

