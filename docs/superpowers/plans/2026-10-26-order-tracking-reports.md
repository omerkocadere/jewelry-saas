# Sipariş Takip — Raporlar Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A `/order-tracking/reports` page for the owner — "now" tiles, a period summary with comparisons, and ~20 charts and tables built from the stored orders.

**Architecture:** One read endpoint returns one DTO. The handler loads a narrow projection of the tenant's orders and hands it to a pure, static builder (`OrderTrackingReportBuilder.Build`) that owns every definition in the spec, so each definition is unit-tested without a database. The window is resolved on the server from a period choice in tenant days; the Angular page only picks the period and maps DTO parts to `ChartCard` configs through pure functions.

**Tech Stack:** .NET 10, EF Core, MediatR, FluentValidation, xUnit (SQL tests need Docker) · Angular 22 (standalone, zoneless, signals, `rxResource`), PrimeNG 22, Tailwind v4, ApexCharts 8.4 through `shared/ui/chart-card`, Orval.

**Spec:** `docs/superpowers/specs/2026-10-26-order-tracking-reports-design.md`

## Global Constraints

- All days are **tenant days**: `DateTimeOffset.AtTenant()` and `TimeProvider.GetTenantToday()`; weeks start Monday.
- **Sale order** = `Kind == NewSale`. **Sipariş** counts sale orders placed in the window, excluding Cancelled.
- **Ciro** = sum of `Total` of every order (any kind) placed in the window that is neither Cancelled nor Returned.
- **Kargoya çıkış süresi** = `TrackedOrderReadModel.DelayDays` of an order with `ShippedAt`; window membership by `ShippedAt`.
- **P90 / median**: nearest rank on ascending values, `index = ceil(q·n) − 1`. **Normal süre** = P90 over orders shipped in the last 90 days; null below 20 such orders.
- Last year's comparison is drawn as the counter's reports draw it: zero where there is no data. No gap and no per-chart note. One header line names the first stored order's day.
- Owner only: `TenantAdminPolicy` on the endpoint, `adminGuard` on the route, the menu row behind `session.isTenantAdmin()`.
- UI text: facts, no advice, no "·" separators; help beside a figure is `<app-explain>`, never a tooltip.
- Mobile-first: build at 375 px, verify at 375×667 with Playwright before done.
- **No commits** — the user commits ("commit yapma ben demeden"). The tree is shared with peer sessions that have staged work: never switch branch, never stage, never touch `Api/Endpoints/OrderTracking.cs` or `core/api/order-tracking/order-tracking.service.ts` by hand.
- 5122/4201 are the user's (see `.claude/CLAUDE.md`). Build with `--artifacts-path src/backend/Tests/bin/alt`; regenerate the client from a second backend on 5123 built from the working tree on a throwaway Docker DB (memory `build-while-backend-runs`), and restore unchanged CRLF files afterwards (memory `orval-regen-line-endings-trap`).

## Review Focus

1. **An order placed between 21:00 and 24:00 UTC** belongs to the next tenant day and the next tenant hour (UTC+3). Pinned in Task 1 (days) and Task 3 (hours).
2. **A tenant with no orders at all.** `Build([])` returns zeros, empty lists and null records/P90 without throwing, and every card shows an empty sentence instead of a blank plot. Pinned in Task 1 and Task 7.
3. **A window whose year-ago dates include 29 February.** `AddYears(-1)` maps 2028-02-29 to 2027-02-28, and the day series stays aligned. Pinned in Task 1.
4. **Division by zero.** Ortalama sepet with no revenue orders, WhatsApp payı with zero orders, a delta against 0, and a rate on a payment method with no orders all read as "—" or no badge, never NaN or ∞. Pinned in Task 6.
5. **A custom range From > To, or longer than 400 days**, is refused with a field-keyed 400. Pinned in Task 4.

---

### Task 1: Report builder — window, period figures, day series, payments

**Files:**
- Create: `src/backend/Application/OrderTracking/Reports/ReportInput.cs` — projection records
- Create: `src/backend/Application/OrderTracking/Reports/GetOrderTrackingReport/OrderTrackingReportDto.cs` — every DTO record (all tasks add to it)
- Create: `src/backend/Application/OrderTracking/Reports/OrderTrackingReportBuilder.cs`
- Test: `src/backend/Tests/OrderTracking/OrderTrackingReportBuilderTests.cs` (plain `[Fact]`, no Docker)

