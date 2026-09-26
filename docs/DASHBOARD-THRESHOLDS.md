# Dashboard Thresholds

Every number on `/home` that decides what the reader is **told**. Change one here and change it in the
file beside it — nothing syncs them.

**Grounded** = follows from something checkable. **Judgment** = someone picked it. 10 of the 14 live
thresholds are judgment.

| #   | Threshold                   | Value                                | Where                     |          |
| --- | --------------------------- | ------------------------------------ | ------------------------- | -------- |
| 1   | Critical coverage           | `< 1.5` months                       | `stock-coverage.ts`       | Judgment |
| 2   | Overstocked coverage        | `> 6` months                         | `stock-coverage.ts`       | Judgment |
| 3   | Selling-rate window         | `clamp(tenant age, 30, 90)` days     | `GetTenantReportQuery.cs` | Grounded |
| 4   | Shares counted as level     | `±10%`, relative                     | `stock-action.ts`         | Judgment |
| 5   | Shelf life counted as slow  | `> 1.25 ×` shop mean                 | `stock-action.ts`         | Grounded |
| 6   | Minimum sales for a verdict | `10` in 12 months                    | `stock-action.ts`         | Judgment |
| 7   | Dead category evidence      | expected `>= 5` sales                | `todo-items.ts`           | Grounded |
| 8   | Ageing stock warning        | `> 20%` past 181 days                | `todo-items.ts`           | Judgment |
| 9   | Slowdown                    | `< 70%` of prior quarter             | `todo-items.ts`           | Judgment |
| 10  | Slowdown volume floor       | `10` a month                         | `todo-items.ts`           | Grounded |
| 11  | Priority-list entry floor   | `5` sales in the window              | `todo-items.ts`           | Judgment |
| 12  | ~~Priority-list length~~    | removed — the list is uncapped       | `todo-items.ts`           | —        |
| 13  | Rate window                 | `30` days vs the 30 before           | `pulse-metrics.ts`        | Judgment |
| 14  | Twelve-month section gate   | `10` sales **and** `2` active months | `stock-action.ts` · `sales-panel.ts` | Judgment |
| 15  | Change earns a colour       | shown `> 5%`, either way            | `summary-card.ts`         | Judgment |

## Rules behind the values

- **#3** — `monthlyRate = recentSaleCount ÷ (recentSalesDays ÷ 30)`. Days, not calendar months. Capped at
  tenant age (from first *stocked* product); floored at 30 so a three-day-old shop is not divided by 0.1
  months. The window ships as `TenantReportDto.RecentSalesDays` — a rate needs both halves.
- **#4** — relative, not fixed points: 20% vs 19% is level, 0.9% vs 0.7% is a third clear.
- **#5** — the shop's own mean, not a day count. The mean is unit-weighted, so half the rows sit just
  above it and the 1.25 margin is what stops "two days over" reading as a problem. Applied both ways
  (`d > 1.25B` slow, `1.25d < B` fast). It averages sold pieces only, so it is optimistic.
- **#6 / #14** — one constant (`MIN_SALES`), two uses. Raising one raises both.
- **#7** — `expected = (category's share of the case) × (everything sold in the window)`. Self-calibrates
  on shop size, volume and window; fixed-proportion guards do not, and declare every category dead on a
  16-product shop. Five, not three: at an expectation of 3 a Poisson zero has 5% odds, a coin flip across
  ten categories; 5 drops it under 1% each.
- **#8** — cannot fire in a shop's first six months; #7 covers that gap.
- **#9** — the *complete* prior month, or the rule fires on the 1st of every month.
- **#11** — a sold-out category with one sale computes to zero months of cover and would open the urgent
  group ahead of one that genuinely empties next week.
- **#13** — the period selector changes the **unit, not the window**: `Günlük`/`Haftalık`/`Aylık` divide
  the same 30-day measurement by 30, 30/7 and 1, so the comparison badge is identical at every grain.
  Every rate prints its window in the card subtitle. Suppressed when the shop is younger than two windows.
- **#14** — the second condition is not redundant: 10 sales in one bucket is at most 31 days of history.
  The pulse section sits **outside** this gate so a first-week tenant sees something true.
- **#15** — measured on the *rounded* percentage the badge prints, so "5%" is never blue in one tile and
  red in another. Inside the band the arrow and sign stay and only the verdict goes: a slow minute is not
  a bad day. Applies to `kind: 'delta'` badges only; a tally ("12 new") is always blue. **A period still
  running (`deltaBadge(…, { running: true })`, the pulse strip's period cards) earns green but never
  red**: it is judged against a whole normal period, and sales only accumulate. The rate tiles, measured
  over completed days, keep both.

## Presentation constants

| Constant                  | Value                                      | File                      |
| ------------------------- | ------------------------------------------ | ------------------------- |
| `MAX_CHART_SERIES`        | 6, rest folded into "other"                | `chart-series-fold.ts`    |
| `MONTHS_PLOTTED`          | 12 drawn, 12 more for comparison           | `sales-panel.ts`          |
| `TREND_WEEKS`             | 26                                         | `sales-panel.ts`          |
| `CALENDAR_DAYS`           | 364 — a whole number of weeks              | `sales-panel.ts`          |
| `OldestProductCount`      | 20                                         | `GetTenantReportQuery.cs` |
| `ReportWindows.DailyDays` | 400 — sales and intake series share it     | `ReportWindows.cs`        |

## Open

Supply lead time on `TenantSettings` would make #1 and #2 arithmetic. Per-tenant overrides would cover
most disagreement. Two years of history would allow a forecast — seasonality needs two observations per
month-of-year. None is scheduled.
