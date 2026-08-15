# Dashboard Thresholds

**Last Updated**: August 15, 2026

Every number on `/home` that decides what the reader is *told* — not how the page looks — with what
it rests on. Written because the question "on what basis is 1.5 months critical?" deserved a real
answer, and the real answer for several of these is "someone picked it".

> **This is a reference, not a UI.** It briefly shipped as an in-app dialog and was pulled: the page
> is for running a shop, not for auditing its own arithmetic. Read it here when a figure looks wrong.

Two marks are used throughout:

- **Grounded** — the value falls out of something checkable: a false-alarm rate, a property of the
  data, an arithmetic consequence.
- **Judgment** — someone picked it. Defensible, but a different jeweler could reasonably want a
  different number, and nothing in the data settles it.

---

## At a glance

| # | Threshold | Value | Where | |
| --- | --- | --- | --- | --- |
| 1 | Critical coverage | `< 1.5` months | `stock-coverage.ts` | Judgment |
| 2 | Overstocked coverage | `> 6` months | `stock-coverage.ts` | Judgment |
| 3 | Selling-rate window | `min(90 days, tenant age)` | `GetTenantReportQuery.cs` | Grounded |
| 4 | Shares counted as level | `±10%`, relative | `stock-action.ts` | Judgment |
| 5 | Shelf life counted as slow | `> 1.25 ×` shop mean | `stock-action.ts` | Grounded |
| 6 | Minimum sales for a verdict | `10` in 12 months | `stock-action.ts` | Judgment |
| 7 | Dead category evidence | expected `> 5` sales | `todo-items.ts` | Grounded |
| 8 | Ageing stock warning | `> 20%` past 181 days | `todo-items.ts` | Judgment |
| 9 | Slowdown | `< 70%` of prior quarter | `todo-items.ts` | Judgment |
| 10 | Slowdown volume floor | `10` a month | `todo-items.ts` | Grounded |
| 11 | Priority-list entry floor | `5` sales in the window | `todo-items.ts` | Judgment |
| 12 | ~~Priority-list length~~ | removed — see below | `todo-items.ts` | — |
| 13 | Rate window | `30` days vs the 30 before | `pulse-metrics.ts` | Judgment |
| 14 | Twelve-month section gate | `10` total sales | `stock-action.ts` | Judgment |

Nine of the thirteen live thresholds are judgment calls. That is the honest state of it, and the
reason this file exists.

---

## Stock coverage

### 1. Critical — under 1.5 months · Judgment

Drives the red `Kritik` tag in the supply table and every `runningOut` row in the priority card.

**The right figure here is the shop's own supply lead time.** If a supplier delivers in two weeks,
1.5 months of cover is comfortable; if it takes two months, 1.5 is already too late. Lead time is
not held anywhere in the system, so the threshold cannot be derived — it was chosen.