**Interfaces:**
- Produces:
  ```csharp
  public enum ReportPeriod { Last7Days = 1, ThisWeek = 2, ThisMonth = 3, Last30Days = 4, Last3Months = 5, ThisYear = 6, Custom = 7 }
  public sealed record ReportWindow(DateOnly From, DateOnly To)          // inclusive tenant days
  {
      public static ReportWindow Resolve(ReportPeriod period, DateOnly today, DateOnly? from, DateOnly? to);
      public ReportWindow Previous();   // same length, ending the day before From
      public ReportWindow YearAgo();    // From.AddYears(-1) .. To.AddYears(-1)
  }
  public sealed record ReportLine(int? CatalogProductId, string ProductName, string? ImageId, int Quantity,
      decimal LineTotal, string? Plating, int? StageId, DateTimeOffset? StageSetAt);
  public sealed record ReportOrder(int Id, OrderChannel Channel, OrderKind Kind, TrackedOrderStatus Status,
      DateTimeOffset OrderedAt, DateOnly? SpecialShipDate, DateTimeOffset? ShippedAt, DateTimeOffset? CancelledAt,
      DateTimeOffset? DeliveredAt, decimal Total, OrderPaymentMethod? PaymentMethod, OrderPaymentStatus? PaymentStatus,
      string City, string CustomerKey, string CustomerName, int? CustomerId, int CustomerOrderCount,
      DateOnly? CallBackOn, IReadOnlyList<ReportLine> Lines);
  public sealed record ReportCatalogProduct(int Id, string Name, string? ImageId, string? Kind,
      CatalogFulfilment? Fulfilment, IReadOnlyList<string> Groups);
  public sealed record ReportStage(int Id, string Name);
  public sealed record ReportInput(IReadOnlyList<ReportOrder> Orders, IReadOnlyList<ReportCatalogProduct> Catalog,
      IReadOnlyList<ReportStage> Stages);
  public static class OrderTrackingReportBuilder
  {
      public static OrderTrackingReportDto Build(ReportInput input, ReportWindow window, DateOnly today);
  }
  ```
  DTO records added in this task:
  ```csharp
  public sealed record ReportFiguresDto(int Orders, int Placed, int Pieces, decimal Revenue, int RevenueOrders,
      int WebOrders, int WhatsAppOrders, decimal WebRevenue, decimal WhatsAppRevenue, int Cancelled, int Returned,
      int Resends, int Repairs, double? AverageShipDays);
  public sealed record ReportDayDto(DateOnly Day, int WebOrders, int WhatsAppOrders, decimal Revenue,
      int LastYearOrders, decimal LastYearRevenue);
  public sealed record ReportPaymentDto(OrderPaymentMethod? Method, int Orders, decimal Revenue, int Cancelled, int Returned);
  public sealed record OrderTrackingReportDto(DateOnly From, DateOnly To, DateOnly Today, DateOnly? FirstOrderDay,
      ReportFiguresDto Current, ReportFiguresDto Previous, ReportFiguresDto LastYear,
      IReadOnlyList<ReportDayDto> Days, IReadOnlyList<ReportPaymentDto> Payments /* later tasks append parameters */);
  ```

`ReportWindow.Resolve` presets, `today` included: Last7Days = today−6..today; ThisWeek = Monday..today; ThisMonth = the 1st..today; Last30Days = today−29..today; Last3Months = today.AddMonths(−3).AddDays(1)..today; ThisYear = 1 Jan..today; Custom = from..to as given (validated in Task 4). `Placed` counts every sale order placed, cancelled included; `Cancelled` and `Returned` count sale orders placed in the window that are now in that status. `Resends` and `Repairs` count orders of those kinds placed in the window. `AverageShipDays` is the mean ship time of orders *shipped* in the window, or null. `LineTotal` is `UnitPrice × Quantity`.

