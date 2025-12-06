# RateAgent - Mimari Dokümantasyon

## Channel: Producer-Consumer Pattern

### Genel Bakış

RateAgent, modern .NET'in `System.Threading.Channels` API'sini kullanarak **asenkron producer-consumer** pattern'i uygular. Bu yapı, veri akışını thread-safe ve performanslı bir şekilde yönetir.

### Neden Channel?

```csharp
// ❌ ESKİ YÖNTEM - Senkron List + Lock
private readonly List<RateData> _rates = new();
private readonly object _lock = new();

void OnPriceChanged() {
    lock(_lock) {
        _rates.Add(newRate); // Lock gerekiyor
    }
}

// ✅ YENİ YÖNTEM - Asenkron Channel
private readonly Channel<RateData> _channel = Channel.CreateUnbounded<RateData>();

void OnPriceChanged() {
    _channel.Writer.TryWrite(newRate); // Lock-free, thread-safe
}
```

**Avantajları:**

- ✅ **Thread-Safe:** Manuel lock/mutex gerekmez
- ✅ **Asenkron:** `await foreach` ile async pattern
- ✅ **Backpressure:** Producer çok hızlıysa, consumer yetişene kadar bekler
- ✅ **Separation of Concerns:** Veri üretimi ile tüketimi ayrılır
- ✅ **Performance:** Lock-free optimizasyonlar

### RateAgent'te Kullanım

```
┌─────────────────┐         ┌──────────────────┐         ┌─────────────────┐
│  HaremFetcher   │         │  Channel<Rate>   │         │  HaremWorker    │
│   (PRODUCER)    │────────▶│   (QUEUE)        │────────▶│   (CONSUMER)    │
└─────────────────┘         └──────────────────┘         └─────────────────┘
  WebSocket Event            Thread-Safe Queue            Database Insert
```

#### 1. Producer: HaremFetcher

```csharp
public sealed class HaremFetcher : IAsyncDisposable
{
    private readonly Channel<RateData> _rateChannel;

    public HaremFetcher(...)
    {
        // Sınırsız kapasite, tek okuyucu + tek yazıcı optimizasyonu
        _rateChannel = Channel.CreateUnbounded<RateData>(
            new UnboundedChannelOptions
            {
                SingleReader = true,    // Sadece 1 consumer
                SingleWriter = true     // Sadece 1 producer
            }
        );
    }

    // Consumer için public reader
    public ChannelReader<RateData> RateReader => _rateChannel.Reader;

    private void OnPriceChanged(SocketIOResponse response)
    {
        // WebSocket'ten veri geldiğinde kuyruğa yaz
        if (TryParseRate(..., out var rate))
        {
            _rateChannel.Writer.TryWrite(rate); // ← PRODUCER
        }
    }
}
```

#### 2. Consumer: HaremWorker

```csharp
public sealed class HaremWorker(..., HaremFetcher fetcher) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await fetcher.ConnectAsync(stoppingToken);

        // Channel'dan veri oku (async stream)
        await foreach (var rate in fetcher.RateReader.ReadAllAsync(stoppingToken))
        {
            // ← CONSUMER: Kuyruktaki her veriyi işle

            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RateAgentDbContext>();

            db.ExchangeRates.Add(rate.ToEntity());
            await db.SaveChangesAsync(stoppingToken);
        }
    }
}
```

### Channel Konfigürasyonu

#### Unbounded vs Bounded

```csharp
// UNBOUNDED (Kullanılan) - Sınırsız kapasite
Channel.CreateUnbounded<RateData>()
// ✅ Avantaj: Producer asla bloklanmaz
// ⚠️ Risk: Memory dolabilir (çok hızlı producer + yavaş consumer)

// BOUNDED (Alternatif) - Sınırlı kapasite
Channel.CreateBounded<RateData>(capacity: 100)
// ✅ Avantaj: Memory koruması
// ⚠️ Risk: Producer bloklanır (kuyruk doluysa)
```

**RateAgent'te neden Unbounded?**

