# `SummaryCard` Refactor Önerisi

**Tarih:** 2026-07-20
**Durum:** Öneri — uygulanmadı, karar bekliyor
**Nereden çıktı:** Rapor sayfasına tartı ağırlığı eklenirken `badge` alanı kullanılamadı; sonrasında yapılan denetim daha derin bir sorun ortaya çıkardı.

---

## Özet

`shared/ui/summary-card` iki farklı çağıranın ihtiyacını tek bileşende taşımaya çalışıyor ve bunu bayrak + gömülü varsayımla yapıyor. Sonuç: bir alan ölü, bir alan tek çağırana aşırı uydurulmuş, ve üçüncü bir ihtiyaç doğduğunda ekip bileşeni esnetmek yerine **bağımsız bir kopya yazmış**.

---

## Ölçülen gerçekler

Aşağıdakilerin hepsi kod taramasıyla doğrulandı, tahmin değil.

### Tüketiciler — sadece iki feature

| Çağıran | Kullanım |
| --- | --- |
| `features/admin/reports/reports.html:54` | 1 yer |
| `features/platform/dashboard/dashboard.html:179, 192, 206` | 3 yer |

### `inlineSubtitle` — ölü konfigürasyon

`SummaryCardData.inlineSubtitle?: boolean` arayüzde tanımlı ve şablonda **canlı bir dal açıyor** (`summary-card.html:8` ve `:30`), ama uygulamada onu `true` yapan **tek bir çağıran yok**. Yani bakımı yapılan, test yüzeyi olan, okurken kafa karıştıran bir dal kimseye hizmet etmiyor.

### `badge` — tek çağırana uydurulmuş

`badge`'i kullanan tek yer `dashboard.ts:127` ve `:134` — ikisi de "son 7 gün" artış göstergesi. Şablon bunu **sabit `pi-arrow-up` ikonuyla** render ediyor (`summary-card.html:24`). Yani "bu sayı bir artıştır" varsayımı paylaşılan bileşenin içine gömülmüş.

Bunun bedeli somut: rapor sayfasında tartı ağırlığını has ağırlığının yanına koymak istediğimizde `badge` semantik olarak kullanılamadı — bir ağırlığın yanında yukarı ok yanlış bilgi verir. `subtitle` slotuna düşüldü. Yani ikinci çağıran, birinci çağıranın varsayımı yüzünden workaround'a itildi.

### Ayrışma zaten olmuş

`features/inventory/inventory-scan-report/inventory-summary-card/` **tamamen bağımsız** bir bileşen: kendi `InventorySummaryCardData` arayüzü, kendi şablonu, `SummaryCard`'a hiçbir referansı yok. Envanter kartına ihtiyaç duyulduğunda paylaşılan bileşen esnetilmemiş, yenisi yazılmış.

Bu, "her yerde kullanılması bileşeni ağırlaştırıyorsa ayrı bileşenlere ihtiyacımız var" tezinin kod tabanındaki kanıtı.

---

## Sorunun özü

`SummaryCard` şu an üç şeyi birden yapıyor:

1. **Ortak iskelet** — başlık, değer, ikon, renk. Bunu herkes istiyor.
2. **İkincil satır** — ama iki farklı biçimde (`subtitle` düz metin / `badge` ok+sayı+etiket), aralarında seçim bir bayrakla değil, hangi alanın dolu olduğuyla yapılıyor.
3. **Yerleşim kararı** — `inlineSubtitle` ile, ki kimse kullanmıyor.

(2) ve (3) bileşene ait değil. İkincil satırın **ne olduğunu** yalnızca çağıran bilir.

---

## Seçenekler

### A — İçerik projeksiyonu (önerilen)

`SummaryCard` iskeleti render eder, ikincil satırı çağıran verir:

```html
<!-- summary-card.html -->
<p class="text-xs sm:text-sm font-medium mb-1">{{ data().title }}</p>
<p class="text-2xl sm:text-3xl font-bold tabular-nums">{{ data().value | number }}</p>
<ng-content />
```

```html
<!-- dashboard: artış göstergesi -->
<app-summary-card [data]="card">
  <p class="text-xs mt-2 flex items-center gap-1">
    <i class="pi pi-arrow-up text-xs"></i>
    <span class="font-semibold tabular-nums">{{ card.newLast7Days | number }}</span>
    <span>{{ t('dashboard.last7Days') }}</span>
  </p>
</app-summary-card>

<!-- reports: tartı ağırlığı -->
<app-summary-card [data]="card">
  <p class="text-xs sm:text-base mt-2 font-bold">{{ card.grossLabel }}</p>
</app-summary-card>
```

**Kazanç:** `badge`, `subtitle`, `inlineSubtitle` üçü birden arayüzden düşer. Gömülü ok varsayımı yok olur. Yeni bir ikincil satır ihtiyacı bileşene prop eklemeden karşılanır.
**Bedel:** 4 çağrı yeri şablon değişikliği alır; ortak metin stilleri çağıranlara dağılır (bir utility sınıfıyla toparlanabilir).

### B — Sadece budama (minimum müdahale)

- `inlineSubtitle`'ı sil (arayüz + şablon dalı) — kimse kullanmıyor, risk sıfır.
- `badge`'in ikonunu opsiyonel yap: `badge: { value, label, icon? }`, varsayılan `pi-arrow-up`.

**Kazanç:** Küçük, hızlı, çağıranları kırmıyor. Ölü dal gider, ok varsayımı esner.
**Bedel:** İkili slot yapısı (`subtitle` vs `badge`) ve hangisinin kazandığı belirsizliği kalır. Kök neden durur.

### C — Dokunma

Bugün çalışıyor. Bedeli: bir sonraki çağıran da workaround'a itilir veya `InventorySummaryCard` gibi dördüncü bir kopya doğar.

---

## Öneri

**A**, uzun vadede doğru olan. Bileşen "kart iskeleti" olur, "hangi ikincil bilgi" kararını çağıranlara bırakır — ki bu karar zaten onların.

Acele edilmeyecekse **B**'nin ilk maddesi (`inlineSubtitle` silme) tek başına ve hemen yapılabilir: ölü kod, hiçbir çağıranı etkilemiyor, tek başına bir değer üretiyor.

---

## Bağlantılı açık karar

Rapor sayfası çalışmasından devreden ayrı bir soru: `SummaryCardData.value` şu an `| number` varsayılanıyla (`1.0-3`) render ediliyor. Sayım kartlarında doğru ("683"), ağırlık kartlarında ondalık dolgusu kayboluyor ("743,9" — "743,90" değil).

İki hane şart görülürse `valueFormat?: string` eklemek gerekir. **Bu, yukarıda eleştirilen türden bir prop değil** — miktar tipine göre gerçekten değişen ve bileşenin bilemeyeceği bir bilgi. Ama A seçeneği uygulanırsa değer render'ı da çağırana geçebileceği için, önce A kararı verilmeli.

Aynı kökün üçüncü belirtisi: bileşen artık `value`'yu `| number` ile basıyor. Bugünkü çağıranların hepsi sayım geçirdiği için doğru çalışıyor, ama bileşen elindeki sayının **ne olduğunu** bilmiyor — ileride bir yıl değeri geçirilirse `2026` sessizce `2.026` olur. Bu, `badge`'in gömülü artış oku varsayımıyla aynı sınıftan bir sorun: `SummaryCard` semantiği olmayan bir veriye semantik atfediyor. A seçeneği (içerik projeksiyonu) bunu da kökünden çözer, çünkü değerin nasıl gösterileceği çağıranda kalır.
