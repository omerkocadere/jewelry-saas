# Rates Tablosu Yapı Analizi

## Mevcut Tablo Yapısı

```sql
dbo.Rates
├── Id (int, PK, not null)
├── CurrencyCode (nchar(3), not null)
├── CurrencyName (varchar(50), not null)
├── BuyingPrice (decimal(18,4), not null)
├── SellingPrice (decimal(18,4), not null)
├── RateDate (datetime2(7), null)
└── QueryDate (datetime2(7), not null)
```

---

## ✅ İyi Yönler

### 1. **Normalizasyon**
- Her para birimi için ayrı kayıt tutuluyor
- Daha esnek ve genişletilebilir yapı
- Mevcut modelden daha iyi (Altın/Gümüş ayrı kolonlar yerine)

### 2. **CurrencyCode (nchar(3))**
- ✅ ISO 4217 standartlarına uygun
- ✅ Fixed length (performans için iyi)
- ✅ Örnek: USD, EUR, ALT (Altın), GUM (Gümüş)

### 3. **BuyingPrice ve SellingPrice**
- ✅ Alış/Satış fiyatı ayrımı var
- ✅ decimal(18,4) uygun (4 ondalık basamak)

### 4. **QueryDate**
- ✅ Sorgulama zamanını tutuyor
- ✅ not null (doğru)

---

## ⚠️ İyileştirme Önerileri

### 1. **RateDate Nullable Olmamalı**
```sql
-- Şu anki: RateDate (datetime2(7), null)
-- Öneri: RateDate (datetime2(7), not null)
```
**Neden?** Kur tarihi her zaman olmalı. Null olması mantıklı değil.

### 2. **Kaynak Bilgisi Eksik**
```sql
-- Öneri: Yeni kolon ekle
Source varchar(50) not null  -- Harem, Altın Kaynak vb.
```
**Neden?** Hangi kaynaktan geldiği önemli (Harem, Altın Kaynak vb.)

### 3. **Index Eksiklikleri**
```sql
-- Öneri: Performans için index'ler
CREATE INDEX IX_Rates_CurrencyCode_RateDate 
    ON Rates(CurrencyCode, RateDate DESC);

CREATE INDEX IX_Rates_QueryDate 
    ON Rates(QueryDate DESC);

CREATE INDEX IX_Rates_Source 
    ON Rates(Source);
```

### 4. **Unique Constraint**
```sql
-- Öneri: Aynı kaynaktan aynı para birimi için duplicate kayıtları önle
CREATE UNIQUE INDEX UX_Rates_Source_CurrencyCode_RateDate 
    ON Rates(Source, CurrencyCode, RateDate);
```
**Neden?** Aynı kaynaktan aynı para birimi için aynı tarihte birden fazla kayıt olmamalı.

### 5. **CurrencyCode Check Constraint**
```sql
-- Öneri: CurrencyCode format kontrolü
ALTER TABLE Rates 
ADD CONSTRAINT CK_Rates_CurrencyCode 
CHECK (LEN(CurrencyCode) = 3 AND CurrencyCode = UPPER(CurrencyCode));
```

---

## 📊 Önerilen Güncellenmiş Tablo Yapısı

```sql
CREATE TABLE dbo.Rates
(
    Id int IDENTITY(1,1) PRIMARY KEY,
    CurrencyCode nchar(3) NOT NULL,
    CurrencyName varchar(50) NOT NULL,
    BuyingPrice decimal(18,4) NOT NULL,
    SellingPrice decimal(18,4) NOT NULL,
    RateDate datetime2(7) NOT NULL,  -- NULL yerine NOT NULL
    QueryDate datetime2(7) NOT NULL,
    Source varchar(50) NOT NULL,      -- YENİ: Kaynak bilgisi
    RawMessage nvarchar(max) NULL,   -- Opsiyonel: Orijinal JSON
    
    -- Index'ler
    INDEX IX_Rates_CurrencyCode_RateDate (CurrencyCode, RateDate DESC),
    INDEX IX_Rates_QueryDate (QueryDate DESC),
    INDEX IX_Rates_Source (Source),
    
    -- Unique constraint
    UNIQUE INDEX UX_Rates_Source_CurrencyCode_RateDate 
        (Source, CurrencyCode, RateDate),
    
    -- Check constraint
    CONSTRAINT CK_Rates_CurrencyCode 
        CHECK (LEN(CurrencyCode) = 3 AND CurrencyCode = UPPER(CurrencyCode))
);
```