- [ ] **Step 1: Write the failing tests** in `OrderTrackingReportBuilderTests` with a private `Order(...)` factory that builds a `ReportOrder` with defaults (web, NewSale, Open, 1 line ₺1.000, İstanbul):
  - `Resolve_Last30Days_EndsToday_AndSpans30Days` → today 2026-10-26 gives 2026-09-27..2026-10-26.
  - `Resolve_ThisWeek_StartsMonday` → today Sunday 2026-10-25 gives 2026-10-19..2026-10-25.
  - `Previous_IsTheSameLength_EndingTheDayBefore` → 09-27..10-26 gives 08-28..09-26.
  - `YearAgo_MapsLeapDay_ToFebruary28` → 2028-02-29..2028-03-01 gives 2027-02-28..2027-03-01.
  - `Revenue_SkipsCancelledAndReturned_AndCountsAResendOnItsOwnDay` → a sale ₺1.000 returned, a resend ₺1.000 open, a sale ₺500 cancelled: `Revenue == 1000`, `RevenueOrders == 1`, `Orders == 1` (the returned sale), `Placed == 2`, `Cancelled == 1`, `Returned == 1`, `Resends == 1`.
  - `AnOrderAt2130Utc_IsTheNextTenantDay` → `OrderedAt` 2026-10-25T21:30Z lands in the `Days` row for 2026-10-26.
  - `Days_CoverEveryDayOfTheWindow_WithLastYearAligned` → a 3-day window gives 3 rows; an order exactly one year earlier fills `LastYearOrders` on the matching row.
  - `Payments_GroupByMethod_NullIncluded` → two CashOnDelivery orders (one cancelled) and one null: rows `(CashOnDelivery, Orders 1, Cancelled 1)` and `(null, Orders 1)`.
  - `Build_WithNoOrders_ReturnsZerosAndNoFirstDay` → `Current.Orders == 0`, `FirstOrderDay == null`, `Days.Count == window length`.
