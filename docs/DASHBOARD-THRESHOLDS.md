# Dashboard Thresholds

Every number on the owner's reports — `/home`, `/reports/sales`, `/reports/stock` — that decides what the
reader is **told**. Change one here and change it in the file beside it — nothing syncs them.

**Grounded** = follows from something checkable. **Judgment** = someone picked it. 11 of the 15 live
thresholds are judgment.

| #   | Threshold                   | Value                                | Where                     |          |
| --- | --------------------------- | ------------------------------------ | ------------------------- | -------- |
| 1   | Critical coverage           | `< 1.5` months                       | `stock-coverage.ts`       | Judgment |
| 2   | Overstocked coverage        | `> 6` months                         | `stock-coverage.ts`       | Judgment |
| 3   | Selling-rate window         | `clamp(tenant age, 30, 90)` days     | `GetTenantReportQuery.cs` | Grounded |
| 4   | Shares counted as level     | `±10%`, relative                     | `stock-action.ts`         | Judgment |
| 5   | Shelf life counted as slow  | `> 1.25 ×` tenant mean                 | `stock-action.ts`         | Grounded |
| 6   | Minimum sales for a verdict | `10` in 12 months                    | `stock-action.ts`         | Judgment |
| 7   | Dead category evidence      | expected `>= 5` sales                | `todo-items.ts`           | Grounded |
| 8   | Ageing stock warning        | `> 20%` past 181 days                | `todo-items.ts`           | Judgment |
| 9   | Slowdown                    | `< 70%` of prior quarter             | `todo-items.ts`           | Judgment |
| 10  | Slowdown volume floor       | `10` a month                         | `todo-items.ts`           | Grounded |
| 11  | Priority-list entry floor   | `5` sales in the window              | `todo-items.ts`           | Judgment |
| 12  | ~~Priority-list length~~    | removed — the list is uncapped       | `todo-items.ts`           | —        |
| 13  | Rate window                 | `30` days vs the 30 before           | `pulse-metrics.ts`        | Judgment |
| 14  | Twelve-month section gate   | `10` sales **and** `2` active months | `stock-action.ts` · `sales-panel.ts` | Judgment |
| 15  | Change earns a colour       | shown `> 5%`, either way            | `delta-badge/delta.ts`    | Judgment |
| 16  | Metal has a column          | sold in the 12 months                | `metals-traded.ts`        | Judgment |

## Rules behind the values

- **#3** — `monthlyRate = recentSaleCount ÷ (recentSalesDays ÷ 30)`. Days, not calendar months. Capped at
  tenant age (from first *stocked* product); floored at 30 so a three-day-old tenant is not divided by 0.1
  months. The window ships as `TenantReportDto.RecentSalesDays` — a rate needs both halves.
- **#4** — relative, not fixed points: 20% vs 19% is level, 0.9% vs 0.7% is a third clear.
- **#5** — the tenant's own mean, not a day count. The mean is unit-weighted, so half the rows sit just
  above it and the 1.25 margin is what stops "two days over" reading as a problem. Applied both ways
  (`d > 1.25B` slow, `1.25d < B` fast). It averages sold pieces only, so it is optimistic.
- **#4 / #5 / #6** — measured on shelf sales: barcoded pieces. A çeyrek sold out of the drawer is in
  every sales figure and in none of the three, because nothing in the case stands behind it.
- **#6 / #14** — one constant (`MIN_SALES`), two uses. Raising one raises both.
- **#7** — `expected = (category's share of the case) × (everything sold in the window)`. Self-calibrates
  on tenant size, volume and window; fixed-proportion guards do not, and declare every category dead on a
  16-product tenant. Five, not three: at an expectation of 3 a Poisson zero has 5% odds, a coin flip across
  ten categories; 5 drops it under 1% each.
- **#8** — cannot fire in a tenant's first six months; #7 covers that gap.
- **#9** — the *complete* prior month, or the rule fires on the 1st of every month.
- **#11** — a sold-out category with one sale computes to zero months of cover and would open the urgent
  group ahead of one that genuinely empties next week.
- **#13** — the period selector changes the **unit, not the window**: `Günlük`/`Haftalık`/`Aylık` divide
  the same 30-day measurement by 30, 30/7 and 1, so the comparison badge is identical at every grain.
  Every rate prints its window in the card subtitle. Suppressed when the tenant is younger than two windows.
