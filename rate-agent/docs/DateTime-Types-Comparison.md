# DateTime, DateTime2 ve DateTimeOffset Karşılaştırması

## SQL Server Tarafı

### 1. **datetime** (Eski Tip - Kullanmayın!)

```sql
datetime  -- 1753-01-01 ile 9999-12-31 arası
```

**Özellikler:**
- ❌ Sadece 3.33 milisaniye hassasiyeti
- ❌ 8 byte yer kaplar
- ❌ Timezone bilgisi yok
- ❌ 1753'ten önceki tarihleri tutamaz
- ⚠️ **Deprecated** - Yeni projelerde kullanmayın!

**Örnek:**
```sql
CREATE TABLE Test (DateCol datetime);
INSERT INTO Test VALUES ('2024-01-15 10:30:45.123');  -- 3.33ms hassasiyet
```

---

### 2. **datetime2** (Önerilen - Mevcut Tablonuzda Bu Var ✅)

```sql
datetime2(7)  -- 0001-01-01 ile 9999-12-31 arası, 7 ondalık basamak
```

**Özellikler:**
- ✅ 100 nanosecond hassasiyeti (7 ondalık basamak)
- ✅ 6-8 byte yer kaplar (hassasiyete göre)
- ✅ Timezone bilgisi yok (ama UTC olarak saklanabilir)
- ✅ Çok geniş tarih aralığı
- ✅ **Önerilen tip** - Yeni projelerde kullanın!

**Örnek:**
```sql
CREATE TABLE Rates (
    RateDate datetime2(7) NOT NULL  -- 7 ondalık basamak = 100 nanosecond
);
INSERT INTO Rates VALUES ('2024-01-15 10:30:45.1234567');  -- Çok hassas!
```

**Hassasiyet Seviyeleri:**
```sql
datetime2(0)  -- Saniye hassasiyeti (6 byte)
datetime2(1)  -- 100 milisaniye (6 byte)
datetime2(2)  -- 10 milisaniye (6 byte)
datetime2(3)  -- Milisaniye (7 byte)
datetime2(4)  -- 100 mikrosaniye (7 byte)
datetime2(5)  -- 10 mikrosaniye (7 byte)
datetime2(6)  -- Mikrosaniye (8 byte)
datetime2(7)  -- 100 nanosecond (8 byte) ← En hassas, önerilen
```

---

### 3. **datetimeoffset** (Timezone Gerekiyorsa)

```sql
datetimeoffset(7)  -- Timezone bilgisi ile
```

**Özellikler:**
- ✅ datetime2'nin tüm avantajları
- ✅ **Timezone bilgisi** var (+02:00, UTC vb.)
- ✅ 10 byte yer kaplar
- ✅ Farklı timezone'ları karşılaştırabilirsiniz
- ✅ **Çok uluslu uygulamalar için ideal**

**Örnek:**
```sql
CREATE TABLE Rates (
    RateDate datetimeoffset(7) NOT NULL
);
INSERT INTO Rates VALUES ('2024-01-15 10:30:45.1234567 +02:00');  -- Türkiye saati
INSERT INTO Rates VALUES ('2024-01-15 08:30:45.1234567 +00:00');  -- UTC
```

---

## .NET Tarafı

### 1. **DateTime** (Timezone Bilgisi Yok)

```csharp
DateTime now = DateTime.Now;           // Local time (Türkiye saati)
DateTime utc = DateTime.UtcNow;         // UTC time
DateTime specific = new DateTime(2024, 1, 15, 10, 30, 45);
```

**Özellikler:**
- ⚠️ Timezone bilgisi yok
- ⚠️ `DateTime.Now` kullanırsanız local timezone kullanır
- ⚠️ Farklı timezone'larda sorun çıkarabilir
- ✅ Basit uygulamalar için yeterli

**SQL Server Mapping:**
```csharp
// DateTime → datetime2
public DateTime RateDate { get; set; }  // datetime2(7) ile map edilir
```

**Sorun:**
```csharp
// Türkiye'de çalıştırırsanız
DateTime now = DateTime.Now;  // 2024-01-15 13:30:00 (Türkiye saati)

// UTC'ye çevirirseniz
DateTime utc = now.ToUniversalTime();  // 2024-01-15 11:30:00 (UTC)

// Veritabanına kaydederken hangisini kaydedeceksiniz?
// Eğer UTC kaydetmezseniz, farklı timezone'larda sorun çıkar!
```