- [ ] **Step 2: Run the tests and see them fail**
  Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter FullyQualifiedName~OrderTrackingReportBuilderTests`
  Expected: build errors (types not defined).
- [ ] **Step 3: Implement** `ReportWindow`, `ReportPeriod`, the input records, these DTOs, and `OrderTrackingReportBuilder.Build` covering the figures for the three windows, `Days`, `Payments` and `FirstOrderDay`. Tenant day of an instant = `DateOnly.FromDateTime(x.AtTenant().DateTime)`.
- [ ] **Step 4: Run the tests and see them pass** (same command). Expected: all green.
- [ ] **Step 5: Checkpoint** — no commit (the user commits).

### Task 2: Report builder — now, workshop, shipping

**Files:**
- Modify: `src/backend/Application/OrderTracking/Common/TrackedOrderReadModel.cs:179-191` — add the field overload
- Modify: `OrderTrackingReportBuilder.cs`, `OrderTrackingReportDto.cs`
- Test: `OrderTrackingReportBuilderTests.cs`; `TrackedOrderDelayDaysTests.cs` must stay green unchanged

**Interfaces:**
- Consumes: Task 1's types.
- Produces:
  ```csharp
  internal static int? DelayDays(DateTimeOffset orderedAt, DateOnly? specialShipDate, TrackedOrderStatus status,
      DateTimeOffset? shippedAt, DateTimeOffset? cancelledAt, DateTimeOffset? deliveredAt, DateOnly today);
  // the entity overload calls this one — one definition
  public sealed record ReportCountDto(int Days, int Orders);
  public sealed record ReportStageDto(int? StageId, string? Name, int Pieces, int? OldestDays);
  public sealed record ReportNowDto(int TodayWeb, int TodayWhatsApp, int Waiting, int? OldestWaitingDays,
      int? NormalDays, int LongWaiting, int CallsDue, int AwaitingPayments, decimal AwaitingAmount,
      IReadOnlyList<ReportCountDto> WaitingByDays, IReadOnlyList<ReportStageDto> Stages);
  public sealed record ReportShipWeekDto(DateOnly WeekStart, int Orders, int MedianDays, int P90Days);
  public sealed record ReportShippingDto(IReadOnlyList<ReportCountDto> Distribution, int? MedianDays, int? P90Days,
      IReadOnlyList<ReportShipWeekDto> Weeks);
  // OrderTrackingReportDto gains: ReportNowDto Now, ReportShippingDto Shipping
  ```

Definitions: `Waiting` = orders with `Status == Open`, any kind. `OldestWaitingDays` = max `DelayDays` among them. `LongWaiting` = open orders with `DelayDays > NormalDays` (0 when NormalDays is null). `CallsDue` = open orders with `CallBackOn <= today`. `AwaitingPayments` / `AwaitingAmount` = WhatsApp orders, not Cancelled, `PaymentStatus == Awaiting`, with their count and the sum of their `Total`. `WaitingByDays` = open orders grouped by `DelayDays`, ascending. `Stages` = lines of open orders grouped by `StageId` (null = no stage), `Pieces` = sum of `Quantity`; `OldestDays` = `today − min(StageSetAt tenant day)`, null for the no-stage row; ordered by `Name` under `StringComparer.Create(new CultureInfo("tr-TR"), false)` with the null row last; every stage in `input.Stages` appears, even with 0 pieces. `Distribution` and its median/P90 cover orders shipped in the window. `Weeks` covers every Monday-week of the whole history holding at least one shipped order.

- [ ] **Step 1: Write the failing tests:**
  - `NormalDays_IsTheP90OfTheLast90Days` → 20 shipped orders with ship days 1..20 gives `NormalDays == 18` (ceil(0.9·20) − 1 = index 17).
  - `NormalDays_IsNull_Below20ShippedOrders` → 19 orders gives null and `LongWaiting == 0`.
  - `LongWaiting_CountsOpenOrdersPastNormal` → normal 18; open orders waiting 18 and 19 days give `LongWaiting == 1`.
  - `ShipTime_CountsFromTheShipAfterDay` → placed 10-01, ship-after 10-05, shipped 10-08 gives a distribution row `(3, 1)`.
  - `Median_IsTheLowerMiddle` → ship days [2, 4, 6, 8] gives `MedianDays == 4`.
  - `Stages_ListEveryStage_AndTheUnstagedLast` → stages "Sevke hazır", "Hazırlanıyor" with pieces only unstaged gives rows `Hazırlanıyor 0, Sevke hazır 0, null n`.
  - `AwaitingPayments_SkipCancelledAndWebOrders`.
- [ ] **Step 2: Run them and see them fail.**
- [ ] **Step 3: Implement** the overload (the entity version delegates to it) and the `Now` and `Shipping` parts.
- [ ] **Step 4: Run them and see them pass**, together with `TrackedOrderDelayDaysTests`.
- [ ] **Step 5: Checkpoint.**

### Task 3: Report builder — timing, products, customers, records

**Files:** Modify `OrderTrackingReportBuilder.cs` and `OrderTrackingReportDto.cs`; test in `OrderTrackingReportBuilderTests.cs`.

**Interfaces:**
- Produces:
  ```csharp
  public sealed record ReportHourDto(OrderChannel Channel, int IsoWeekday /*1 = Monday*/, int Hour, int Orders);
  public sealed record ReportCalendarDayDto(DateOnly Day, int Orders);
  public sealed record ReportShareDto(string? Name, int Pieces);
  public sealed record ReportProductDto(int? CatalogProductId, string Name, string? ImageUrl, string? Kind,
      int Pieces, decimal Revenue, int CancelledOrReturned);
  // ReportInput gains: string? MerchantId — ImageUrl = IkasImages.Url(MerchantId, imageId, IkasImages.Thumbnail)
  public sealed record ReportCityDto(string City, int Orders, decimal Revenue);
  public sealed record ReportCustomerDto(string CustomerKey, string Name, OrderChannel Channel, int? CustomerId,
      int Orders, decimal Revenue);
  public sealed record ReportCustomersDto(int NewOrders, int ReturningOrders, IReadOnlyList<ReportCustomerDto> Top);
  public sealed record ReportRecordDto(DateOnly Start, decimal Value);
  public sealed record ReportRecordsDto(ReportRecordDto? DayByOrders, ReportRecordDto? DayByRevenue,
      ReportRecordDto? WeekByOrders, ReportRecordDto? WeekByRevenue, ReportRecordDto? MonthByOrders,
      ReportRecordDto? MonthByRevenue);
  // OrderTrackingReportDto gains: IReadOnlyList<ReportHourDto> Hours, IReadOnlyList<ReportCalendarDayDto> Calendar,
  //   IReadOnlyList<ReportShareDto> Kinds, Groups, Fulfilment, Plating, IReadOnlyList<ReportProductDto> Products,
  //   IReadOnlyList<ReportCityDto> Cities, ReportCustomersDto Customers, ReportRecordsDto Records
  ```

Definitions: `Hours` covers every order placed in the window, any kind or status, by tenant clock; only non-zero cells are sent. `Calendar` covers the 364 days ending today, counting sale orders that are not cancelled; only days with orders are sent. Products, the shares and cities count the *Sipariş* orders of the window (sale, not cancelled); their revenue counts only the orders that make up Ciro. A product's `Kind`, `Fulfilment` and `Groups` come from `input.Catalog` by `CatalogProductId`. An uncatalogued line is keyed by `ProductName`, and its kind, groups and fulfilment are null. A product in two groups counts in both. `Fulfilment.Name` is `"Stock"`, `"Drawing"` or null, and the client translates it. `CancelledOrReturned` counts lines of sale orders placed in the window that are now Cancelled or Returned. Lists are ordered by pieces/orders descending, then name. `Customers.Top` holds the 10 keys with the most Sipariş orders; `Name` and `CustomerId` come from that key's latest order. New vs returning is `CustomerOrderCount == 1` vs `> 1`. Records cover all history: sale orders not cancelled for counts, the Ciro rule for revenue; null when there are no orders.

- [ ] **Step 1: Write the failing tests:**
  - `Hours_UseTheTenantClock` → an order at 2026-10-20T19:15Z (Tuesday) gives `(Web, 2, 22, 1)`.
  - `AProductInTwoGroups_CountsInBoth`.
  - `AnUncataloguedLine_IsItsOwnProduct`.
  - `TopCustomers_AreTenAtMost_ByOrders`.
  - `Records_PickTheBestDayWeekAndMonth` → weeks start Monday.
  - `Calendar_Spans364DaysEndingToday` → an order 365 days ago is left out.
- [ ] **Step 2: Run them and see them fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run all `OrderTrackingReportBuilderTests` and see them pass.**
- [ ] **Step 5: Checkpoint.**

### Task 4: Query, validator, endpoint

**Files:**
- Create: `src/backend/Application/OrderTracking/Reports/GetOrderTrackingReport/GetOrderTrackingReportQuery.cs` (query + handler)
- Create: `.../GetOrderTrackingReport/GetOrderTrackingReportQueryValidator.cs`
- Create: `src/backend/Api/Endpoints/OrderTrackingReports.cs`
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json` — only if a `PropertyName.*` key for the two dates is missing (grep `PropertyName.From` / `StartDate` first and reuse what exists)
- Test: `src/backend/Tests/OrderTracking/GetOrderTrackingReportTests.cs` (`[Collection(SqlServerCollection.Name)]`, `[RequiresDockerFact]`)

