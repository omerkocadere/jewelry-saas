# Sipariş Takip — Raporlar (design)

**Date:** 2026-10-26 · **Module:** `TenantModules.OrderTracking` · **For:** Ünal Bey (Eli Star, PROD tenant 6), a
surprise from the user — he never asked for it.

## Why

Ünal Bey runs a personalised-jewellery web shop (ikas, DHL) plus WhatsApp orders, all tracked in the Sipariş Takip
panel. The panel answers "where is this order"; nothing answers "how is the business doing, and where is the
workshop stuck". KuyumSmart's own counter has rich owner reports (`features/dashboard`: trend with last year, sales
calendar, rhythm, mix, rankings, records, period table with delta badges). The user wants the same richness for
Sipariş Takip: **as many useful charts and tables as the data honestly supports** — the user explicitly rejected a
trimmed six-card version.

Success: Ünal Bey opens it on his phone and learns something he did not know — e.g. that his orders take ~8 days to
leave, that 21:00–22:00 is his busiest hour, which products and provinces carry the tenant.

## What the data really holds (measured 2026-10-26)

Test DB tenant 6 is a copy of Eli Star's ikas data; PROD tenant 6 counts match.

- ~1,000 orders since **2026-09-23** (import window = connect day − 30). About two months of history.
- `ShippedAt` is reliable (every shipped/delivered web order has it). **`DeliveredAt` is not** (delivered − shipped
  averages −0.08 days — it is a sync stamp, not a delivery time). → no delivery-time chart.
- Order → ship time on shipped orders: min 3, **mean 8.3**, max 22 days; mode 7–8. The list's hard-coded "late after
  3 days" (`order-list.ts` `LATE_AFTER_DAYS`) therefore marks nearly every order — a judgment number nobody gave.
- `Total`, `PaymentMethod`, `City`, `CustomerOrderCount`, line `Plating`, catalogue kind/group/fulfilment: filled.
- Payment mix (count): kapıda nakit 39 %, kapıda kart 29 %, kart 23 %, havale 9 %.
- `CustomerOrderCount`: 95 % are first orders.
- Hour of day: clear peaks at 15:00 and 21–22:00.
- **Production stages: 0 pieces staged. Calls: 0.** Returned: 0 (27 cancelled). These features exist but are unused yet,
  so their charts must read well when empty or all-in-one-bucket.

## Goals

1. One page, `/order-tracking/reports`, menu row "Raporlar" in the Sipariş Takip section.
2. A "right now" section independent of any period, then period-driven sections.
3. Every figure defined once, on the server, from the stored orders — no ikas call.
4. Mobile-first: built at 375 px, one column; cards widen into a grid on desktop.
5. Reuse the counter reports' building blocks (`ChartCard`, delta badge, ranking/period table patterns) rather than
   inventing new ones; the ApexCharts MCP (`apexcharts_get_reference` / `validate_config`) is consulted for every chart
   shape `ChartCard` does not draw yet.

## Non-goals

- No map. ApexMaps has no Turkey pack (world/US/EU/… only); a province map needs our own GeoJSON, a new package and a
  licence. Provinces are a bar chart + a table instead.
- No delivery-time figures (data unreliable, above).
- No change to the order list's 3-day red in this work (see open question 1).
- No export/PDF, no cache layer, no new stored data, no migration.

## Anti-goals

