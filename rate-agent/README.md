# KuyumSmart Rate Agent

Socket.IO üzerinden (Harem Altın API) altın ve gümüş kur bilgilerini alıp veritabanına kaydeden Windows Service / Background Service uygulaması.

## Özellikler

- ✅ Socket.IO bağlantısı ile gerçek zamanlı altın/gümüş kur bilgisi alma (Harem Altın API)
- ✅ SQL Server veritabanına otomatik kayıt
- ✅ Windows Service olarak çalışabilme
- ✅ Docker container olarak çalışabilme
- ✅ Azure App Service, AWS ECS gibi platformlarda çalışabilme
- ✅ Otomatik yeniden bağlanma (reconnection)
- ✅ Detaylı logging (Serilog)

## Kurulum

### 1. Gereksinimler

- .NET 8.0 SDK
- SQL Server (veya SQL Server Express)
- Harem Altın API Socket.IO bağlantısı (varsayılan: https://api.haremaltin.com)

### 2. Yapılandırma

`appsettings.json` dosyasını düzenleyin:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost;Database=RateAgentDb;User Id=sa;Password=YourPassword;TrustServerCertificate=True;"
  },
  "WebSocket": {
    "Url": "https://api.haremaltin.com",
    "RetryDelaySeconds": 5,
    "ReconnectionAttempts": 5,
    "ReconnectionDelay": 2000,
    "ReconnectionDelayMax": 10000,
    "ConnectionTimeout": 20
  }
}
```

### 3. Veritabanı Migrasyonu

```bash
dotnet ef migrations add InitialCreate
dotnet ef database update
```

## Çalıştırma Yöntemleri

### 1. Normal Console App Olarak

```bash
dotnet run
```

### 2. Windows Service Olarak

#### Servis Oluşturma:
```powershell
# Projeyi publish et
dotnet publish -c Release -o ./publish

# Windows Service olarak yükle
sc create RateAgentService binPath="C:\path\to\publish\KuyumSmart.RateAgent.exe" start=auto
sc start RateAgentService
```

#### Servis Yönetimi:
```powershell
# Servisi başlat
sc start RateAgentService

# Servisi durdur
sc stop RateAgentService

# Servisi sil
sc delete RateAgentService
```

### 3. Docker Container Olarak

```bash
# Build
docker build -t kuyumsmart-rateagent .

# Run
docker run -d \
  --name rateagent \
  -e ConnectionStrings__DefaultConnection="Server=host.docker.internal;Database=RateAgentDb;User Id=sa;Password=YourPassword;TrustServerCertificate=True;" \
  -e WebSocket__Url="https://api.haremaltin.com" \
  kuyumsmart-rateagent
```

### 4. Docker Compose ile

```bash
docker-compose up -d
```

### 5. Azure App Service'e Deploy

```bash
# Azure CLI ile
az webapp create --resource-group MyResourceGroup --plan MyAppServicePlan --name MyRateAgent --runtime "DOTNET|8.0"
az webapp config appsettings set --resource-group MyResourceGroup --name MyRateAgent --settings ConnectionStrings__DefaultConnection="..." WebSocket__Url="..."
```

## Log Dosyaları

Log dosyaları `logs/` klasöründe günlük olarak oluşturulur:
- `rateagent-20240101.log`
- `rateagent-20240102.log`
- ...

## Veritabanı Şeması

### RateData Tablosu

| Kolon | Tip | Açıklama |
|-------|-----|----------|
| Id | int | Primary Key |
| Kaynak | nvarchar(50) | Veri kaynağı (Harem, Altın Kaynak vb.) |
| Sorgulama | datetime2 | Verinin alındığı zaman |
| Altin | decimal(18,6) | Altın satış fiyatı (nullable) |
| AltinTarihi | datetime2 | Altın fiyatının güncellendiği tarih (nullable) |
| Gumus | decimal(18,6) | Gümüş satış fiyatı (nullable) |
| GumusTarihi | datetime2 | Gümüş fiyatının güncellendiği tarih (nullable) |
| ReceivedAt | datetime2 | Veritabanına kaydedilme zamanı (UTC) |
| RawMessage | nvarchar(max) | Orijinal JSON mesajı (opsiyonel) |

## Geliştirme

### Proje Yapısı

```
KuyumSmart.RateAgent/
├── Data/
│   ├── RateAgentDbContext.cs    # EF Core DbContext
│   └── RateData.cs              # Rate veri modeli (Altın/Gümüş)
├── Models/
│   └── HaremPriceChangedResponse.cs  # Harem API response modelleri
├── Services/
│   ├── RateAgentWorker.cs       # Background Worker Service
│   ├── RateWebSocketService.cs  # Socket.IO client servisi
│   └── RateDataService.cs       # Veritabanı işlemleri
├── Program.cs                   # Uygulama giriş noktası
├── appsettings.json            # Yapılandırma
└── Dockerfile                  # Docker image tanımı
```

## Sorun Giderme

### Socket.IO Bağlantı Sorunları

- Socket.IO URL'inin doğru olduğundan emin olun (varsayılan: https://api.haremaltin.com)
- Firewall ayarlarını kontrol edin
- `price_changed` event'inin doğru şekilde dinlendiğinden emin olun
- Reconnection ayarlarını kontrol edin (ReconnectionAttempts, ReconnectionDelay vb.)

### Veritabanı Bağlantı Sorunları

- Connection string'in doğru olduğundan emin olun
- SQL Server'ın çalıştığından emin olun
- Kullanıcı yetkilerini kontrol edin

## Lisans

Bu proje özel kullanım içindir.