**Interfaces:**
- Consumes: Tasks 1–3.
- Produces: `public sealed record GetOrderTrackingReportQuery(ReportPeriod Period, DateOnly? From = null, DateOnly? To = null) : IQuery<OrderTrackingReportDto>, ITenantScoped;` and `GET /api/order-tracking/reports?Period=&From=&To=` → `OrderTrackingReportDto`. The OpenAPI tag is `OrderTrackingReports`, so Orval writes `@core/api/order-tracking-reports/order-tracking-reports.service` with `getOrderTrackingReport`.

The handler projects `context.TrackedOrders` (tenant query filter), its lines (`UnitPrice * Quantity` as `LineTotal`), the catalogue (kind name, fulfilment, group names), the stages and `OrderTrackingSettings.MerchantId` (as `TrackedOrderReadModel` reads it), with `AsNoTracking`. It calls `ReportWindow.Resolve(request.Period, timeProvider.GetTenantToday(), request.From, request.To)` and then `OrderTrackingReportBuilder.Build`. The endpoint class mirrors `OrderTracking`: `RequiredModule => TenantModules.OrderTracking`, `RoutePrefix => "/api/order-tracking/reports"`, `AddEndpointFilter<NoStoreEndpointFilter>()`, `RequireAuthorization(SecurityExtensions.TenantAdminPolicy)`, `MapGet(GetOrderTrackingReport, string.Empty).Produces<OrderTrackingReportDto>(200).ProducesValidationProblem()`.

Validator: `Period` in enum. When `Period == Custom`: `From` and `To` required, `From <= To`, `To.DayNumber − From.DayNumber < 400`. When not Custom, both must be null.

- [ ] **Step 1: Write the failing tests:**
  - `TheReport_ReadsOnlyTheCallersTenant` → two tenants with one order each; tenant A's report has `Current.Orders == 1` and no trace of tenant B's city.
  - `TheReport_ProjectsLinesAndCatalogue` → a catalogued line with a kind and group gives a `Kinds` row with that name.
  - Validator facts, without Docker: `Custom_WithoutDates_IsRefused`, `Custom_FromAfterTo_IsRefused`, `Custom_400Days_IsRefused`, `Preset_WithDates_IsRefused`.