- A figure that silently lies: last year's comparison is drawn as the counter reports draw it — **zero where there is
  no data** (the user's explicit choice, same as `sales-panel.ts`), no special "no data" gap or note.
- A "late" threshold picked by us. Lateness is measured against the tenant's own history (below).
- A wall of identical cards: each section has one reading, said in its card title/help.

## Definitions (server-side, one place)

All days are **tenant days** (`AtTenant()`, `TimeProvider.GetTenantToday()`), like `TrackedOrderReadModel.DelayDays`.

- **Sale order** — `Kind == NewSale`. Resend/repair are counted separately ("Yeniden gönderim", "Tamir"), never as
  sales.
- **Sipariş (count)** — sale orders placed in the window (`OrderedAt`), **excluding Cancelled**.
- **Ciro** — sum of `Total` (lines + shipping fee) of **every order of any kind** placed in the window that is
  neither Cancelled nor Returned. *(My call: "net" turnover — a returned parcel brought no money, but its resend
  (`ResendOf` copies prices and fee, paid by transfer) did, on the resend's own day. A repair is usually free, so it
  adds its `Total`, typically 0.)*
- **Ortalama sepet** — Ciro ÷ the orders it summed.
- **Parça** — sum of line `Quantity` over the counted orders.
- **İptal / İade** — sale orders placed in the window now Cancelled / Returned; rates over all sale orders placed.
- **Kargoya çıkış süresi** — `DelayDays` of an order that has `ShippedAt` (so a ship-after date counts from its day,
  exactly as the list does). Window membership by `ShippedAt`.
- **Normal süre (P90)** — the 90th percentile of kargoya çıkış süresi over orders shipped in the **last 90 days**;
  null when fewer than 20 such orders. *(My call: 90/20 — record both in `docs/DASHBOARD-THRESHOLDS.md` style, as
  judgment.)*
- **Uzun bekleyen** — an open order whose `DelayDays` > P90. When P90 is null the tile says there is not enough
  history yet.
- **Channel** — WhatsApp / Web. **Payment** — `PaymentMethod` (null shown as "Belirtilmemiş").
- **Product** — a line's `CatalogProductId` (lines without one grouped under their `ProductName`); kind, group(s),
  fulfilment from the catalogue. A product in several groups counts in each group.
- **Customer** — `CustomerKey` (both channels already carry it). New vs returning: `CustomerOrderCount == 1` vs `> 1`.

## The page

Header: title "Raporlar", a period picker (Son 7 gün · Bu hafta · Bu ay · **Son 30 gün (default)** · Son 3 ay ·
Bu yıl · Aralık), and a one-line note under it: *"Kayıtlar 23 Eylül 2026'dan başlıyor."* — the first stored order's
tenant day, from the response. *(My call: one factual line, not a per-chart gap; it explains why "Bu yıl" looks short
without bending the charts.)*

Comparison for the period: the previous window of equal length, and the same dates one year earlier.

### 1. Şimdi (ignores the period)

- **Tiles** (2-up on phone): Bugün gelen (web / WhatsApp split) · Kargo bekleyen (open sale+resend+repair orders, with
  "en eskisi N gün") · Uzun bekleyen (open orders over P90, red when > 0; help explains P90 in words: "Son 90 günde
  siparişlerinin %90'ı N günde çıktı.") · Bugün aranacak (`CallBackOn <= today`) · Havale bekleniyor (WhatsApp
  `PaymentStatus == Awaiting`: count + ₺).
- **Bekleyenlerin yaşı** — column chart of open orders by days waiting, buckets 0–1, 2–3, 4–5, 6–7, 8–10, 11–14, 15+;
  an x-axis annotation (or highlighted bars) marks where P90 falls.
- **Atölye** — column chart of open orders' pieces by production stage (stages in Turkish alphabetical order as
  everywhere), plus "Aşaması yok". Tooltip/subtitle: the oldest piece's days on that stage (`StageSetAt`). Today this
  is one bar "Aşaması yok: 396" — that is the honest reading and a nudge.

### 2. Dönem özeti

- **Summary table** in the counter's period-table style: rows Sipariş, Parça, Ciro, Ortalama sepet, WhatsApp payı,
  İptal, İade, Yeniden gönderim, Tamir, Ortalama kargoya çıkış süresi; columns *Bu dönem · Önceki dönem · Geçen yıl*,
  delta badges per `DASHBOARD-THRESHOLDS.md` #15 (`> 5 %` earns colour). On a phone the columns stack per row.
- **Sipariş trendi** — area chart, metric toggle Adet / Ciro; the total + the comparison series "Geçen yıl"
  (dashed, `comparison: true`). Daily buckets for windows ≤ 62 days, weekly beyond.