---

### 2. **DateTimeOffset** (Timezone Bilgisi Var - Önerilen ✅)

```csharp
DateTimeOffset now = DateTimeOffset.Now;        // Local timezone ile
DateTimeOffset utc = DateTimeOffset.UtcNow;     // UTC
DateTimeOffset specific = new DateTimeOffset(2024, 1, 15, 10, 30, 45, TimeSpan.FromHours(2));
```

**Özellikler:**
- ✅ **Timezone bilgisi** var
- ✅ Farklı timezone'ları karşılaştırabilirsiniz
- ✅ UTC'ye çevirmek kolay
- ✅ **Çok uluslu uygulamalar için ideal**

**SQL Server Mapping:**
```csharp
// DateTimeOffset → datetimeoffset(7)
public DateTimeOffset RateDate { get; set; }  // datetimeoffset(7) ile map edilir
```

**Avantaj:**
```csharp
// Türkiye'de
DateTimeOffset now = DateTimeOffset.Now;  
// 2024-01-15 13:30:00 +02:00

// UTC'ye çevir
DateTimeOffset utc = now.ToUniversalTime();
// 2024-01-15 11:30:00 +00:00

// Her ikisi de aynı anı temsil eder!
```

---

## Karşılaştırma Tablosu

| Özellik | datetime | datetime2(7) | datetimeoffset(7) |
|---------|----------|--------------|-------------------|
| **Hassasiyet** | 3.33ms | 100ns | 100ns |
| **Boyut** | 8 byte | 8 byte | 10 byte |
| **Timezone** | ❌ Yok | ❌ Yok | ✅ Var |
| **Tarih Aralığı** | 1753-9999 | 0001-9999 | 0001-9999 |
| **.NET Mapping** | DateTime | DateTime | DateTimeOffset |
| **Önerilen** | ❌ Hayır | ✅ Evet | ✅ Evet (timezone gerekiyorsa) |

---

## Hangi Durumda Ne Kullanmalı?

### Senaryo 1: Sadece Türkiye'de Kullanılacak, Timezone Önemli Değil

**SQL Server:**
```sql
RateDate datetime2(7) NOT NULL
QueryDate datetime2(7) NOT NULL
```

**.NET:**
```csharp
public DateTime RateDate { get; set; }
public DateTime QueryDate { get; set; }

// Kaydederken UTC kullanın!
rateData.RateDate = DateTime.UtcNow;  // ✅ UTC kaydedin
```

**⚠️ Dikkat:** Her zaman UTC kaydedin, local time değil!

---

### Senaryo 2: Çok Uluslu Uygulama, Timezone Önemli

**SQL Server:**
```sql
RateDate datetimeoffset(7) NOT NULL
QueryDate datetimeoffset(7) NOT NULL
```

**.NET:**
```csharp
public DateTimeOffset RateDate { get; set; }
public DateTimeOffset QueryDate { get; set; }

// Timezone bilgisi ile kaydedin
rateData.RateDate = DateTimeOffset.UtcNow;  // ✅ UTC + timezone bilgisi
```

---

### Senaryo 3: Mevcut Tablonuz (datetime2) - Önerilen Yaklaşım

**SQL Server:**
```sql
RateDate datetime2(7) NOT NULL
QueryDate datetime2(7) NOT NULL
```

**.NET:**
```csharp
// Seçenek 1: DateTime kullan, ama UTC kaydet
public DateTime RateDate { get; set; }
public DateTime QueryDate { get; set; }

// Kaydederken
rateData.RateDate = DateTime.UtcNow;  // ✅ Her zaman UTC
rateData.QueryDate = DateTime.UtcNow; // ✅ Her zaman UTC

// Okurken
var localTime = rateData.RateDate.ToLocalTime();  // Local timezone'a çevir
```

```csharp
// Seçenek 2: DateTimeOffset kullan (daha güvenli)
public DateTimeOffset RateDate { get; set; }
public DateTimeOffset QueryDate { get; set; }

// EF Core otomatik olarak datetime2'ye map eder (timezone bilgisi kaybolur ama UTC olarak saklanır)
rateData.RateDate = DateTimeOffset.UtcNow;  // ✅ UTC + timezone bilgisi
```

---

## Sizin Projeniz İçin Öneri