- [ ] **Step 2: Run them and see them fail.**
- [ ] **Step 3: Implement** the query, validator and endpoint.
- [ ] **Step 4: Run** `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt` (0 errors) and `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter FullyQualifiedName~OrderTracking` with Docker running. Expected: green, 0 skipped.
- [ ] **Step 5: Checkpoint.**

### Task 5: Client, route, menu, page shell

**Files:**
- Regenerate: `src/angular/src/app/core/api/` (new `order-tracking-reports/` and the `report*` models)
- Modify: `src/angular/src/app/features/order-tracking/order-tracking.routes.ts` — `reports` route with `canMatch: [adminGuard]`, before `:id/edit`
- Modify: `src/angular/src/app/core/layout/menu-items.ts` — row `order-tracking-reports` (icon `pi pi-chart-bar`, `/order-tracking/reports`) inside the existing `rowsIf(session.isTenantAdmin(), …)` before settings; update `menu-items.spec.ts` section expectations
- Create: `src/angular/src/app/features/order-tracking/reports/order-reports.ts` + `.html`
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json` — `nav.orderTrackingReports`, `nav.desc.orderTrackingReports`, `orderTracking.reports.*`, plus the route title key the other order-tracking titles use

**Interfaces:**
- Consumes: `OrderTrackingReportsService.getOrderTrackingReport({ Period, From, To })`.
- Produces: `OrderReports` page holding `period = signal<ReportPeriod>('Last30Days')`, `range = signal<DateRange>(null)` (used when Custom), `report = valueOr(resource, null)`; it passes `report()` into the section components of Tasks 7–8 as `[report]`.

Header: `app-page-header` titled "Raporlar". In its actions sits the period picker, a `p-select` of the seven periods with Custom revealing a range `p-datepicker` (`completeRangeOnly`, `formatDay` from `@shared/utils/date-range`), and a refresh button. Under the header, when `FirstOrderDay` is set: "Kayıtlar {{day}} tarihinden başlıyor." Loading shows skeletons, an error shows `app-load-error`, both like `sales-analysis.html`. Check the picker against the PrimeNG MCP (`get_component select`/`datepicker`, `validate_usage`) per memory `primeng-first-use-the-plugin`; a `p-select` of strings needs `{ name }` options for Turkish filtering only if filtering is on (it is off here).

- [ ] **Step 1:** Regenerate the client per Global Constraints. Then `git status` must show only the new files plus models whose content really changed, with no CRLF-only diffs.
- [ ] **Step 2:** Add the route, the menu row, the i18n keys and the page shell. Update `menu-items.spec.ts` to expect `order-tracking-reports` between customers and settings for an owner and to leave it out for staff.
- [ ] **Step 3:** Run `cd src/angular; npx ng test --include src/app/core/layout/menu-items.spec.ts` and `npm run lint`. Expected: green.
- [ ] **Step 4: Checkpoint.**

### Task 6: Chart plumbing — horizontal bars, lower-is-better deltas, pure mappers

**Files:**
- Modify: `src/angular/src/app/shared/ui/chart-card/chart-card.ts` — `horizontal?: boolean` on `SingleSeriesConfig` (bar only)
- Modify: `src/angular/src/app/shared/ui/delta-badge/delta.ts` — `deltaReading(change, running, locale, lowerIsBetter = false)` swaps `up`/`down` tones (the arrow still follows the sign); `toneOf` unchanged
- Test: `src/angular/src/app/shared/ui/delta-badge/delta.spec.ts`
- Create: `src/angular/src/app/features/order-tracking/reports/report-charts.ts` + `report-charts.spec.ts`

**Interfaces:**
- Produces (in `report-charts.ts`):
  ```ts
  export const WAITING_BUCKETS: readonly (readonly [number, number | null])[] = [[0,1],[2,3],[4,5],[6,7],[8,10],[11,14],[15,null]];
  export function bucketWaiting(rows: ReportCountDto[]): { label: string; value: number }[];
  export function foldWeeks(days: ReportDayDto[]): ReportDayDto[];             // Monday-weeks, Day = the Monday
  export function trendGrain(days: ReportDayDto[]): 'day' | 'week';            // 'day' when days.length <= 62
  export function hourGrid(hours: ReportHourDto[], channel: 'all' | 'Web' | 'WhatsApp'): { weekday: number; cells: number[] }[]; // 7 × 24, zeros filled
  export function share(part: number, whole: number): number | null;          // null when whole is 0
  export function averageBasket(f: ReportFiguresDto): number | null;
  export function lossRate(p: ReportPaymentDto): number | null;               // (Cancelled + Returned) / (Orders + Cancelled), null at 0
  export function change(current: number, base: number): number | null;       // percent; null when base is 0
  ```

- [ ] **Step 1: Write the failing specs:**
  - `deltaReading(+12, false, 'tr-TR', true).tone === 'down'`, and the icon is still `pi-arrow-up`.
  - `bucketWaiting([{days:0,orders:2},{days:9,orders:1},{days:30,orders:4}])` gives values `[2,0,0,0,1,0,4]`.
  - `trendGrain` is `'day'` for 62 rows and `'week'` for 63; `foldWeeks` sums a Sunday into its Monday's week.
  - `hourGrid([], 'all')` gives 7 rows of 24 zeros; the WhatsApp filter drops web cells.
  - `share(1, 0) === null`, `averageBasket` with `RevenueOrders 0` is null, `change(5, 0) === null`.
- [ ] **Step 2: Run** `npx ng test --include "src/app/features/order-tracking/reports/**" --include src/app/shared/ui/delta-badge/delta.spec.ts`. Expected: fail.
- [ ] **Step 3: Implement.** For `horizontal`, read the ApexCharts MCP first (`apexcharts_get_reference` for bar, horizontal). Set `plotOptions.bar.horizontal` and move the value formatter to `xaxis.labels`. Run `apexcharts_validate_config` on the options the card builds for one horizontal and one vertical bar, and keep its output for the summary.
- [ ] **Step 4: Run the specs and see them pass.** If the specs or the code under test changed between runs, `rm -rf node_modules/.vitest-cache` first (memory `vitest-cache-stale-red-green`).
- [ ] **Step 5: Checkpoint.**

### Task 7: Sections — Şimdi, Dönem özeti, satış grafikleri

**Files:** Create under `features/order-tracking/reports/`: `now-section.ts/.html`, `period-summary.ts/.html`, `sales-section.ts/.html`. Each takes `report = input.required<OrderTrackingReportDto>()`. Add the i18n keys in all 3 JSON files.

- **NowSection:** tiles through `app-metric-tile` in `[appCardGrid]="2"` on the phone, widening per `card-grid`: Bugün gelen (web / WhatsApp on the second line), Kargo bekleyen (+ "en eskisi N gün"), Uzun bekleyen (accent `error` when > 0; `<app-explain>`: "Son 90 günde siparişlerin %90'ı N günde kargoya çıktı."; when `NormalDays` is null: "Henüz yeterli kargo geçmişi yok."), Bugün aranacak, Havale bekleniyor (count + ₺). Then the chart "Bekleyen siparişler kaç gündür bekliyor" (bar from `bucketWaiting`), and "Atölye: aşamalara göre parça" (bar, "Aşaması yok" for the null row) with oldest days in a line under the plot.
- **PeriodSummary:** a `p-table` with rows Sipariş, Parça, Ciro, Ortalama sepet, WhatsApp payı, İptal, İade, Yeniden gönderim, Tamir, Ortalama kargoya çıkış süresi. Columns: Bu dönem, Önceki dönem, Geçen yıl, each comparison carrying an `app-delta-badge` from `change()`; `lowerIsBetter` for İptal, İade and kargo süresi; `running` = true for the previous-period badge when `To == Today`. At 375 px each row stacks: the label, then the three figures on separate lines (pattern: the counter's `period-table`).
- **SalesSection:** a metric toggle Adet/Ciro (`p-selectbutton`). Under it: "Sipariş trendi", an area chart of the total plus "Geçen yıl" (`comparison: true`). Web and WhatsApp get their own line chart, because `ChartCard` warns that two filled areas over each other read as a third colour; "Kanal trendi", a line chart of Web and WhatsApp; a "Kanal" donut; an "Ödeme yöntemi" donut by orders; and "Ödeme yöntemine göre iptal ve iade" (bar from `lossRate`, in %). Grain from `trendGrain`.
- Every chart with nothing to draw shows `app-empty-state` with one sentence instead of `app-chart-card`.

- [ ] **Step 1:** Build the three sections and wire them into `order-reports.html` in this order.
- [ ] **Step 2:** Run `npm run lint` and `npx ng build`. Expected: no errors, and no new warning about the initial chunk size.
- [ ] **Step 3: Checkpoint.**

### Task 8: Sections — kargo, zamanlama, ürünler, müşteriler, rekorlar

**Files:** Create under `features/order-tracking/reports/`: `shipping-section`, `timing-section`, `products-section`, `customers-section`, `records-section` (`.ts/.html` each). Add the i18n keys in all 3 files.

- **ShippingSection:** "Kargoya çıkış süresi" bar from `Shipping.Distribution` (x = "N gün"), with a `chartLead` line: "Yarısı {{median}} günde, %90'ı {{p90}} günde kargoya çıktı." Then "Haftalık kargoya çıkış süresi", a line chart of MedianDays and P90Days by `WeekStart`.
- **TimingSection:** "Siparişler ne zaman geliyor", a heatmap from `hourGrid`, one row per weekday (Monday on top: ApexCharts stacks the first series at the bottom, so reverse), with a `p-selectbutton` Hepsi/Web/WhatsApp (default Hepsi) and the caption "WhatsApp siparişinde saat, siparişin panele yazıldığı saattir." Then "Sipariş takvimi", the 364-day heatmap from `Calendar`. Build its cells the way `sales-panel.ts` `calendarCells` does, with `minPointWidth: 13` and `emptyLabel` "Sipariş yok".
- **ProductsSection:** donuts Tür, Stok/Çizim and Kaplama; the "Grup" horizontal bar (top 10, the rest summed as "Diğer"); and "En çok satan ürünler", a `p-table` with the `ImageUrl` thumbnail (none when null), product, kind, pieces, ciro, pay % and cancel+return. It shows the top 10, and a "Tümünü göster" toggle reveals the rest.
- **CustomersSection:** the "İller" horizontal bar (top 10) and a "Tüm iller" toggle revealing a `p-table` (il, sipariş, ciro, pay); the "Yeni ve tekrar gelen" donut; and "En çok sipariş verenler", a `p-table` where the name opens the customer drawer when `CustomerId` is set, the same way `order-list` opens it (grep `customer-drawer` usage), and stays plain text otherwise.
- **RecordsSection:** six small figures (en iyi gün/hafta/ay × adet/ciro), each with its date. A week prints its Monday as "8 Haz haftası" and a month as "Haziran 2026", the counter's rule in `sales-panel.ts` `records`.
- Every table scrolls inside its own container at 375 px (`frontend.md`).

- [ ] **Step 1:** Build the five sections and wire them in after Task 7's sections.
- [ ] **Step 2:** Run `npm run lint` and `npm run build`. Expected: clean.
- [ ] **Step 3: Checkpoint.**

### Task 9: Docs, full verification, browser check

**Files:** Modify `docs/order-tracking/ORDER-TRACKING.md` (a "Reports" section: the definitions in Global Constraints and where they live) and `docs/DASHBOARD-THRESHOLDS.md` (rows for the P90 window of 90 days, the 20-order floor, the 62-day day/week grain and the waiting buckets, each marked Judgment or Grounded).

- [ ] **Step 1:** Run the full gate: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`, `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt` (Docker on, 0 skipped), then `cd src/angular; npm run lint; npm run build; TZ=UTC npx ng test`. Expected: all green, and the output goes into the summary.
- [ ] **Step 2: Browser check at 375×667 and desktop** per memory `browser-check-new-code-recipe`: the new API on 5123 and `ng serve` on 4300, signed in as `KUYUMSMART_TENANTADMIN_EMAIL` on a tenant with the OrderTracking module and order data (test DB tenant 6 holds Eli Star's copy; if the admin account is not in tenant 6, use the account that is, read from `settings.local.json`, never asked). Look at every section with Son 30 gün, Bu yıl and a custom range. Confirm there is no horizontal page scroll, the heatmap switch works, and the empty states read right. As StoreStaff, `GET /api/order-tracking/reports` must answer 403.
- [ ] **Step 3:** Run the `update-reference` skill.
- [ ] **Step 4:** Leave 5122/4201 as found, close 5123/4300 by PID, and list every touched file for the user (memory `list-every-changed-file`). No commit.