- **#14** — the second condition is not redundant: 10 sales in one bucket is at most 31 days of history.
  The rate strip sits **outside** this gate so a first-month tenant sees something true.
- **#15** — measured on the *rounded* percentage the badge prints, so "5%" is never blue in one tile and
  red in another. Inside the band the arrow and sign stay and only the verdict goes: a slow minute is not
  a bad day. Applies to `kind: 'delta'` badges only; a tally ("12 new") is always blue. **A stretch
  still short of the one it is set beside (`comparedWhileRunning`, `period-report.ts`) earns green but
  never red**: sales only accumulate, so it can prove it beat that stretch and never that it missed.
  Read live, that is every line of the period table. Read as of a day that has ended (`/home?day=`),
  it is only a part beside a whole — four days against all seven of last week — and every like-for-like
  line is judged both ways. The tiles' badges, all over completed days, keep both. **A percentage is
  printed under the figure it was measured against, or not at all** — never beside a headline, against a baseline the
  screen does not show.
- **#16** — a sales report speaks of the metals the tenant *sells*: stock alone earns no column, tile or
  button (the stock report has its own rule and still shows it). Before the first sale of anything, what
  the tenant holds stands in. One function, asked by the panel and the analysis alike.

## Presentation constants

| Constant                  | Value                                      | File                      |
| ------------------------- | ------------------------------------------ | ------------------------- |
| `MAX_CHART_SERIES`        | 6, rest folded into "other"                | `chart-series-fold.ts`    |
| `MONTHS_PLOTTED`          | 12 drawn, 12 more for comparison           | `sales-panel.ts`          |
| `TREND_WEEKS`             | 26                                         | `sales-panel.ts`          |
| `CALENDAR_DAYS`           | 364 — a whole number of weeks              | `sales-panel.ts`          |
| `OldestProductCount`      | 20                                         | `GetTenantReportQuery.cs` |
| `ReportWindows.DailyDays` | 400 — sales and intake series share it     | `ReportWindows.cs`        |
| `SUMMARY_WEEKS`           | 8 — the period chart's week view           | `period-chart.ts`         |
| `SUMMARY_MONTHS`          | 6 drawn, the same 6 a year earlier behind  | `period-chart.ts`         |
| `TOP_ROWS`                | 5 per breakdown list, rest behind a toggle | `period-breakdown.ts`     |
| list cut                  | 32rem — a list below it is the phone's three columns; the bar from 40rem | `period-breakdown.html` |

The period report's purity list is the only breakdown list with a **weight column** (`PulseTotalsDto.WeightGrams`:
net grams on the scale, a bar's or hurda's grams, nothing for a coin or a watch). Grams of one purity add up; a
category, seller or store row mixes 8 and 22 ayar, where the has column is the honest sum. Each of the four lists is a
card of its own, and 32rem is what the widest of them (weight included) needs beside a readable name.

## Sipariş Takip report

The order panel's report (`/order-tracking/reports`, [ORDER-TRACKING.md](order-tracking/ORDER-TRACKING.md#reports)) has
its own few:

| Threshold                  | Value                                                    | Where                               |          |
| -------------------------- | -------------------------------------------------------- | ----------------------------------- | -------- |
| Normal time to the carrier | P90 of orders shipped in the last `90` days              | `OrderTrackingReportBuilder.cs`     | Judgment |
| Normal-time floor          | `20` shipped orders, else none                           | `OrderTrackingReportBuilder.cs`     | Judgment |
| Ship-time horizon          | shipments in the history's first `21` days left out      | `OrderTrackingReportBuilder.cs`     | Judgment |
| Running comparison         | a fall held back only for a window of `7` days or less ending today | `report-charts.ts`  | Judgment |
| Waiting buckets            | 0–1, 2–3, 4–5, 6–7, 8–10, 11–14, 15+ days                | `report-charts.ts`                  | Judgment |
| Trend grain                | days up to `62`, Monday weeks beyond                     | `report-charts.ts`                  | Judgment |
| Change earns a badge       | only against a window the stored history covers whole    | `report-charts.ts` (`comparable`)   | Grounded |
| Lower is better            | cancellations, returns, days to the carrier invert #15   | `delta-badge/delta.ts`              | Grounded |

## Open

Supply lead time on `TenantSettings` would make #1 and #2 arithmetic. Per-tenant overrides would cover
most disagreement. Two years of history would allow a forecast — seasonality needs two observations per
month-of-year. None is scheduled.