---

## 🔄 Mevcut Model ile Karşılaştırma

### Mevcut Model (RateData)
```csharp
public class RateData
{
    public int Id { get; set; }
    public string Kaynak { get; set; }
    public DateTime Sorgulama { get; set; }
    public decimal? Altin { get; set; }
    public DateTime? AltinTarihi { get; set; }
    public decimal? Gumus { get; set; }
    public DateTime? GumusTarihi { get; set; }
    public DateTime ReceivedAt { get; set; }
}
```

**Sorunlar:**
- ❌ Altın ve Gümüş için ayrı kolonlar (normalize değil)
- ❌ Yeni para birimi eklemek için tablo değişikliği gerekir
- ❌ Alış/Satış ayrımı yok

### Yeni Tablo Yapısı (Rates)
**Avantajlar:**
- ✅ Normalize yapı (her para birimi için ayrı kayıt)
- ✅ Yeni para birimi eklemek kolay (sadece CurrencyCode değişir)
- ✅ Alış/Satış ayrımı var
- ✅ Daha esnek sorgulama

---

## 💡 Model Mapping Önerisi

Harem API'den gelen veriyi Rates tablosuna kaydetmek için:

```csharp
// Harem API'den gelen veri
var priceData = responses[0].Data;

// Altın için kayıt
if (priceData.Altin != null)
{
    var rate = new Rate
    {
        CurrencyCode = "ALT",  // Altın
        CurrencyName = "Altın",
        BuyingPrice = decimal.Parse(priceData.Altin.Alis, ...),
        SellingPrice = decimal.Parse(priceData.Altin.Satis, ...),
        RateDate = DateTime.Parse(priceData.Altin.Tarih, ...),
        QueryDate = DateTime.Now,
        Source = "Harem"
    };
    await SaveRateAsync(rate);
}

// Gümüş için kayıt
if (priceData.GumusTry != null)
{
    var rate = new Rate
    {
        CurrencyCode = "GUM",  // Gümüş
        CurrencyName = "Gümüş",
        BuyingPrice = decimal.Parse(priceData.GumusTry.Alis, ...),
        SellingPrice = decimal.Parse(priceData.GumusTry.Satis, ...),
        RateDate = DateTime.Parse(priceData.GumusTry.Tarih, ...),
        QueryDate = DateTime.Now,
        Source = "Harem"
    };
    await SaveRateAsync(rate);
}
```

---

## 📈 Sorgu Örnekleri

### Son Altın Fiyatları
```sql
SELECT TOP 10 * 
FROM Rates 
WHERE CurrencyCode = 'ALT' 
ORDER BY RateDate DESC;
```

### Belirli Tarihteki Tüm Kurlar
```sql
SELECT * 
FROM Rates 
WHERE RateDate = '2024-01-15' 
ORDER BY CurrencyCode;
```

### Kaynağa Göre Fiyat Karşılaştırması
```sql
SELECT CurrencyCode, Source, SellingPrice, RateDate
FROM Rates
WHERE CurrencyCode = 'ALT'
ORDER BY RateDate DESC, Source;
```

---

## 🎯 Sonuç ve Öneriler

### ✅ Yapılması Gerekenler:
1. **RateDate** kolonunu `NOT NULL` yapın
2. **Source** kolonu ekleyin
3. **Index'ler** ekleyin (performans için)
4. **Unique constraint** ekleyin (duplicate kayıtları önlemek için)
5. **CurrencyCode check constraint** ekleyin

### ⚠️ Dikkat Edilmesi Gerekenler:
- Mevcut `RateData` modelinden `Rate` modeline geçiş yapılmalı
- Migration oluşturulmalı
- Mevcut veriler migrate edilmeli

### 💡 Ek Öneriler:
- CurrencyCode için lookup table oluşturulabilir
- CurrencyName için de lookup table düşünülebilir (normalizasyon için)
- RawMessage kolonu eklenebilir (debugging için)

