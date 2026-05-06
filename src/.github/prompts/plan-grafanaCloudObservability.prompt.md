# Plan: Grafana Cloud + OpenTelemetry Observability

## Implementation Status (2026-05-02)

| Faz          | Madde                                                              | Durum             | Not                                                                                                                                                                                                                                                                                                      |
| ------------ | ------------------------------------------------------------------ | ----------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1            | Grafana Cloud hesabı + OTLP credentials                            | ✅ TAMAM          | Manuel adım — kod tarafında bekleyen iş yok.                                                                                                                                                                                                                                                             |
| 2.1          | NuGet paketleri                                                    | ✅ TAMAM          | 9 paket eklendi (aşağıda detaylı).                                                                                                                                                                                                                                                                       |
| 2.2          | `OpenTelemetryExtensions.cs`                                       | ✅ TAMAM          | `Api/Extensions/`. Endpoint env'de yoksa exporter sessizce devre dışı.                                                                                                                                                                                                                                   |
| 2.3          | `Program.cs` wiring                                                | ✅ TAMAM          | `AddSecurity()`'den önce + Serilog bootstrap'ında OTel sink.                                                                                                                                                                                                                                             |
| 2.4          | `appsettings.json` + `.env.example`                                | ✅ TAMAM          | `OpenTelemetry:ServiceName/SamplingRatio`; `.env.example` `backend/Api/`'de.                                                                                                                                                                                                                             |
| 2.5          | Domain Meter + ActivitySource + ilk metrikler                      | ✅ TAMAM          | `KuyumSmartTelemetry` (Meter+ActivitySource), `BusinessMetricsService` (Infrastructure), `kuyumsmart.products.created` + `kuyumsmart.images.uploaded` counter'ları, `kuyumsmart.tenants.active` + `kuyumsmart.subscriptions.status` ObservableGauge'ları.                                                |
| 3            | Aspire Dashboard + `-WithObservability` switch                     | ✅ TAMAM          | `docker-compose.observability.yml` + `StartKuyumSmart.ps1`. Redundant OTLP env vars ve `restart: unless-stopped` kaldırıldı (KISS).                                                                                                                                                                      |
| 4            | Dashboards & Alerts                                                | ⏳ KULLANICI      | Grafana UI'da manuel kurulum (Application Observability oto-kurulur, custom dashboard + alert rule manuel).                                                                                                                                                                                              |
| 2.4 alt      | `appsettings.Production.json` sampling override                    | ❌ ATLANDI        | Sampling oranı zaten `SamplingRatio` üzerinden config'lenebiliyor; prod'da gerekirse env override yeterli, ekstra dosya gürültüsü gereksiz. Trafik düşük başladığında %10'dan %100'e çekmek de tek satır.                                                                                                |
| Faz 2.1 alt  | EF Core instrumentation                                            | ✅ TAMAM (revize) | İlk turda atlandı (plan'ın "Future Plans #2" notuna güvenildi). Kullanıcı geri bildirimi sonrası eklendi — çift sayım değil, parent-child span olarak nest oluyor; SqlClient ham SQL'i, EF entity adı + `DbContext.SaveChanges` süresini veriyor.                                                        |
| Faz 2.5 alt  | `KuyumSmartMeter.cs` + `KuyumSmartActivitySource.cs` ayrı dosyalar | ⚠️ FARKLI         | İki ayrı dosya yerine her şey tek `KuyumSmartTelemetry.cs`'te birleştirildi (Meter, ActivitySource, Metrics, Tags). Daha sade.                                                                                                                                                                           |
| Faz 2.5 alt  | `ActivitySource` custom span kullanımı                             | ⏳ BEKLİYOR       | `ActivitySource` tanımlandı ve OTel pipeline'a register edildi, ancak hiçbir handler'da henüz `StartActivity()` çağrısı yapılmadı. Infrastructure hazır, span yazımı ileriki adım.                                                                                                                       |
| Faz 2.5 alt  | Handler'a `Meter` DI ile inject                                    | ⚠️ FARKLI         | Plan "DI üzerinden Meter inject" diyordu; bunun yerine `KuyumSmartTelemetry.Metrics.ProductsCreated` üzerinden static erişim kullandık. Pratik fark yok — `Meter` zaten singleton, DI sadece test mockability için yarar sağlar (henüz test yok). Test ihtiyacı doğarsa kolayca DI'a geçilir.            |
| Faz 2.5 alt  | `BusinessMetricsService` lokasyonu                                 | ⚠️ FARKLI         | Plan `Application/Common/Telemetry/`'i öneriyordu; `BackgroundService` kullandığı için `Microsoft.Extensions.Hosting` bağımlılığı gerekiyordu. Application'a bu bağımlılığı eklemek yerine `Infrastructure/Services/Telemetry/`'ye taşındı. Meter/ActivitySource definition'ları yine de Application'da. |
| Faz 2.2 alt  | `SqlClient.SetDbStatementForText`                                  | ❌ MEVCUT DEĞİL   | Paket sürüm 1.15.2'de bu property kalkmış (yerine `SetDbQueryParameters` var ama o da experimental). Ham SQL yine span attribute olarak yakalanıyor; sadece config switch'i farklı.                                                                                                                      |
| Verification | Build doğrulaması                                                  | ✅ TAMAM          | `dotnet build` 0 warning / 0 error.                                                                                                                                                                                                                                                                      |
| Verification | Smoke test (lokal Aspire + Grafana)                                | ⏳ KULLANICI      | Kullanıcı `.env`'i hazırladıktan sonra çalıştıracak.                                                                                                                                                                                                                                                     |

**Bilinen kısıtlar:**

- OTLP exporter Protocol = HttpProtobuf olarak ayarlandı (varsayılan gRPC). Aspire HTTP portu 4318 ve Grafana Cloud OTLP gateway HTTP/protobuf bekliyor — bu doğru.
- OTel SDK `OTEL_EXPORTER_OTLP_HEADERS` env var'ını otomatik okur (Basic auth header burada gider).

## TL;DR

KuyumSmart için **Grafana Cloud Free Tier + OpenTelemetry (OTLP)** stack'i kuracağız.
Self-host (Docker LGTM) yerine Grafana Cloud çünkü: sıfır altyapı, prod'dan da
çalışır, ücretsiz tier gerçekten cömert (10k metrics series + 50GB log + 50GB trace

- 14 gün retention) ve OpenTelemetry-native. Backend `dotnet` OTel SDK ile her şeyi
  (metrics + logs + traces) tek OTLP endpoint'ine push eder. Lokal geliştirmede
  isteğe bağlı **Aspire Dashboard** (Docker, tek container) ile aynı OTLP verisi
  görselleştirilebilir.

## Önerilen Mimari

```
┌──────────────┐    OTLP/HTTP    ┌────────────────────┐
│ .NET 10 API  │ ───(gzip/TLS)──▶│  Grafana Cloud     │
│ (OTel SDK)   │                 │  - Prometheus      │
└──────┬───────┘                 │  - Loki (logs)     │
       │                         │  - Tempo (traces)  │
       │ aynı OTLP               │  - Alerting        │
       ▼                         └────────────────────┘
┌──────────────┐
│ Aspire Dash  │ (lokal dev, opsiyonel)
│ (Docker)     │
└──────────────┘
```

**Neden Grafana Cloud (self-host LGTM yerine):**

- Sıfır ops yükü, prod erişimi gün 1'den itibaren çalışır
- Free tier ticari kullanım için izinli, kredi kartı gerektirmez
- Aynı endpoint dev + prod'dan kullanılabilir (env-based)
- Grafana Cloud Free: 10k metrics series, 50GB logs, 50GB traces, 50k frontend
  sessions, 14 gün retention, 3 active user
- KuyumSmart ölçeğinde free tier muhtemelen hiç aşılmaz

**Neden OpenTelemetry (vendor-neutral):**

- Vendor lock-in yok — yarın self-host'a geçilirse tek satır env değişir
- .NET 10 native (System.Diagnostics.Metrics + ActivitySource zaten kullanılıyor)
- Mevcut Serilog korunur, üstüne OTel köprüsü eklenir

---

## Faz 1 — Grafana Cloud Hesabı & Stack Hazırlığı

1. Kullanıcı `grafana.com/auth/sign-up` üzerinden ücretsiz hesap açar (kredi
   kartı yok), bir stack oluşturur (örn `kuyumsmart-prod`).
2. **Connections → Add new connection → OpenTelemetry (OTLP)**'den tek satırlık
   OTLP credentials üretir (Instance ID + API token). Endpoint formatı:
   `https://otlp-gateway-prod-eu-west-2.grafana.net/otlp` + Basic auth header.
3. Bu değerler **secret** — kullanıcı `.env` dosyasına ekler, repo'ya commit
   edilmez (mevcut `DotNetEnv` zaten `.env`'i okuyor, `Program.cs:8`).

**Çıktı:** İki env değişkeni:

- `OTEL_EXPORTER_OTLP_ENDPOINT`
- `OTEL_EXPORTER_OTLP_HEADERS` (`Authorization=Basic <base64(instanceId:token)>`)

---

## Faz 2 — Backend OpenTelemetry Entegrasyonu

### 2.1 NuGet paketleri (parallel — `Directory.Packages.props` + `Api.csproj`)

Eklenecek paketler (en güncel stable):

- `OpenTelemetry.Extensions.Hosting` ✅
- `OpenTelemetry.Exporter.OpenTelemetryProtocol` (OTLP/HTTP) ✅
- `OpenTelemetry.Instrumentation.AspNetCore` (HTTP server traces + metrics) ✅
- `OpenTelemetry.Instrumentation.Http` (outbound HttpClient) ✅
- `OpenTelemetry.Instrumentation.EntityFrameworkCore` (EF Core query traces) ✅
- `OpenTelemetry.Instrumentation.Runtime` (GC, thread pool, JIT metrics) ✅
- `OpenTelemetry.Instrumentation.Process` (CPU/RAM) ✅ (1.15.1-beta.1 — sadece beta sürümü mevcut)
- `OpenTelemetry.Instrumentation.SqlClient` (SQL Server — Infrastructure'da `UseSqlServer`) ✅
- `Serilog.Sinks.OpenTelemetry` (mevcut Serilog log'larını OTLP'ye köprüler) ✅
- `OpenTelemetry.Instrumentation.AWS` (S3 + CloudFront trace'leri — ürün fotoğrafı upload flow'u) ✅

**Değerlendirilip reddedilen diğer paketler (KuyumSmart'ta kullanılmıyor):**
`StackExchange.Redis` (Redis yok), `Hangfire`/`Quartz` (background job scheduler yok),
`GrpcNetClient` (gRPC client yok), `ElasticsearchClient` (Elasticsearch yok),
`ConfluentKafka`/`MassTransit` (message bus yok), `EventCounters` (Runtime+Process zaten kapsıyor).

Önce `dotnet list package --outdated` benzeri kontrolle güncel sürümler tespit
edilecek; **NuGet skill'i** kullanılarak `dotnet add package` ile eklenecek
(repo kuralı: manuel csproj edit yok).

### 2.2 Yeni dosya: `backend/Api/Extensions/OpenTelemetryExtensions.cs`

`AddOpenTelemetryObservability(IConfiguration, IWebHostEnvironment)` extension
metodu. İçerikte:

- `ResourceBuilder.CreateDefault().AddService(serviceName, serviceVersion)`
  ile `service.name`, `service.version`, `deployment.environment` (Dev/Prod)
  kaynak attribute'ları
- `WithTracing(...)`:
  - `AddAspNetCoreInstrumentation` (filter: `/healthz`, `/readyz`, `/metrics`
    path'leri trace dışı bırakılır — gürültü ve kota tasarrufu)
  - `AddHttpClientInstrumentation`
  - `AddEntityFrameworkCoreInstrumentation(o => o.SetDbStatementForText = true)`
  - `AddSource("KuyumSmart.*")` — custom `ActivitySource`'lar için
  - Sampling: production'da `ParentBasedSampler(TraceIdRatioBasedSampler(0.1))`
    (%10), dev'de `AlwaysOnSampler` — kota koruması
  - `AddOtlpExporter` (Protocol = HttpProtobuf, env'den endpoint/headers)
- `WithMetrics(...)`:
  - `AddAspNetCoreInstrumentation` (RED metrics: rate/errors/duration)
  - `AddHttpClientInstrumentation`
  - `AddRuntimeInstrumentation`, `AddProcessInstrumentation`
  - `AddMeter("KuyumSmart.*")` — domain metrics için
  - `AddOtlpExporter`
- **Log köprüsü: Serilog `WriteTo.OpenTelemetry()` sink — C# kodunda yapılandırılır.**
  `Logging.AddOpenTelemetry()` (Microsoft OTel logging bridge) **kullanılmaz**.
  Tercih nedeni:
  - `serviceInstanceId` (`Guid.NewGuid()` at startup) hem OTel SDK resource'una hem de
    Serilog sink resource attributes'una programatik olarak geçilir; bu sayede traces/metrics/logs
    Grafana'da aynı `service.instance.id` üzerinden join edilebilir.
  - Endpoint yoksa sink kayıt edilmez (conditional no-op); `appsettings.json`'da alan açılmasına gerek kalmaz.
  - Header parsing (`OTEL_EXPORTER_OTLP_HEADERS`) programatik olarak yapılıp sink'e ve
    tüm exporterlara geçilir.
  - Serilog'un mevcut enricher'ları (request logging, identity context, span correlation)
    kayıpsız OTLP'ye akar.
    Uygulama: `ConfigureSerilogOpenTelemetrySink()` extension metodu, `Program.cs`'deki
    bootstrap `Log.Logger = new LoggerConfiguration()...` zincirinde `dotnet run` öncesinde çağrılır.

### 2.3 `Program.cs` değişiklikleri (~3 satır)

`builder.Services.AddOpenTelemetryObservability(builder.Configuration, builder.Environment);`
— `AddSecurity()`'den hemen önce. Mevcut `UseObservabilityRequestLogging` ve
`UseIdentityEnrichment` aynen kalır (Serilog → OTLP köprüsü sayesinde
log'larda enrichment görünür).

### 2.4 `appsettings.json` & `.env`

- `appsettings.json` → `OpenTelemetry:ServiceName: "kuyumsmart-api"` ve sampling
  varsayılanları
- `appsettings.Production.json` → sampling oranı override
- `.env.example` → OTLP env değişken şablonu (gerçek değerler `.env`'de, gitignore'da)

### 2.5 Domain/business metrics — minimal başlangıç

`Application/Common/Telemetry/KuyumSmartTelemetry.cs` tek dosyasında `Meter`, `ActivitySource`,
`Metrics` ve `Tags` iç sınıfları bir arada tutuldu (iki ayrı dosya yerine).

Uygulanan metrikler:

- `kuyumsmart.products.created` (Counter, tag: tenant_id) ✅
- `kuyumsmart.images.uploaded` (Counter) ✅
- `kuyumsmart.tenants.active` (ObservableGauge) ✅ — `BusinessMetricsService` 60s'de bir refresh
- `kuyumsmart.subscriptions.status{subscription_status}` (ObservableGauge) ✅ — in-memory snapshot

`ActivitySource` tanımlandı ve OTel pipeline'a register edildi (`AddSource("KuyumSmart.*")`),
ancak henüz hiçbir handler'da `StartActivity()` çağrısı yapılmadı. Custom span kullanımı
ileriki bir adım olarak beklemede.

**Tag cardinality kontrolü:** `tenant_id` düşük kardinaliteye sahip (yüzler), o
yüzden tag olarak güvenli. Yüksek kardinaliteli alanlar (user_id, product_id)
asla metric tag'i değil — trace attribute olarak kalmalı.

---

## Faz 3 — Lokal Geliştirme (Aspire Dashboard, opsiyonel ama önerilir)

`docker-compose.observability.yml` (yeni dosya, repo root):

- Servis: `aspire-dashboard` (`mcr.microsoft.com/dotnet/aspire-dashboard:latest`)
  — port 18888 (UI), 4317 (gRPC OTLP), 4318 (HTTP OTLP)
- Tek container, kalıcı volume yok (lokal debug için yeterli)
- Anonim auth (sadece localhost binding)

`StartKuyumSmart.ps1`'e opsiyonel `-WithObservability` switch eklenir; aktifse
docker compose up -d ve API env override (`OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4318`).
Default kapalı — kullanmak isteyen aktive eder.

---

## Faz 4 — Pre-built Dashboards & Alerts

Grafana Cloud'da:

1. **Application Observability** uygulaması otomatik olarak `service.name` üzerinden
   service map, RED metrics, slow endpoints dashboard'larını oluşturur — sıfır
   konfigürasyon.
2. **Drilldown**: trace → span → ilişkili log (TraceID korelasyonu otomatik,
   çünkü OTel context Serilog log'una yazılır)
3. Manuel oluşturulacak dashboard'lar:
   - **KuyumSmart Business**: tenant başına ürün sayısı, aktif abonelik dağılımı,
     en yoğun saatler
   - **DB Performance**: EF Core query latency p50/p95/p99, en yavaş query'ler
4. Alerts (Grafana Cloud Alerting, ücretsiz):
   - 5xx error rate > %1 (5 dk pencere) → e-posta
   - p95 latency > 1s (5 dk pencere) → e-posta
   - DB connection failure → e-posta
   - Kontak yöntemi: Grafana Cloud → Alerting → Contact points → Email

---

## Scope Sınırı — Bu Plan Dışı Bırakılanlar

- **Frontend Faro/RUM (browser observability):** Ayrı PR — Angular tarafı için
  `@grafana/faro-web-sdk`. Şimdilik backend tamamlanırsa öncelik kaybetmez.
- **Database Observability ($51/host):** Free tier'da 3 host saat, ama Grafana
  Agent kurmak gerekiyor — ileride. EF Core instrumentation zaten temel query
  metriklerini veriyor.
- **Synthetic monitoring / k6 load tests:** Ayrı disiplin, başka PR.
- **Grafana Cloud Profiles (continuous profiling):** İleride; .NET pyroscope
  desteği henüz olgunlaşmadı.
- **Production AWS deployment hooks (CloudFormation):** Mevcut deploy zaten env
  variable'ları kullanıyor, OTLP env'leri secret manager'dan beslenecek — ama
  CloudFormation güncellemesi bu plana dahil değil; deploy yapısını gördükten
  sonra ayrıca plan yapılır.

---

## Relevant Files

- `backend/Api/Program.cs` — `AddOpenTelemetryObservability` çağrısının
  `AddSecurity`'den önce eklendiği yer (line ~38-42 civarı)
- `backend/Api/Extensions/OpenTelemetryExtensions.cs` — **YENİ**, tüm OTel
  konfigürasyonu burada (mevcut `ObservabilityExtensions.cs` Serilog için kalır)
- `backend/Api/Extensions/ObservabilityExtensions.cs` — değiştirilmez; Serilog
  request logging korunur
- `backend/Api/appsettings.json` + `appsettings.Production.json` — Serilog
  bölümüne `OpenTelemetry` sink eklenir, yeni `OpenTelemetry` config bölümü
- `backend/Api/Api.csproj` ve `backend/Directory.Packages.props` — NuGet'ler
  (`dotnet add package` ile, manuel edit yok)
- `backend/Application/Common/Telemetry/KuyumSmartTelemetry.cs` — **YENİ dosya**, Meter + ActivitySource + Metrics counter'ları + Tags tek sınıfta
- `backend/Infrastructure/Services/Telemetry/BusinessMetricsService.cs` — **YENİ dosya**, ObservableGauge'ları barındıran BackgroundService
- Örnek inject kullanımı: `backend/Application/Products/Create/CreateProductCommand.cs`
  handler'ında counter artırma (1 örnek + diğerleri için pattern)
- `.env.example` — yeni OTEL env değişkenleri için şablon
- `docker-compose.observability.yml` — **YENİ**, repo root, sadece Aspire Dashboard
- `StartKuyumSmart.ps1` — opsiyonel `-WithObservability` switch'i

---

## Verification

1. **Build:** `dotnet build backend/KuyumSmart.slnx -nologo` — sıfır warning/error
2. **Local OTLP smoke test:** `docker compose -f docker-compose.observability.yml up -d`
   → API'yi `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4318` ile çalıştır →
   `http://localhost:4201` üzerinden 5-10 istek at → `http://localhost:18888`
   Aspire dashboard'unda traces / metrics / logs üçünün de geldiğini doğrula
3. **Grafana Cloud smoke test:** Üretim env'leri ile API'yi başlat → 1 dk
   bekle → Grafana Cloud → **Explore → Metrics**: `http_server_request_duration_seconds_bucket{service_name="kuyumsmart-api"}`
   sorgusu sonuç döndürmeli
4. **Trace korelasyonu:** Bir API isteğinin trace'inde span'a tıklandığında
   "Logs for this span" panelinde Serilog log'larının ilişkilendirildiği
   görülmeli (TraceID ile)
5. **Domain metric:** Bir ürün create et → `kuyumsmart_products_created_total{tenant_id="X"}`
   metriğinin Grafana'da arttığını doğrula
6. **Sampling verify:** Production sampling %10, dev %100 — dashboard'da
   span sayısı / istek sayısı oranıyla teyit
7. **Alert smoke test:** Test alert kuralı (`vector(1) > 0`) yaratıp e-postanın
   ulaştığını doğrula, sonra sil
8. **Health check exclude:** `/healthz` ve `/readyz` Grafana trace listesinde
   görünmemeli (filter doğrulaması)
9. **Lint frontend:** Bu plan frontend'e dokunmaz, ama yine de
   `cd angular && npm run build` regression olmadığını doğrular

---

## Decisions

- **Stack:** Grafana Cloud (managed, free tier) — self-host LGTM **REDDEDİLDİ**
  (ops yükü, KuyumSmart şu an tek API + tek DB, ölçek free tier'a sığar)
- **Instrumentation:** OpenTelemetry SDK (vendor-neutral) — `prometheus-net`
  **REDDEDİLDİ** (sadece metrics, log/trace yok)
- **Log bridge:** Serilog → `Serilog.Sinks.OpenTelemetry` (mevcut enrichment'lar
  ve LogContext korunur). Alternatif olan `Logging.AddOpenTelemetry` mevcut
  Serilog kurulumunu bypass ederdi — **REDDEDİLDİ**
- **Auth:** Grafana Cloud SaaS — kullanıcı kendi Grafana hesabıyla giriş yapar,
  rol yönetimi Grafana tarafında. Lokalhost-only kısıtlaması yok, prod'dan da
  erişilir (kullanıcının istediği gibi)
- **Lokal dev tool:** Aspire Dashboard tek container, opsiyonel — Grafana
  Cloud'a dev verisi göndermek de mümkün ama free tier kotasını koruma adına
  lokal Aspire önerilir

---

## Future Plans

Adversarial review (Faz 2.5 BusinessMetrics implementasyonu sonrası, 4 model paralel) sonucunda kabul edilen ama bu PR'a alınmayan iyileştirmeler. Hepsi pragmatik — bugün ihtiyaç değil, ölçek/şartlar değişince devreye girecek.

1. **SQL-side aggregation for subscription status** — şu anki `BusinessMetricsService` her 60s'de tüm tenant'ların `Subscription + Periods + Payments` graph'ını belleğe çeker (`AsSplitQuery()` ile Cartesian patlama önlendi). ~2-3k tenant'a kadar rahat; üzerinde:
   - **Çözüm A:** Domain event'lerle güncellenen `ComputedStatus` kolonu / materialize edilmiş snapshot tablosu — gauge sadece `GROUP BY status COUNT(*)` çeker. En temiz; ama domain event altyapısı + migration gerektirir.
   - **Çözüm B:** `GetStatusSnapshot` mantığını T-SQL'e taşımak — single source of truth bozulur, reddedildi (bugün için).
   - **Tetikleyici:** `Subscriptions` tablo satır sayısı > ~5000 ya da refresh süresi > 1s.

2. **EF Core instrumentation derinleştirme** — ✅ Paket eklendi (`OpenTelemetry.Instrumentation.EntityFrameworkCore`); `AddEntityFrameworkCoreInstrumentation()` ile çağrılıyor. Mevcut paket sürümü (1.15.1-beta.1) `SetDbStatementForText` gibi property'leri sunmuyor — varsayılanlarla çalışıyor. **İleride değerlendirilecekler:**
   - **Custom EF metric'leri**: SDK kutudan `db.client.operation.duration` histogram'ı verir; ek olarak `kuyumsmart.ef.savechanges.duration` (Histogram) veya `kuyumsmart.ef.changetracker.size` (ObservableGauge) lazım olursa interceptor / `DbContext.SavingChanges` event üzerinden eklenir. Tetikleyici: dashboard'da p95 SaveChanges latency'sini ayrı görme ihtiyacı.
   - **Query compile cache hit ratio**: EF Core 10'da `DbContext.Model.GetCompiledQueryCache` üzerinden ölçülebilir; sadece "neden bu request yavaş" diye bakıldığında compile-cache miss şüphesi varsa eklenir.
   - **Çift span sorunu**: SqlClient (ham SQL) ve EF (entity context) span'leri kardeş değil, EF parent + SqlClient child olarak nest olur — bu istenen davranış, çift sayım değil.

3. **`tenants.active` isim revizyonu** — şu anki anlamı: "soft-delete edilmemiş tenant sayısı". "Active" kelimesi ileride "ödeme yapan abone" diye yorumlanırsa karışıklık çıkar. O zaman ya `kuyumsmart.tenants.count` (toplam) + `kuyumsmart.tenants.paying` (subscribed) ayrı gauge'lar olur, ya da bu metrik `tenants.count` olarak yeniden adlandırılır.

4. **Metrics pipeline health gauge** — `kuyumsmart.metrics.refresh.last_success_timestamp` veya `..._failures_total` counter. Refresh sürekli fail ederse şu an sadece `LogWarning` var; cached değerler taze görünür ama bayat olur. Stale-metrics alerting senaryosu kritikleşirse eklenir.

5. **Local-timezone aware status cutoff** — `RefreshAsync` tek bir UTC `today` kullanıyor. UTC gece yarısı civarında, billing day'i lokal timezone'a bağlı tenant'lar için ±24h sınıflandırma drift olabilir. Per-tenant TZ bilgisi domain'e girerse bu hesap da TZ-aware yapılmalı; şu anki tek-TZ deployment'ta önemsiz.

6. **Pre-aggregated snapshot for high-cardinality metrics** — gelecekte tenant başına metric (ör. `kuyumsmart.products.per_tenant`) eklenecekse cardinality patlaması önlemek için aggregator pattern (top-N tenants + "other" bucket) ya da exemplars'a geçilmeli. Şimdilik tüm tenant-tag'li metric'ler counter (toplanabilir, low-cardinality değil).

---

## Further Considerations

1. **DB Driver tespiti:** KuyumSmart Npgsql mı SqlClient mı? Faz 2.1'deki paket
   seçimi buna bağlı. Plan onaylandıktan sonra `Infrastructure/DependencyInjection.cs`
   kontrol edilir, doğru paket eklenir. (önerilen: `dotnet ef` çıktısından bak)
2. **Sampling oranı:** Production %10 default önerildi. Trafik düşükse (yeni
   SaaS) %100'e çekilebilir; önemli olan 50GB trace kotasını aşmamak. Free
   tier sınırına yaklaşılırsa dinamik olarak düşürülür.
3. **Frontend RUM (Faro) öncelik:** Bu plan tamamen backend. Frontend
   observability'yi de aynı PR'a alalım mı yoksa ayrı plan mı? **Önerim: ayrı
   PR** — bu plan zaten kapsamlı, Faro Angular standalone bootstrap'ına dokunur,
   ayrı odaklanma hak ediyor.
