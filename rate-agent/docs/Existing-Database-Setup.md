# Mevcut Veritabanı Kullanımı

## Önemli Not

Bu proje **mevcut SQL Server tablosunu kullanır** ve tablo yapısına müdahale etmez.

## Tablo Yapısı

Mevcut `dbo.Rates` tablosu şu yapıda olmalıdır:

```sql
CREATE TABLE dbo.Rates
(
    Id int IDENTITY(1,1) PRIMARY KEY,
    Source varchar(50) NULL,
    CurrencyCode nchar(3) NOT NULL,
    CurrencyName varchar(50) NOT NULL,
    BuyingPrice decimal(18,4) NOT NULL,
    SellingPrice decimal(18,4) NOT NULL,
    RateDate datetimeoffset(7) NOT NULL,
    QueryDate datetimeoffset(7) NOT NULL
);
```

## Yapılandırma

### 1. Connection String

`appsettings.json` dosyasında connection string'i mevcut veritabanınıza göre ayarlayın:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=your-server;Database=your-database;User Id=your-user;Password=your-password;TrustServerCertificate=True;"
  }
}
```

### 2. Migration Kullanılmıyor

Bu proje **migration oluşturmaz veya uygulamaz**. Sadece mevcut tabloyu kullanır.

**Program.cs'de:**
```csharp
services.AddDbContext<RateAgentDbContext>(options =>
    options.UseSqlServer(
        configuration.GetConnectionString("DefaultConnection")));
// MigrationsAssembly tanımlanmamış - migration kullanılmıyor
```

### 3. Model Mapping

`Rate` modeli mevcut tablo yapısına göre yapılandırılmıştır:

```csharp
public class Rate
{
    public int Id { get; set; }
    public string? Source { get; set; }              // varchar(50), nullable
    public string CurrencyCode { get; set; }         // nchar(3), not null
    public string CurrencyName { get; set; }         // varchar(50), not null
    public decimal BuyingPrice { get; set; }          // decimal(18,4), not null
    public decimal SellingPrice { get; set; }        // decimal(18,4), not null
    public DateTimeOffset RateDate { get; set; }      // datetimeoffset(7), not null
    public DateTimeOffset QueryDate { get; set; }    // datetimeoffset(7), not null
}
```

## Index'ler

Index'ler SQL Server tarafında zaten tanımlı olmalıdır. EF Core sadece mapping yapar, index oluşturmaz.

**Önerilen Index'ler (SQL Server'da manuel oluşturulmalı):**

```sql
-- Tek kolon index'leri
CREATE INDEX IX_Rates_CurrencyCode ON Rates(CurrencyCode);
CREATE INDEX IX_Rates_RateDate ON Rates(RateDate DESC);
CREATE INDEX IX_Rates_QueryDate ON Rates(QueryDate DESC);
CREATE INDEX IX_Rates_Source ON Rates(Source);

-- Composite index'ler
CREATE INDEX IX_Rates_CurrencyCode_RateDate ON Rates(CurrencyCode, RateDate DESC);
CREATE INDEX IX_Rates_Source_CurrencyCode_RateDate ON Rates(Source, CurrencyCode, RateDate DESC);
```

## Veritabanı Kontrolü

Uygulama başlatıldığında:

1. ✅ Connection string kontrol edilir
2. ✅ Tablo yapısı kontrol edilir (sadece okuma)
3. ❌ Tablo oluşturulmaz
4. ❌ Migration uygulanmaz
5. ❌ Index oluşturulmaz

## Sorun Giderme

### Tablo Bulunamadı Hatası

Eğer "Invalid object name 'Rates'" hatası alırsanız:

1. Tablo adını kontrol edin (schema dahil: `dbo.Rates`)
2. Connection string'in doğru veritabanına bağlandığından emin olun
3. Kullanıcının tabloya erişim yetkisi olduğundan emin olun

### Kolon Uyumsuzluğu

Eğer kolon tipi uyumsuzluğu varsa:

1. `Rate.cs` modelindeki property tiplerini kontrol edin
2. `RateAgentDbContext.cs`'deki mapping'i kontrol edin
3. SQL Server'daki gerçek tablo yapısını kontrol edin

### DateTimeOffset Mapping

`datetimeoffset(7)` tipi `.NET`'te `DateTimeOffset` ile map edilir:

```csharp
public DateTimeOffset RateDate { get; set; }  // datetimeoffset(7) ile map edilir
```

## Test

Uygulamayı test etmek için:

```bash
dotnet run
```

Uygulama başladığında:
- ✅ Veritabanına bağlanır
- ✅ Mevcut `Rates` tablosunu kullanır
- ✅ WebSocket'ten gelen verileri tabloya yazar

## Özet

- ✅ Mevcut tablo kullanılıyor
- ❌ Migration oluşturulmuyor
- ❌ Tablo yapısına müdahale edilmiyor
- ✅ Sadece veri okuma/yazma yapılıyor