This is the first threshold that should stop being a constant. See [Making these
grounded](#making-these-grounded).

### 2. Overstocked — over 6 months · Judgment

Holding more than half a year of demand was taken as too much.

**Measured against live data, this one never fires**: the deepest cover in the reference tenant is
5.79 months, just under the line. Either the shop is genuinely thin everywhere, or the threshold is
set high for this trade. Both readings are open; nothing here distinguishes them.

### 3. Selling-rate window — 90 days, capped by tenant age · Grounded

`monthlyRate = recentSaleCount ÷ (recentSalesDays ÷ 30)`.

Ninety **days** rather than three calendar months so that how far into the month the page is opened
cannot change the rate. Capped at the tenant's age — measured from the first stocked product —
because counting days the shop did not exist puts zeroes in the denominator: a shop trading for 73
days divided by 90 reads every rate about 20% low, and therefore every months-of-cover figure about
25% *optimistic*, on precisely the young tenants a stock warning is most worth getting right.

The anchor is the first stocked date, not the first sale: days between stocking and the opening sale
are real days of no demand and belong in the denominator.

---

## Ranking table — the Durum column

### 4. Shares counted as level — within 10% · Judgment

Below this the two shares are called level and `Durum` reads `Dengeli`.

**Relative rather than a fixed number of points, and that part is not a preference**: 20% against
19% is level, while 0.9% against 0.7% is a third clear. One fixed spread cannot be right for both
ends of a list that spans two orders of magnitude. The proportion itself — 10% — is chosen.

### 5. Shelf life counted as slow — over 1.25× the shop mean · Grounded

Above this the advice panel reads *"uzun beklemiş"*, and `Durum` divides `Stok fazlası` from
`Dengeli`.

Measured against the shop's own mean rather than a number of days, because "slow" is a property of
this shop's trade and not of jewelry. The margin is necessary rather than decorative: the mean is
unit-weighted, so about half the rows sit just above it by construction, and a row two days over
would otherwise be labelled a problem. Applied as a ratio in both directions (`d > 1.25B` for slow,
`1.25d < B` for fast) so the two bands are symmetric.

**The mean it divides by is optimistic.** It averages `DATEDIFF(Created, SoldAt)` over pieces that
*sold*; a piece still on the shelf has no sale date and contributes nothing, so the figure is a
lower bound on true shelf life and most understated where stock moves slowest.

### 6. Minimum sales for a verdict — 10 in twelve months · Judgment

A category with one sale still has a sales share, a stock share and a shelf life, and all three are
noise. Without this, `Alyans` at one sale a year was being handed a recommendation.

---

## Priority card — "Bugün ne yapmalı?"

### 7. Dead category — expected more than 5 sales · Grounded

A category that sold nothing is only listed once something was expected of it:

```
expected = (category's share of the case) × (everything sold in the window)
```

**One test replacing two that both failed.** The first pair guarded on the window covering several
times the shop's mean days-to-sell, and on the category holding at least 2% of the case. Measured
against a live 16-product tenant with three sales to its name, both passed and all seven of its
categories were declared dead stock — the mean was 2.7 days, so any window looked long, and one
piece in sixteen is 6% of the case, so any pile looked big. Neither was measuring whether a sale had
ever been *likely*.

Five rather than three: treating arrivals as Poisson, an expectation of 3 leaves a 5% chance of
seeing zero by luck, which across ten categories is a coin flip on a false alarm every page load.
Five drops it under 1% per category. Jewelry demand is lumpier than Poisson, so the true rate is
worse than that and the conservative side is the right one to err on.

### 8. Ageing stock — more than 20% past 181 days · Judgment

Both the share and the 181 days are chosen. Worse, **the rule cannot fire at all in a shop's first
six months** — nothing is that old yet — which is exactly when the priority card is the only part of
the dashboard that works, since the twelve-month section is gated (#14). Threshold 7 exists to cover
that gap.

### 9. Slowdown — last complete month below 70% of the prior quarter · Judgment

The comparison uses the last **complete** month, never the half-finished current one; otherwise the
rule would fire on the first of every month. That part is structural. The 70% is chosen.

### 10. Slowdown volume floor — 10 a month · Grounded

Three sales dropping to two is not a 33% decline. Below roughly this volume a percentage carries
noise rather than information, and a card that cries wolf on a quiet tenant is worse than no card.

### 11. Priority-list entry floor — 5 sales in the window · Judgment

`computeCoverage` applies no floor and should not: the supply table is a full listing and a one-sale
category belongs in it. A three-line summary is the opposite kind of surface — a sold-out category
with a single sale in 90 days computes to zero months of cover and would take the top slot from one
that genuinely empties next week.

### 12. List length — no longer a threshold

The card used to show three rows and report the rest as a count, on the grounds that a list too long
to read at a glance had not earned the top of the screen.

**That was protecting a card which was always open.** It now starts collapsed with its count in the
header, so the glance costs one line whatever the length and there is nothing left for a cap to
protect — while a truncated list of things to do was only ever a second-best answer. Every item is
shown, split into two groups: what carries a deadline (`runningOut`, `slowdown`) and what merely
ties up money (`stalled`, `deadStock`, `overstocked`). The grouping is what the cut was reaching for
all along.

---

## Pulse and the twelve-month section

### 13. Rate window — last 30 days against the 30 before · Judgment

Long enough that a single wedding order cannot move it, short enough to stay current.

**The window choice changes the answer materially**, which is why the figure is always printed with
its window. Same shop, same day, same data:

| Window | Monthly rate (pure gold) |
| --- | --- |
| July (whole month) | 3,120 g |
| Nominal 90 days | 3,350 g |
| Last 30 days | 3,700 g |
| August month-to-date (13 days) | 4,210 g |

The comparison is suppressed entirely when the shop is younger than two windows: a previous window
that predates the first sale reports a triple-digit rise on a flat month.

**The period selector changes the unit, not the window.** The two rate tiles used to sit fixed at
"Aylık hız" while the four beside them followed the selector, which read as a control that half the
strip ignored. They now follow it — measured live on 15 August, `Günlük hız` 120.98 g,
`Haftalık hız` 846.85 g, `Aylık hız` 3,629.35 g, each with the same `+3%` badge beside it —
but all three are the *same* thirty-day measurement divided by 30, 30/7 and 1. Nothing about the
evidence changes with the selector, so the comparison badge is identical at every grain; the
divisor cancels on both sides of the percentage.

Measuring a one-day "daily rate" over one actual day was the alternative and is the thing this
avoids: a rate with a sample size of one is the noise a thirty-day window exists to remove, and it
would also restate the `Satılan has altın (Bugün)` tile two cards to its right.

**The window is printed under every grain**, which this file previously claimed and the page did
not do: `SummaryCard` rendered `badge` *or* `subtitle`, never both, so the one card that set both
silently dropped its window caption. Fixed — the subtitle now renders beneath the badge, muted.

One knock-on: a count is a rate's numerator, and at day grain a shop selling twenty pieces a month
sells 0.67 a day, which the card's `1.0-0` format printed as a flat **`1`**. `SummaryCard` gained a
`rate` value kind at `1.0-2` — two decimals when there are any, matching every gram on the page —
and the two rate tiles opt into it. Widening `count` itself was the first attempt and reached one
card too far: the sales panel's "Ortalama satış süresi" tile takes the default kind and carries an
unrounded server quotient (`(double)totalDays / totalCount`), so it read "23,47" beside a ranking
column printing the same quantity as "23".

### 14. Twelve-month section gate — 10 total sales · Judgment

Below this, one return swings every percentage and the trend line is a single spike beside eleven
zeros. The pulse section sits deliberately *outside* this gate: "we sold four today" is true in a
shop's first week, and it is the only thing on the page a brand-new tenant can read.

**This and #6 are one constant, not two.** `MIN_SALES` in `stock-action.ts` gates the whole section
here and each row's verdict there — same figure for the same reason, one bucket apart, so raising one
raises both. They were two literals bound only by a comment saying they must agree, which is how a
page comes to print a verdict on a row the section gate would have suppressed.

---

## Presentation constants

Listed for completeness. These change what the page *looks* like, not what it claims, and are not
worth defending in the same terms.

| Constant | Value | File |
| --- | --- | --- |
| `MAX_CHART_SERIES` | 6, rest folded into "other" | `chart-series-fold.ts` |
| `MONTHS_PLOTTED` | 12 drawn, 12 more for comparison | `sales-panel.ts` |
| `TREND_WEEKS` | 26 | `sales-panel.ts` |
| `CALENDAR_DAYS` | 364 — a whole number of weeks | `sales-panel.ts` |
| `OldestProductCount` | 20 | `GetTenantReportQuery.cs` |
| `ReportWindows.DailyDays` | 400 — the sales and intake series share it | `ReportWindows.cs` |

---

## Making these grounded

Three changes would move most of the judgment calls onto real footing. None is scheduled.

1. **Supply lead time on `TenantSettings`.** Threshold 1 stops being a guess and becomes arithmetic:
   *critical* means "you would run out before a reorder could land". Threshold 2 follows from the
   same field plus a target cover.
2. **Per-tenant overrides.** Nothing here is configurable; the same numbers run for a wedding-band
   counter and a high-jewelry room. Even exposing 1, 2 and 9 would cover most of the disagreement.
3. **Two full years of history.** Seasonality cannot be separated from trend below two observations
   per month-of-year, which is why the dashboard carries no forecast (see `todo-items.ts` for the
   measurement that settled it). The query already pulls 24 monthly buckets; the data is what is
   missing.

Until then the honest position is the one this file takes: say which numbers are chosen, and say
what would settle them.