### Mevcut Durumunuz:
```sql
RateDate datetime2(7) NULL      -- ⚠️ NULL olmamalı
QueryDate datetime2(7) NOT NULL  -- ✅ İyi
```

### Önerilen Yaklaşım:

#### 1. **DateTimeOffset Kullanın (Önerilen)**

**Neden?**
- ✅ Timezone bilgisi var
- ✅ Gelecekte çok uluslu kullanım için hazır
- ✅ datetime2 ile uyumlu çalışır
- ✅ UTC kaydetmek daha kolay

**Model:**
```csharp
public class Rate
{
    public int Id { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public string CurrencyName { get; set; } = string.Empty;
    public decimal BuyingPrice { get; set; }
    public decimal SellingPrice { get; set; }
    public DateTimeOffset RateDate { get; set; }      // ✅ DateTimeOffset
    public DateTimeOffset QueryDate { get; set; }     // ✅ DateTimeOffset
    public string Source { get; set; } = string.Empty;
}
```

**DbContext:**
```csharp
modelBuilder.Entity<Rate>(entity =>
{
    entity.Property(e => e.RateDate)
        .HasColumnType("datetime2(7)")
        .IsRequired();
    
    entity.Property(e => e.QueryDate)
        .HasColumnType("datetime2(7)")
        .IsRequired();
});
```

**Kullanım:**
```csharp
// Kaydederken - Her zaman UTC kullanın!
var rate = new Rate
{
    RateDate = DateTimeOffset.UtcNow,      // ✅ UTC
    QueryDate = DateTimeOffset.UtcNow,     // ✅ UTC
    // ...
};

// Okurken - Local timezone'a çevirebilirsiniz
var localRateDate = rate.RateDate.ToLocalTime();
```

#### 2. **DateTime Kullanın (Alternatif)**

Eğer sadece Türkiye'de kullanılacaksa ve timezone önemli değilse:

```csharp
public DateTime RateDate { get; set; }
public DateTime QueryDate { get; set; }

// ⚠️ DİKKAT: Her zaman UTC kaydedin!
rateData.RateDate = DateTime.UtcNow;  // ✅ UTC
rateData.QueryDate = DateTime.UtcNow; // ✅ UTC
```

---

## Best Practices

### ✅ DOĞRU:

```csharp
// 1. Her zaman UTC kaydedin
rateData.RateDate = DateTime.UtcNow;
// veya
rateData.RateDate = DateTimeOffset.UtcNow;

// 2. DateTimeOffset kullanın (timezone bilgisi için)
public DateTimeOffset RateDate { get; set; }

// 3. datetime2(7) kullanın (SQL Server'da)
RateDate datetime2(7) NOT NULL
```

### ❌ YANLIŞ:

```csharp
// 1. Local time kaydetmeyin!
rateData.RateDate = DateTime.Now;  // ❌ Local timezone kullanır

// 2. datetime kullanmayın (eski tip)
RateDate datetime  // ❌ Deprecated

// 3. NULL bırakmayın (RateDate için)
RateDate datetime2(7) NULL  // ❌ Kur tarihi her zaman olmalı
```

---

## Özet ve Sonuç

### Mevcut Tablonuz İçin:

1. **RateDate NULL olmamalı** → `NOT NULL` yapın
2. **datetime2(7) kullanıyorsunuz** → ✅ Doğru seçim!
3. **DateTimeOffset kullanın** (.NET tarafında) → ✅ Timezone bilgisi için
4. **Her zaman UTC kaydedin** → ✅ Farklı timezone'larda sorun çıkmasın

### Önerilen Yapı:

```sql
-- SQL Server
RateDate datetime2(7) NOT NULL      -- NULL yerine NOT NULL
QueryDate datetime2(7) NOT NULL     -- ✅ Zaten doğru
```

```csharp
// .NET
public DateTimeOffset RateDate { get; set; }   // ✅ DateTimeOffset
public DateTimeOffset QueryDate { get; set; } // ✅ DateTimeOffset

// Kaydederken
rate.RateDate = DateTimeOffset.UtcNow;  // ✅ UTC
```

---

## Sonuç

**Mevcut tablonuzda datetime2(7) kullanmanız doğru!** ✅

Sadece şunları yapın:
1. RateDate'i `NOT NULL` yapın
2. .NET tarafında `DateTimeOffset` kullanın
3. Her zaman UTC kaydedin

Bu şekilde hem performanslı hem de timezone-safe bir yapınız olur! 🎯