- **Kanal trendi** — line chart, Web and WhatsApp, same metric and grain. *(My call: a separate chart, because two
  filled areas over each other read as a third colour — `ChartCard`'s own note.)*
- **Kanal** — donut Web / WhatsApp (by the toggle's metric).
- **Ödeme yöntemi** — donut by count; beside it a bar of cancel+return rate per payment method (cash-on-delivery
  refusals are the classic jewellery-COD loss — the chart says it if the data does).

### 3. Atölye ve kargo

- **Kargoya çıkış süresi dağılımı** — column chart, one bar per day count for orders shipped in the window; caption in
  words: "Yarısı N günde, %90'ı M günde çıktı." with the median and P90 marked.
- **Haftalık çıkış süresi** — line of the weekly median (and P90) over the stored history: is the workshop speeding up
  or slowing down. Weekly regardless of the period (a daily median of a handful of parcels is noise).

### 4. Ne zaman geliyor

- **Saat × gün** — heatmap, 7 weekdays × 24 hours, orders placed in the window (`ChartCard` heatmap), with a channel
  switch **Hepsi (default) / Web / WhatsApp** (the user: WhatsApp must show too). Caption: "WhatsApp siparişinde
  saat, siparişin panele yazıldığı saattir." — a WhatsApp order's clock is when staff typed it (`ordered-at.ts`), so
  the switch lets the reader see customers (Web) apart from data entry (WhatsApp).
- **Sipariş takvimi** — the counter's year calendar heatmap (364 days, orders per day), ignoring the period.

### 5. Ürünler

- **Tür payı** — donut by kind (pieces).
- **Grup** — horizontal bar, top groups by pieces (rest folded per `MAX_CHART_SERIES` style).
- **Stok / Çizim** — donut by pieces.
- **Kaplama** — donut by `Plating` (GOLD, silver …), pieces.
- **En çok satan ürünler** — `p-table`: thumbnail (ikas image 180), product, kind, pieces, ciro, share %, cancel+return
  count; top 10 with "Tümünü göster".

### 6. Müşteriler ve bölgeler

- **İller** — horizontal bar of the top 10 provinces by orders + a full `p-table` (il, sipariş, ciro, pay) behind
  "Tüm iller".
- **Yeni / tekrar gelen** — donut by orders.
- **En çok sipariş verenler** — `p-table` top 10 customers (name, channel, orders, ciro), name opening the customer
  drawer (`CustomerKey`), as everywhere else.

### 7. Rekorlar

En iyi gün / hafta / ay by order count and by ciro over all stored history, each with its date — the counter's
`records` pattern.

## Shape of the build

- **Backend:** one query `GetOrderTrackingReportQuery(From, To)` (`Application/OrderTracking/Reports/`), one DTO
  carrying every section, one endpoint `GET /api/order-tracking/reports` in a **new** endpoint file (the peer session
  has staged changes in `Api/Endpoints/OrderTracking.cs`), `TenantAdminPolicy` + module `OrderTracking`. The handler
  loads a narrow projection of **all** the tenant's stored orders and lines (Rekorlar needs all history, the
  year-ago column needs the window one year back) and aggregates in memory — a tenant of Eli Star's size is a few
  thousand rows a year. *(Revisit only if a tenant passes ~50k orders/year.)* Validator: `From <= To`, window ≤ 400 days.
- **Lower is better:** İptal, İade and kargoya çıkış süresi rise in red, fall in green — the delta badge needs that
  direction (check `delta-badge` for an existing option before adding one).
- **Customer links:** only a WhatsApp customer has a record, so only their names open the customer drawer; a web
  customer's name is plain text — as in the order list.
- **Access:** owner only (`TenantAdmin`) like `/reports`, route behind `adminGuard`. *(My call: the counter's reports
  are owner-only and this one shows turnover.)*
- **Frontend:** `features/order-tracking/reports/` — page component + one component per section where it carries
  logic; pure functions (bucketing, comparisons) in `.ts` files with specs. Extend `ChartCard` only where a section
  needs a shape it lacks (horizontal bar, annotations) — each extension checked against the ApexCharts MCP.
- **Empty states:** every card renders with zero data (new tenant, unused stages) — a sentence, not a blank plot.
- **Localization:** all 6 files. **Client:** regenerate with Orval (watch the CRLF trap). **Docs:** a "Reports" section
  in `docs/order-tracking/ORDER-TRACKING.md`, thresholds into `docs/DASHBOARD-THRESHOLDS.md`.
- **Verify:** backend tests for every definition above (SQL tests, Docker on), `ng test`/lint/build, 375×667 browser
  check on tenant 6's test data.

## Left to the builder

Card order inside a section, colours (from `ChartCard`'s palette), exact bucket edges if the data argues for others,
whether a section is its own component, help-text wording (facts, no advice, no "·" in UI text).

## Open questions for the user

1. The order list reds an order after a fixed 3 days, but Eli Star's orders take ~8. Should the list use the same
   "longer than the tenant's normal (P90)" rule as this page? (Not part of this build unless the user says so.)
