# RateData'dan Rate'e Geçiş Rehberi

## Yapılan Değişiklikler

### 1. Model Değişikliği

**Eski Model (RateData):**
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

**Yeni Model (Rate):**
```csharp
public class Rate
{
    public int Id { get; set; }
    public string? Source { get; set; }
    public string CurrencyCode { get; set; }  // ALT, GUM vb.
    public string CurrencyName { get; set; }
    public decimal BuyingPrice { get; set; }
    public decimal SellingPrice { get; set; }
    public DateTimeOffset RateDate { get; set; }
    public DateTimeOffset QueryDate { get; set; }
}
```

### 2. Tablo Yapısı

**Yeni Tablo: `dbo.Rates`**
- `Id` (int, PK)
- `Source` (varchar(50), nullable)
- `CurrencyCode` (nchar(3), not null)
- `CurrencyName` (varchar(50), not null)
- `BuyingPrice` (decimal(18,4), not null)
- `SellingPrice` (decimal(18,4), not null)
- `RateDate` (datetimeoffset(7), not null)
- `QueryDate` (datetimeoffset(7), not null)

### 3. Değişikliklerin Avantajları

✅ **Normalize Yapı**: Her para birimi için ayrı kayıt
✅ **Esneklik**: Yeni para birimi eklemek kolay
✅ **Alış/Satış Ayrımı**: BuyingPrice ve SellingPrice
✅ **Timezone Desteği**: datetimeoffset(7) kullanımı
✅ **Daha İyi Sorgulama**: CurrencyCode ile filtreleme

---

## Migration Adımları

### 1. Eski Verileri Yedekleyin

```sql
-- Eski verileri yedekle
SELECT * INTO RateData_Backup 
FROM RateData;
```

### 2. Yeni Migration Oluşturun

```bash
dotnet ef migrations add MigrateToRatesTable
```

### 3. Migration Dosyasını Kontrol Edin

Migration dosyasında şunlar olmalı:
- `Rates` tablosu oluşturulmalı
- Index'ler eklenmeli
- Eski `RateData` tablosu kaldırılabilir (veya veri migrate edildikten sonra)

### 4. Veri Migrasyonu (Opsiyonel)

Eğer eski verileri yeni yapıya taşımak istiyorsanız:

```sql
-- Altın verilerini migrate et
INSERT INTO Rates (Source, CurrencyCode, CurrencyName, BuyingPrice, SellingPrice, RateDate, QueryDate)
SELECT 
    Kaynak AS Source,
    'ALT' AS CurrencyCode,
    'Altın' AS CurrencyName,
    Altin AS SellingPrice,  -- Eski modelde sadece satış fiyatı vardı
    Altin AS BuyingPrice,   -- Alış fiyatı yoksa satış fiyatını kullan
    AltinTarihi AS RateDate,
    Sorgulama AS QueryDate
FROM RateData_Backup
WHERE Altin IS NOT NULL AND AltinTarihi IS NOT NULL;

-- Gümüş verilerini migrate et
INSERT INTO Rates (Source, CurrencyCode, CurrencyName, BuyingPrice, SellingPrice, RateDate, QueryDate)
SELECT 
    Kaynak AS Source,
    'GUM' AS CurrencyCode,
    'Gümüş' AS CurrencyName,
    Gumus AS SellingPrice,
    Gumus AS BuyingPrice,
    GumusTarihi AS RateDate,
    Sorgulama AS QueryDate
FROM RateData_Backup
WHERE Gumus IS NOT NULL AND GumusTarihi IS NOT NULL;
```

### 5. Migration'ı Uyhandeın

```bash
dotnet ef database update
```

---

## Kod Değişiklikleri

### Service Interface

**Eski:**
```csharp
Task SaveRateDataAsync(RateData rateData);
Task<List<RateData>> GetRecentRatesAsync(int count = 100);
```

**Yeni:**
```csharp
Task SaveRateAsync(Rate rate);
Task SaveRatesAsync(IEnumerable<Rate> rates);
Task<List<Rate>> GetRecentRatesAsync(int count = 100);
Task<List<Rate>> GetRatesByCurrencyAsync(string currencyCode, int count = 100);
```

### Kullanım Örneği

**Eski:**
```csharp
var rateData = new RateData
{
    Kaynak = "Harem",
    Altin = 2500.50m,
    AltinTarihi = DateTime.Now
};
await _rateDataService.SaveRateDataAsync(rateData);
```

**Yeni:**
```csharp
var rate = new Rate
{
    Source = "Harem",
    CurrencyCode = "ALT",
    CurrencyName = "Altın",
    BuyingPrice = 2500.00m,
    SellingPrice = 2500.50m,
    RateDate = DateTimeOffset.UtcNow,
    QueryDate = DateTimeOffset.UtcNow
};
await _rateDataService.SaveRateAsync(rate);
```

---

## Sorgu Örnekleri

### Son Altın Fiyatları
```csharp
var altinRates = await _rateDataService.GetRatesByCurrencyAsync("ALT", 10);
```

### Belirli Tarihteki Tüm Kurlar
```csharp
var rates = await _context.Rates
    .Where(r => r.RateDate.Date == DateTime.Today)
    .ToListAsync();
```

### Kaynağa Göre Fiyat Karşılaştırması
```csharp
var haremRates = await _context.Rates
    .Where(r => r.Source == "Harem" && r.CurrencyCode == "ALT")
    .OrderByDescending(r => r.RateDate)
    .ToListAsync();
```

---

## Dikkat Edilmesi Gerekenler

1. **DateTimeOffset Kullanımı**: Her zaman UTC kaydedin
   ```csharp
   rate.RateDate = DateTimeOffset.UtcNow;  // ✅ Doğru
   rate.RateDate = DateTimeOffset.Now;     // ❌ Yanlış
   ```

2. **CurrencyCode Formatı**: 3 karakter, büyük harf
   ```csharp
   CurrencyCode = "ALT"  // ✅ Doğru
   CurrencyCode = "alt"  // ❌ Yanlış
   ```

3. **BuyingPrice ve SellingPrice**: Her ikisi de gerekli
   ```csharp
   BuyingPrice = 2500.00m,   // Alış fiyatı
   SellingPrice = 2500.50m   // Satış fiyatı
   ```

---

## Rollback Planı

Eğer sorun çıkarsa:

1. Migration'ı geri alın:
   ```bash
   dotnet ef database update <PreviousMigrationName>
   ```

2. Eski modeli geri yükleyin:
   ```csharp
   // RateData modelini geri ekleyin
   ```

3. Yedekten veriyi geri yükleyin:
   ```sql
   INSERT INTO RateData SELECT * FROM RateData_Backup;
   ```

---

## Sonuç

Yeni yapı daha esnek, normalize ve maintainable. Migration adımlarını takip ederek sorunsuz geçiş yapabilirsiniz.