- WebSocket her 1-3 saniyede veri gönderir (yavaş producer)
- Database insert hızlı (consumer yavaş değil)
- Memory riski yok

#### SingleReader & SingleWriter

```csharp
new UnboundedChannelOptions
{
    SingleReader = true,  // Sadece HaremWorker okuyor
    SingleWriter = true   // Sadece HaremFetcher yazıyor
}
```

**Performance optimizasyonu:**

- Channel internal'da lock mekanizmalarını basitleştirir
- ConcurrentQueue yerine daha basit veri yapıları kullanabilir
- **Yanlış kullanım:** Birden fazla reader/writer varsa `false` olmalı

### Lifecycle Management

#### Channel Kapatma

```csharp
public async ValueTask DisposeAsync()
{
    // Channel'ı kapat - artık yeni veri kabul edilmez
    _rateChannel.Writer.Complete();

    // Consumer'da ReadAllAsync() döngüsü biter
}
```

#### Consumer Tarafı

```csharp
await foreach (var rate in fetcher.RateReader.ReadAllAsync(stoppingToken))
{
    // Channel kapatıldığında bu döngü temiz bir şekilde biter
}
// Buraya ulaşıldığında channel temiz kapanmıştır
```

### Event Pattern ile Karşılaştırma

#### Event-Based (Alternatif Yöntem)

```csharp
// HaremFetcher.cs
public event Func<RateData, Task>? OnRateReceived;

private void OnPriceChanged(...)
{
    OnRateReceived?.Invoke(rate); // ❌ Senkron/blocking
}

// HaremWorker.cs
fetcher.OnRateReceived += async rate =>
{
    await SaveToDatabase(rate); // WebSocket thread'ini bloklar!
};
```

**Sorun:** Event handler yavaşsa (DB yavaşsa), WebSocket thread'i bekler → bağlantı kopabilir.

#### Channel-Based (Kullanılan Yöntem)

```csharp
// Producer thread
_channel.Writer.TryWrite(rate); // Hemen dönüyor, bloklamıyor

// Consumer thread (ayrı)
await foreach (var rate in channel.Reader.ReadAllAsync())
{
    await SaveToDatabase(rate); // Kendi thread'inde çalışır
}
```

**Avantaj:** Producer ile consumer birbirini bloklamaz. WebSocket thread'i hep responsive.

### Best Practices

1. **Her zaman `await foreach` kullan:**

   ```csharp
   // ✅ Doğru
   await foreach (var item in reader.ReadAllAsync(ct)) { }

   // ❌ Yanlış - blocking
   while (reader.TryRead(out var item)) { }
   ```

2. **Channel'ı dispose et:**

   ```csharp
   _rateChannel.Writer.Complete(); // Consumer'ın bittiğini bildir
   ```

3. **CancellationToken kullan:**

   ```csharp
   await foreach (var rate in reader.ReadAllAsync(stoppingToken))
   {
       // stoppingToken ile graceful shutdown
   }
   ```

4. **SingleReader/SingleWriter optimize et:**
   ```csharp
   // Tek producer + tek consumer → true
   // Birden fazla → false
   new UnboundedChannelOptions { SingleReader = true, SingleWriter = true }
   ```

### Özet

| Özellik           | Channel Pattern           | Event Pattern            |
| ----------------- | ------------------------- | ------------------------ |
| **Thread Safety** | ✅ Built-in               | ❌ Manuel lock gerekir   |
| **Async Support** | ✅ `await foreach`        | ⚠️ Event handler senkron |
| **Backpressure**  | ✅ Otomatik               | ❌ Yok                   |
| **Decoupling**    | ✅ Producer/Consumer ayrı | ⚠️ Tight coupling        |
| **Performance**   | ✅ Lock-free              | ⚠️ Lock gerekebilir      |

**Sonuç:** Modern .NET uygulamalarında producer-consumer pattern için `Channel<T>` **standart yaklaşımdır**. Thread-safe, performanslı ve async-friendly.
