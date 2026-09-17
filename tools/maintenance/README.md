# Bakım

Canlı veritabanında bir kez ya da ara sıra koşulan temizlik araçları. `demo-data/` test ve demo verisi
üretir; buradakiler uygulamanın bıraktığı ölü veriyi kaldırır ve **prod'da** da koşar.

| Ne yapmak istiyorsun | Araç | Hedef DB |
| --- | --- | --- |
| `ExchangeRates`'teki sarrafiye kotasyonlarını (artık okunmayan 12 kod) silmek | `run-purge-retired-rate-codes.ps1` → `purge-retired-rate-codes.sql` | **KuyumSmartTest** (varsayılan) / **KuyumSmart** (`-Target Prod`) |

Ortak kurallar `demo-data/` ile aynı ve aynı yardımcıdan (`tools/_common.ps1`) geliyor:

- Bağlantı **`src/backend/Api/.env`'den** okunur; elle bağlantı dizesi girilmez.
- **Hedef DB adı iki yerde** doğrulanır: `.ps1` bağlantı dizesindeki adı, SQL `DB_NAME()`'i beklenen adla karşılaştırır.
- `-WhatIfOnly` hiçbir şey silmez, yalnızca sayar.

## Sarrafiye kotasyonlarını silmek — `run-purge-retired-rate-codes.ps1`

**Neden.** Sikke artık kiracının has çarpanından (`TenantCoinRates`, yoksa katalogdaki has) × has altın kuruyla
fiyatlanıyor. Sağlayıcının TL/adet sikke kotasyonları (`CEYREK_ESKI` … `ATA5_YENI`) `CurrencyCode`'dan çıktı ve
hiçbir şey onları okumuyor. Uygulama bu satırlara takılmaz: tabloyu okuyan her sorgu SQL içinde bilinen kodlara
filtreli. Yani bu bir **temizlik**, onarım değil. Test DB'de kod başına ~100 bin satır vardı.

**Neden migration'da değil.** `ReplaceCarryingCostWithTransactionProfit` içinde tek `DELETE` olsaydı, milyonlarca
satırlık silme migration transaction'ı boyunca tabloyu kilitlerdi. Tezgâh fiyatı o tablodan okuyor.

**Ne zaman.** **Deploy'dan sonra**, tezgâhın sakin olduğu bir saatte (ör. kapanıştan sonra). Deploy'dan önce koşma:
eski kod sikke fiyatını bu satırlardan okuyor.

```powershell
.\tools\maintenance\run-purge-retired-rate-codes.ps1 -WhatIfOnly                # test: sadece say
.\tools\maintenance\run-purge-retired-rate-codes.ps1                            # test: sil (onay: evet)
.\tools\maintenance\run-purge-retired-rate-codes.ps1 -Target Prod -WhatIfOnly   # prod: sadece say
.\tools\maintenance\run-purge-retired-rate-codes.ps1 -Target Prod               # prod: sil (onay: DB adını yaz)
```

**Nasıl siliyor.** Her parti tek `DELETE TOP (n)`, kendi kısa transaction'ı. Parti 4000 satır (`-BatchSize`):
SQL Server 5000 kilitte tabloyu kilitler, 4000 onun altında. Partiler arası 200 ms (`-PauseMs`). Her parti bir
ilerleme satırı basar. Ctrl+C yalnızca o anki partiyi geri alır; ikinci koşu kalanı siler, yoksa `0` der.

**Dış yazıcı.** `ExchangeRates`'i dolduran SQL job (bkz. `docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md`) bu kodları
yazmaya devam ediyorsa silme sırasında da yeni satır gelir. Script bitişte kalan sayıyı basar. Kalıcı çözüm
yazıcının eşlemesinden bu kodları çıkarmak; o yapılana kadar script ara ara tekrar koşulabilir.
