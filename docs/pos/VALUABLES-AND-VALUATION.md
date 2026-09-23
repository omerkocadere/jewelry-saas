# Valuables & Valuation

**Last Updated**: September 17, 2026

The shared vocabulary for the unbarcoded valuables a jeweler's counter trades in — cash, minted coins
(sarrafiye), scrap (hurda) and bullion — and the arithmetic that turns a quantity of one into money
and into fine gold.

Foundation for the cash drawer, the current account and the multi-tender sale document. It owns no
screens of its own.

---

## Table of Contents

1. [Overview](#overview)
2. [Money & Metal Invariants](#money--metal-invariants)
3. [Domain](#domain)
4. [The Coin Catalog](#the-coin-catalog)
5. [Tenant Rates](#tenant-rates)
6. [The shop's own has price](#the-shops-own-has-price)
7. [Valuation](#valuation)
8. [Worked Example](#worked-example)
9. [The Karat Mirror Problem](#the-karat-mirror-problem)
10. [Tests](#tests)

---

## Overview

A jeweler's counter deals in things that are not products. A customer pays for a bracelet with two
çeyrek and a fistful of old chain; the shop weighs the chain, reads its karat, and quotes a price.
None of that has a barcode, a `Product` row, or a place in the store's stock.

This layer gives those things one vocabulary and one price list.

Key design decisions:

- **Fine gold ("has") is the unit of account.** Five çeyrek, 28.25 g of 22K scrap and a 24K bar are
  only comparable once each is expressed as grams of fine gold. Silver has its own register, has
  gümüş, and the two are never added together.
- **What a shop pays for metal and what the metal is are two different numbers**, and both come out
  of every valuation. See [Money & Metal Invariants](#money--metal-invariants).
- **A quoted price is a suggestion, not a verdict.** Jewelers negotiate. Every price this layer
  produces pre-fills a field the operator can overwrite.
- **Coins are catalog data, not an enum.** A çeyrek ziynet and a çeyrek cumhuriyet are both 916‰ and
  weigh differently; shops trade regional variants a recompile would be needed to admit.
- **A coin is priced in has, by the shop's own multiplier — never by a provider quote.** See
  [invariant 3](#3-a-coin-is-priced-in-has-by-the-shops-own-multiplier).
- **Barcoded stock is not a valuable.** A `Product` belongs to a store and moves by
  `TransferRequest`. Nothing here touches it.

---

## Money & Metal Invariants

The rules that everything downstream depends on. Most bugs in this area are a violation of one of
them.

### 1. Payable fineness ≠ nominal fineness

A jeweler buys 22K scrap at around **890‰**, not at its **916‰** hallmark. That 26‰ gap is the
margin — it is the entire reason the shop makes money on metal.

| | Follows | Used for |
| --- | --- | --- |
| `ValuationResult.Amount` | the **payable** fineness (`TenantScrapRate.Buy/SellFineness`) | what the customer is paid |
| `ValuationResult.PureGoldGrams` | the **nominal** fineness (physics) | what enters the vault |

Price the scrap at 916 and the shop buys at a loss. Book the stock at 890 and the vault's has total
drifts below the metal actually in the drawer. `ValuationMath` keeps them apart by construction, and a
**third**, independent figure — `TenantScrapRate.PureFineness`, the has milyemi — decides what a fiş's
profit is measured against: a shop that buys 22K at 890 and counts it at 900 books that ten-milyem gap
as işlem kârı the moment the chain crosses the counter. See
[POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md) § What a fiş earned.

### 2. Has altın and gram altın are two instruments, not one

**Has** is the metal — the reference scrap is valued against, `CurrencyCode.HAS_ALTIN`, feed symbol
`ALTIN`. **Gram altın** is a stamped bar, a manufactured product with its own market: `GRAM_ALTIN`,
feed symbol `KULCEALTIN`, which the provider files under `SARRAFIYE` beside the coins. The 24K bar
bids under has and asks over it, on a spread twice as wide. Pricing a bar off has cost the shop about
27 lira a gram on each side of the trade.

So bullion follows the market's own bar quote, not the scrap rule: the market's two sides are the two
sides of the trade, and the quote already **is** the price of a gram of bar — multiplying it by a
fineness invents a discount nobody agreed to. `ValuationMath.Bullion` is where that lives.

**Three hallmarks, three independent quotes — no ratio between them.** The provider quotes gram altın
directly at 24K (`GRAM_ALTIN`), 22K (`AYAR_22`) and 14K (`AYAR_14`); a bar exists at no other hallmark
(`ValuableKind.GoldBar` is restricted to `KaratFineness.GoldBarKarats` — see
[The Karat Mirror Problem](#the-karat-mirror-problem)). Deriving 22K from the 24K quote by fineness
ratio was tried and dropped: it repeated the has/gram-altın mistake one level down, discounting a bar
by an arithmetic nobody in the market agreed to. Each hallmark's `Amount` is exactly its own market
quote — mapping purity → `CurrencyCode` lives in `ValuationService.ValueBullionAsync`.

On screen a karat never outlives its kind. The drawer screens (movement, transfer, count line) pick a
whole valuable from one list — `features/vaults/valuable-select`, whose value is the kind and its detail
together (`ValuableKey`, e.g. `ScrapGold:22K`) — so there is no karat to carry over. The POS dialogs,
where the kind is a button, seed the karat themselves on every open with `defaultPurity`: gold on
**24K**, a silver bar on **999**. A carried-over karat is what once offered gram altın at 22K, and sterling at
22K, which only failed at the backend after the weight and the price were typed.

Scrap keeps the other rule: one reference gram rate (has, any hallmark), and the shop's own buying and
selling milyem as the spread. Laying the market's bid/ask on top of that would charge the same spread
twice — and scrap has no hallmark restriction, because the shop's own milyem prices any of them.

### 2a. Silver has one instrument, so its bar reads the market's two sides

Gold's bar rule does not transfer symbol for symbol: the provider publishes exactly one silver
instrument, `GUMUS_TL` — a gram of fine silver. There is no `GRAM_GUMUS` beside it, so a silver bar
cannot be priced off "the bar's own market" the way `GoldBar` is; it is priced off the two sides of
that one quote, bid buying and ask selling. 999 is the quote's own basis, so a bar lands on exactly
the quoted price — no fineness ratio, and `ValuationMath.SilverBullion` takes no purity at all,
precisely so nobody generalises one back in. `SilverBarKarats` keeps the kind at 999 for the same
reason 925 sterling silver never gets a hurda row of its own: finished silver jewelry reaches the
counter as barcoded stock, not as a valuable, so the shop has no reason to buy silver by weight to
melt and there is no silver counterpart to scrap gold.

If the feed ever gains a silver-ingot symbol, `ValuationService.ValueSilverBullionAsync` is the one
method that changes and the two sides keep their meaning.

### 3. A coin is priced in has, by the shop's own multiplier

A sarraf prices a coin the way it prices anything: **in has, not in lira.** A çeyrek is "1,605 has",
bought at 1,585 and sold at 1,625, and the lira price is whatever that many grams cost today at the
has altın rate. `TenantCoinRate` carries the three figures per coin — `PureGoldGrams` (what a piece
counts for on the drawer and the fiş), `BuyPureGoldGrams`, `SellPureGoldGrams` (the two prices). On
screen they carry scrap's names — hasa dönüşüm çarpanı, alış milyemi, satış milyemi — counted per piece
rather than per gram. A tenant with no row for a coin trades at exactly `GoldCoin.PureGoldGrams`, the
catalog's own market convention: no margin, no accidental loss.

This replaced reading a provider's per-piece lira quote (`GoldCoin.RateSymbol`, since removed) plus a
percentage margin (`TenantCoinMargin`, since removed). That model could not price a coin nobody
quotes — reşat, hamit, anything a shop adds itself — and could not price *any* coin during a feed
outage, because the coin's own price was the thing missing. Now every coin in the catalog prices off
the same has altın gram rate as scrap and bullion, so reşat and hamit are ordinary rows rather than a
special case.

**`GoldCoin.PureGoldGrams` is the market's settlement figure, not the assay.** A çeyrek's metal
assays to `1.7540 × 0.916 = 1.606664` g; the market has settled a çeyrek at 1,605 for as long as
Turkish sarrafiye boards have existed, and that is the number every board in the country counts,
prices and trades on. It is therefore a **stored** column on `GoldCoin`, corrected by
`GoldCoinCatalog`/`GoldCoinSeeder` on every startup — not derived from `GramWeight × Fineness`, which
would silently drift a milyem and a half from what the shop's own sarrafiye sheet says.

**Price and metal move independently, same as scrap.** The shop's alış and satış milyemi move the
price; the hasa dönüşüm çarpanı — `GoldCoin.PureGoldGrams`, or the tenant's own `PureGoldGrams`
override — books the drawer regardless of what either side paid for a piece.

### 3a. A coin comes back unquoted only when the has altın rate itself is missing

There is no longer a "coin nobody quotes" case. Every coin — including reşat and hamit, which no
provider has ever published a price for — prices through the same has altın gram rate as scrap and
bullion, via the shop's own multiplier. The only way a coin, a scrap line or a bar comes back
unquoted (`ValuationResult.UnitPrice = null`, not zero) is the underlying gram rate being unavailable —
a feed outage. The counter leaves the field empty and the seller types a price; **the sale still
completes.** A provider outage must not stop a sale, and a zero is a çeyrek handed over for nothing.

The one deliberate exception is a **gram-denominated residual**, which still fails without a rate.
There is nothing for a human to type there, and guessing invents a debt in the wrong size.

### 3b. A gram-denominated residual converts at the **has** rate, through one door

`SettlementUnit.PureGoldGram` is fine gold by definition — "13 gram borç" means 13 grams of *has*, so
a customer settling it with 22K jewelry brings `13 ÷ 0.916 = 14.19` g of metal. Converting money into
that unit therefore divides by the **has** gram rate (`HAS_ALTIN`), never by a bar quote
(`GRAM_ALTIN`): a stamped bar is a manufactured product priced apart from the metal — invariant 2.

**Both the preview and the write go through `IExchangeRateService.GetMetalGramRateAsync`.** That is
the whole reason it exists. They did not: the POS screen previewed the conversion off a 24K *bar*
quote's ask while `CompleteSaleDocumentCommand` wrote it off the *has* bid — 0.6% apart, so a
100.000 TL residual read out loud as **13,981 g** and landed in the ledger as **14,069 g**. The
seller agreed one number with the customer and the shop recorded another.

The preview is still only a preview — the handler re-fetches at completion, because a rate the client
sent would record what the shop was *told* it was quoted. What is now guaranteed is the
**instrument**, not the instant.

### 4. Quantity is always positive

Direction is carried by `ValuationSide` and by the ledger entry that records the result, never by
the sign of a quantity. A negative quantity is `ValuableErrors.NegativeQuantity`.

### 5. Amount = round(UnitPrice) × quantity

The unit price is rounded to the minor unit **first**, then the amount is derived from it. The
operator reads the unit price and may overwrite it, so the line has to check out as price ×
quantity; deriving the amount from an unrounded intermediate prints a line whose own arithmetic does
not add up. `MidpointRounding.AwayFromZero` — the kuruş goes to the customer.

### 6. No rounding inside a conversion

`PureMetal` does not round. Rounding every intermediate conversion and then summing is how a day's
ledger ends up short by a tenth of a gram. Callers round at the display or storage edge.
`ValuationMath.RoundFineGrams`/`FineGramsOf` are the one place fine-gram figures round, to three
decimals, away from zero.

### 7. Precision

| Column | Precision | Why |
| --- | --- | --- |
| Money | `(18,2)` | house rule |
| Weighed grams | `(9,2)` | a jeweler's scale reads two decimals |
| **`GoldCoin.GramWeight`** | **`(9,4)`** | **a mint specification is not a scale reading** — a çeyrek is 1.7540 g, and 1.75 misprices every coin tender by ~0.2% |
| Fineness coefficients (`TenantScrapRate.*Fineness`) | `(6,4)` | milyem is quoted to the thousandth; shops use half-milyem steps |
| Has grams (`GoldCoin.PureGoldGrams`, `TenantCoinRate.*PureGoldGrams`) | `(9,3)` | a beşibirlik is 33.049 — three integer digits, three fine-gram decimals |

---

## Domain

`src/backend/Domain/Valuables/`

### `ValuableKind`

```csharp
public enum ValuableKind
{
    Cash = 1,        // banknotes — quantity is an amount of money
    GoldCoin = 2,    // sarrafiye — quantity is a count of pieces
    ScrapGold = 3,   // hurda, held by karat — quantity is grams
    GoldBar = 4,     // gram altın / külçe, held by karat — quantity is grams
    // 5 is a gap: ScrapSilver, retired — see below
    SilverBar = 6,   // gümüş külçe, 999 only — quantity is grams
}
```

**There is no gümüş hurda.** A drawer's only silver valuable is a stamped bar. Finished silver jewelry
is barcoded stock, not a valuable, and the shops this serves do not buy silver by weight to melt — so
there is no counterpart to `ScrapGold` and no silver milyem to set. `ScrapSilver` was retired whole:
the kind, its milyem rows on `TenantScrapRate`, the POS picker option and the copy that named it.
Value 5 is a deliberate gap so every stored int keeps meaning what it meant.

### `SettlementUnit`

The unit a current-account balance is denominated in — money **or** fine metal, because a jeweler's
ledger runs in both registers at once.

```csharp
public enum SettlementUnit
{
    TRY = 1, USD = 2, EUR = 3,   // numeric values deliberately match DisplayCurrency
    GBP = 4,                     // a tender the counter takes; no rate pair exists
    PureGoldGram = 10,
    PureSilverGram = 11,
}
```

`IsCurrency()` / `IsMetal()` partition it; every member is exactly one of the two (pinned by test).
`ToDisplayCurrency()` returns `null` for GBP and the metals — that null is what forces a typed-in
price rather than silently pricing sterling as if it were lira.

> Value 5 is a hole, not an omission: it was a Canadian dollar nobody at the counter takes. The gap
> stays so every stored int keeps meaning what it meant.

> The three pricing currencies share their numeric values with `DisplayCurrency` on purpose: both are
> stored as ints and read side by side in reports, so divergent numbering would make a raw-SQL join
> look right and be wrong.

### `ValuableRef`

Identifies *which* valuable a quantity refers to. A `sealed record`, so value equality is what lets a
tender line find its matching drawer balance.

```csharp
public sealed record ValuableRef
{
    public required ValuableKind Kind { get; init; }
    public SettlementUnit? Currency { get; init; }  // Cash only
    public Karat? Purity { get; init; }             // scrap and bullion only
    public int? GoldCoinId { get; init; }           // GoldCoin only

    public static ValuableRef Cash(SettlementUnit currency);
    public static ValuableRef ScrapGold(Karat purity);
    public static ValuableRef GoldBar(Karat purity);
    public static ValuableRef SilverBar(Karat purity);
    public static ValuableRef Coin(int goldCoinId);

    public string AssetKey { get; }   // "CASH:TRY", "SCRAP:22", "BAR:24", "SBAR:999", "COIN:7"
    public bool IsValid();
}
```

**Exactly one discriminator is set**, and it must be of the right family — a gold karat for
`ScrapGold`, a hallmark from `GoldBarKarats` for `GoldBar`, `999` and nothing else for `SilverBar`
(`KaratFineness.SilverBarKarats`), a currency (not a metal unit) for `Cash`. Without the
invariant a row can claim to be 22K US dollars, and nothing downstream has an answer for it.

`AssetKey` is **computed, not stored**. The database constraint is the composite unique index over
the columns themselves, so a persisted copy would be one more thing to keep in sync. The key exists
to group a drawer's rows and address them in API payloads.

**The frontend never rebuilds it.** `isSameValuable` (`shared/valuables/valuable.ts`) compares the four
columns instead, so the key's format stays a backend detail — a sixth mirror of it in TypeScript would
drift the way the fineness chains below do, and the failure is two valuables comparing equal.

Entities persist the parts as plain columns and expose the ref as an EF-ignored convenience — the
same shape `Product.FixedCostInfo` uses. `ValuableRef.From(kind, currency, purity, coinId)` is the one
place those four columns are reassembled; each entity that holds a valuable would otherwise spell the
reconstruction out, which is one chance per entity to forget a discriminator.

> **A unique index over those columns must set `HasFilter(null)`.** EF's default filters out NULLs, and
> every such row leaves at least two of the three discriminators null — so the index would match no rows
> and constrain nothing. See [VAULT-CASH-SYSTEM.md](VAULT-CASH-SYSTEM.md).

### `PureMetal`

```csharp
public static decimal Grams(Karat purity, decimal weightInGrams);                 // whichever metal the mark is
public static decimal GoldGrams(Karat purity, decimal weightInGrams);             // zero on a silver mark
public static decimal GoldOf(ValuableRef asset, decimal quantity, IReadOnlyDictionary<int, GoldCoin> coins);
public static decimal GoldOf(Product product);
```

Nominal fineness only, no rounding (invariants 1 and 6). Runtime only — `GetFineness()` is a
dictionary lookup EF cannot translate.

**`GoldOf` is the single answer to "how much fine gold is on this line"**, asked by every fiş line that
hands metal over — a coin's answer comes from the catalog's own `PureGoldGrams`, never from weight ×
fineness (the same distinction as invariant 3). Silver and cash contribute zero: a line that let one
metal's weight leak into the other's total would overstate the shop's position by the whole misrouted
drawer.

**There is no `SilverOf`, and there was no room for one.** What a drawer or a fiş counts a silver
valuable at is `FineValuation.Of`, on the shop's own board rather than at the hallmark, exactly as for
gold; a second entry point answering the same question at nominal fineness only was dead in production
and would have been the copy that disagreed. `Grams(purity, weight)` remains for the one arm that needs
it — 999 is the only mark a silver bar exists at, so it has no milyem spread to set.

### `ValuableErrors`

| Code | Type | Raised when |
| --- | --- | --- |
| `Valuable.InvalidReference` | 400 | the ref fails `IsValid()` |
| `Valuable.Coin.NotFound` | 404 | a tender names a coin not in the catalog |
| `Valuable.NegativeQuantity` | 400 | direction was expressed by a sign (invariant 4) |

All three are translated in `AppTranslations.{tr,en,de}.json`; `ErrorTranslationTests` fails the
build if one is missing.

---

## The Coin Catalog

`GoldCoin` is a **global seeded table**, the same shape as `Category` — not tenant-scoped, with the
display name localized client-side from `Code`.

```csharp
public class GoldCoin : BaseEntity<int>
{
    public string Code { get; set; }         // sync key + i18n key; never changes once shipped
    public decimal GramWeight { get; set; }  // (9,4) — see invariant 7
    public decimal Fineness { get; set; }    // millesimal coefficient, 0.916 for every coin below
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; }

    public decimal PureGoldGrams { get; set; } // (9,3) — the market's settlement figure, a stored column
}
```

**`PureGoldGrams` is stored, and deliberately not `GramWeight × Fineness`.** That product is what the
metal in the piece assays to (1.606664 g for a çeyrek); the market settles a çeyrek at 1.605, and every
sarrafiye board in the country quotes, counts and settles on the market's figure. This is the catalog
convention only — a tenant that trades on its own figures overrides all three sides in
`TenantCoinRate`, and a missing row means exactly this value.

`GoldCoinCatalog` owns the specifications in code. Two series, held apart because they weigh
differently:

| Code | Grams | Has (catalog default) | Series | Relationship |
| --- | --- | --- | --- | --- |
| `CEYREK_{ESKI,YENI}` | 1.7540 | 1.605 | ziynet | base |
| `YARIM_{ESKI,YENI}` | 3.5080 | 3.210 | ziynet | 2 × çeyrek |
| `TAM_{ESKI,YENI}` | 7.0160 | 6.420 | ziynet | 4 × çeyrek |
| `ATA_{ESKI,YENI}` | 7.2160 | 6.610 | cumhuriyet | base |
| `RESAT` | 7.2160 | 6.610 | Ottoman | = ata |
| `HAMIT` | 7.2160 | 6.610 | Ottoman | = ata |
| `GREMSE_{ESKI,YENI}` | 18.0400 | 16.525 | cumhuriyet | 2.5 × ata |
| `BESIBIRLIK_{ESKI,YENI}` | 36.0800 | 33.049 | cumhuriyet | 5 × ata |

All at 916‰. The catalog defines only the çeyrek's and the ata's has figures as literals and derives
the rest, so the relationships cannot drift; the tests assert them anyway, because a typo in a coin's
has figure does not throw — it silently misprices every coin tender.

### Eski and yeni are one coin at one weight

Two rows per coin, and at the same catalog has figure: eski and yeni are physically identical, and the
seeded default no longer prices them apart. The rows stay separate so a tenant *can* still price a
mintage differently on its own board — `TenantCoinRate` is keyed by `GoldCoinId`, so eski and yeni are
two independent overrides, even though nothing forces them apart by default the way a provider's own
quote once did.

Reşat and hamit take no mintage split at all: they are Ottoman, share the ata's weight and has figure,
and — like every coin now — price through the shop's own multiplier rather than through a provider
quote that never existed for them in the first place.

### `GoldCoinSeeder` syncs, it does not seed-once

Weights and has figures are mint/market conventions owned by code, so a correction has to reach
databases that already have the row. Matched on `Code`; `GramWeight`, `Fineness`, `PureGoldGrams` and
`DisplayOrder` are synced on every startup.

Two deliberate exclusions:

- **`IsActive` is not synced** — a shop that retired a coin it does not trade should not have it
  reappear on every restart.
- **Rows the catalog no longer lists are left alone** — a retired coin still has movements and
  tenders pointing at it. Retiring is `IsActive = false`, never a delete.

**The read query returns retired coins, flagged, and does not filter them.** Filtering there looks
right and breaks the screens: a drawer resolves a coin's name from that list, so a balance holding a
retired coin would render as "unknown" — the shop's own metal, unnamed. Hiding them belongs to the
picker, and only the picker.

---

## Tenant Rates

Four flat per-tenant override tables, shaped after `TenantCategorySetting`: keyed by what they
override, with no parent settings entity above them.

| Entity | Unique key | Carries |
| --- | --- | --- |
| `TenantScrapRate` | `(TenantId, Purity)` | `BuyFineness`, `SellFineness`, `PureFineness` |
| `TenantCoinRate` | `(TenantId, GoldCoinId)` | `PureGoldGrams`, `BuyPureGoldGrams`, `SellPureGoldGrams` |
| `TenantBarRate` | `(TenantId, Purity)` | `PureFineness` |
| `TenantFineRate` | `(TenantId, Metal, Currency)` | `GramPrice` |

**One concept runs through the first three, and it has one name: the hasa dönüşüm çarpanı** — has grams
one unit of a valuable counts for. A çeyrek at 1,605 per piece, a gram of 22K hurda at 0,900 per gram, a
gram altın at its own figure per gram: one multiplication with three sources for the multiplier. They are
resolved into one table while the board is built (`ValuationRates.FineConversions` →
`ValuationBoard.FineConversions`), keyed by the `ValuableRef` itself, so `FineValuation.Of` is left with
`quantity × çarpan` and decides nothing. The columns keep their own names because their units differ —
grams per piece for a coin, a coefficient per gram for metal — but the question they answer is one
question, and the screens say so.

**The fourth is not a çarpan at all.** `TenantFineRate` is a *price*: what the shop says a gram of fine
metal costs. A çarpan is a convention that holds for years; a price moves every minute. Filing them under
one name would put a figure nobody revisits beside one that goes stale in an afternoon — see
[The shop's own has price](#the-shops-own-has-price).

**Scrap's three figures answer three different questions.** `BuyFineness`/`SellFineness` build the two
prices — the shop owns both sides of it. `PureFineness`, its çarpan, is separate on purpose: it
is what a fiş's profit is measured against, so a shop that buys 22K at 890 milyem and counts it at 900
books that gap as işlem kârı the moment the chain crosses the counter, independent of what it later
sells the metal for. Defaults to the hallmark when the tenant has set no row, which is what makes an
unconfigured purchase earn exactly nothing.

**Bullion carries one figure where the other two carry three, and the asymmetry is the market's.** A bar
is priced off the market's own quote for a bar at that exact hallmark — `GRAM_ALTIN`, `AYAR_22`,
`AYAR_14`, `GUMUS_TL` — so there is no alış or satış çarpanı to set: the two prices are published, not
decided. What is still the shop's to decide is what it *counts* one as, and `TenantBarRate.PureFineness`
is that column.

**Why a bar needs its own çarpan at all.** A stamped gram altın does not change hands at its metal
content: the market pays a premium for a certified, resaleable bar. A shop that books one at 0,995
understates the metal it is holding by that premium, then hands the difference away as invisible profit
the first time it sells one. It is the same argument a çeyrek's çarpan has always rested on; the bar was
simply the one instrument with nowhere to say it, reading its hallmark out of `PureMetal` and never
touching the board. **Which is also why this is the only figure on the sheet allowed above 1** — bounded
at `ValidationLimits.MaxFineConversion`, a digit-slip guard rather than a market view. A scrap milyem
stays capped at 1: hurda is refined, and there is no premium to carry.

**Scrap and a bar at the same hallmark are two valuables with two çarpanları,** and they key apart in the
conversion table for that reason. 22K hurda is bought under its mark to be refined; a certified 22K bar is
resaleable as it stands. One figure for both is exactly what left the bar with none of its own.

**Only four bar rows can ever exist per tenant** — `KaratFineness.GoldBarKarats` (14K, 22K, 24K) and
`KaratFineness.SilverBarKarats` (999), the closed set `ValuableRef.IsValid` admits. So the hallmark alone
tells gold from silver and no metal column is needed.

**Coin's three figures are the has equivalent of the same three questions.** `PureGoldGrams` is what
the drawer books and the fiş counts a piece as; `BuyPureGoldGrams`/`SellPureGoldGrams` are the two
prices. A missing row means all three fall back to `GoldCoin.PureGoldGrams` — the shop trades at
exactly the catalog convention, earning nothing and losing nothing.

**A scrap row equal to the hallmark is deleted, never stored** — it prices identically to no row at
all, so keeping it would be a second way to say the same thing, and the two would part company the day
a hallmark constant is corrected. `ValuationSettings` (Değerleme Ayarları — scrap, sarrafiye, bullion
and the has fiyatı on one sheet) returns the complete sheet with the fallbacks filled in and takes the
complete sheet back in one command, rather than patching rows.

**A coin row is different: every row sent is stored, even one that equals the catalog figure.** A
hallmark is a physical constant; a coin's catalog has is a market convention the seeder itself may
correct and push out to every database. A shop that typed 1,605 has said 1,605 deliberately — dropping
the row because it happens to match today's convention would let the next correction silently restate
what the owner chose. Coins are edited and saved with the rest of the sheet for the same reason scrap is:
the three figures on a row are read together, and landing half of a change is a spread nobody chose.

**Neither reads or writes a provider quote.** Both verbs are `TenantAdmin`, the read included: a
buying milyem, for scrap or for a coin, *is* the shop's margin on every trade, and a seller who could
read it could work out the shop's own margin on their own tickets. The counter never needs either
directly — pricing goes through `Valuations`, which resolves both server-side and returns a price.

**Scrap never constrains a buying figure to sit under its selling one, or under the çarpan** — a shop may
buy above the mark to win a customer, or sell below it to clear stock. **A coin's alış may not pass its
satış**: the same piece bought and sold back would lose metal on every round trip. Its çarpan is left
unbounded against both. Beyond that, what `SaveValuationSettingsCommandValidator` refuses is a figure
that cannot mean anything: a scrap fineness outside 0–1, a bullion çarpan past twice its weight, a has
figure at or below zero, more decimals than the column holds, or a duplicate row. The Değerleme Ayarları screen warns, but never blocks, when a **scrap** çarpan
types above the hallmark — a warning, because an assay can genuinely read a point over the mark. It says
nothing about a bar over its hallmark: there that is the ordinary case, and warning about it would cry
wolf on the one section where the figure is meant to sit high. Buying or selling over the mark needs no
warning either: those are prices, and the fiş already shows the gap once the metal crosses the counter.

**A çarpan meets two has figures, and the screen names both.** A **price** is always çarpan × the
feed's live has altın **alış (bid)** — `ValuationService`, never the satış, never the `KULCEALTIN` bar,
and never the shop's has fiyatı: trading at the live Harem rate is the product. The **has count** — a
fiş's has equivalent and profit, the drawer's has value — is `Valuer`'s, measured at the shop's own
günün has fiyatı when it has one: the figure the owner fixes in the morning so the evening's has
turnover does not move with the market. The sarrafiye price preview reads the feed for that reason.

---

## The shop's own has price

`TenantFineRate` is what the shop says a gram of fine metal costs, per metal and per currency, **and it
outranks the feed.** Set it and every screen and every fiş values money against it; clear the row and the
pair goes back to the market. That is the whole mechanism: there is no flag and no second endpoint —
`GramPrice` arriving as `null` deletes the row, because an absent row already means "read the feed".

**Why a shop figure beats a live quote where a counter-typed one never may.** Three sources can answer,
and `PureGoldRateSource` names them in order of authority:

| Source | Who | When it wins |
| --- | --- | --- |
| `Shop` | the owner, on Değerleme Ayarları | always, until they change or clear it |
| `Feed` | the provider | whenever no shop row covers the pair |
| `Entered` | whoever is at the counter, on one fiş | in the feed's silence, and nowhere else |

A seller typing a rate is working around an outage; letting that overwrite a live quote would put the
document's profit in the hands of whoever happened to be at the till. An owner setting the shop's has
fiyatı is declaring policy, exactly as they declare a çarpan — the trade quotes its own board in the
morning and works off it all day, and a shop doing that is not mistaken about the market but pricing
against its own.

**Composed in one place.** `FineGramRates` answers what the market said, or what the counter typed in its
silence, and knows nothing of the shop's row; `Valuer` lays the shop's board over it, where the shop's
çarpanları are already composed. Folding the override into `FineGramRates` would have put a database read
inside the class that answers for the feed, and given the shop's configuration two homes.

**Both registers, through one door.** `IExchangeRateService.GetMetalGramRateAsync` answers for has altın
and has gümüş alike, so `FineGramRates` covers both. Silver used to be read straight off the feed beside
it, which meant neither a typed figure nor a shop figure could ever reach a silver fiş — and a silver
document rung up during an outage could never report what it earned. A shop that sets its own figures is
independent of the feed entirely, which is the practical reason this table exists.

**What it costs, and how the model pays for it.** A figure that wins over the market can go stale in a way
a quote cannot. There is no expiry, because an expiry is a chore every morning for a shop that wanted to
set a number once. Instead the staleness is made visible:

- the row is dated (`LastModified ?? Created`), and that date rides beside the figure wherever it is
  printed — the Kasa card marks a shop rate as the shop's rather than letting it read as a quote;
- the settings screen shows the market's own newest figure next to it, however old
  (`GetLastKnownMetalGramRateAsync` — the door that answers at any age), and prints the drift as a
  percentage once it passes `DEVIATION_WARNING_PERCENT`;
- `PureGoldRateBounds.IsPlausible` refuses a slipped digit on save, measured against that same last known
  figure. It matters more here than on a fiş: a fiş's typed rate values one document, while a shop figure
  stays in force and misprices every document until somebody notices.

---

## Valuation

### `ValuationMath` — pure

`src/backend/Domain/Valuables/ValuationMath.cs`. No rate fetched, no tenant read.

```csharp
public sealed record ValuationResult(
    decimal? UnitPrice,     // per gram / per coin / per unit of foreign currency; null = unquoted
    decimal? Amount,        // UnitPrice × quantity, in the display currency; null with it
    decimal PureGoldGrams,  // fine metal that physically moved, at NOMINAL fineness. Never null
    decimal? RateUsed       // the gram rate the price was quoted from; null when there was none
)
{
    public static ValuationResult Unquoted(decimal pureGoldGrams = 0m);
    public bool IsQuoted { get; }
}

public static ValuationResult Scrap(decimal grams, decimal payableFineness, decimal gramRate, decimal pureGoldGrams);
public static ValuationResult Bullion(Karat purity, decimal grams, decimal barGramRate);
public static ValuationResult Coin(decimal pureGoldGramsPerCoin, decimal payablePureGoldGramsPerCoin,
                                    decimal count, decimal gramRate);
public static ValuationResult SilverBullion(decimal grams, decimal gramRate);
public static ValuationResult Cash(decimal amount, decimal rate);
```

`UnitPrice` is nullable and not zero-as-sentinel **on purpose**. It used to be zero, which the POS
pre-filled straight into the price field: a seller who did not look could hand over a çeyrek for
nothing, and every figure downstream added up. Nullable makes the compiler ask each caller.

`Coin` is exactly the shape of `Scrap`: one figure prices the line, a different one books the metal,
so the shop's margin never becomes gold in a drawer and the drawer never quietly pays for the margin.

### `IValuationService` — the adapter

`Application/Common/Interfaces/Services/IValuationService.cs`, implemented by
`Infrastructure/Services/Valuation/ValuationService.cs` (Scoped).

Resolves the inputs the maths cannot know — the live gram rate, the tenant's scrap fineness and coin
has multipliers (through `TenantRateSheet`, read once per scope) — and does **no arithmetic of its
own**. That is what keeps the maths pinned by tests needing neither a database nor a rate feed.

```csharp
Task<Result<ValuationResult>> ValueAsync(
    ValuableRef asset, decimal quantity, ValuationSide side,
    DisplayCurrency currency, CancellationToken cancellationToken = default);
```

| Situation | Result |
| --- | --- |
| Ref fails `IsValid()` | `Valuable.InvalidReference` (400) |
| Negative quantity | `Valuable.NegativeQuantity` (400) |
| Coin not in the catalog | `Valuable.Coin.NotFound` (404) |
| Cash in the display currency | priced at 1:1 |
| Cash in USD/EUR | converted via `GetConversionRatesAsync` |
| **Cash in GBP** | **success, `RateUsed = null`, price empty** — operator types it |
| Scrap, bullion or a coin, the relevant gram rate unavailable | **success, unquoted** — the fine gold is still booked; the seller types a price |

**A missing rate is never a hard failure here.** It was, once — the counter could not take scrap at
all during a feed outage, with a customer standing there and a scale that still read a weight. Every
quotable line now degrades the same way sterling always did: empty price, seller fills it in, sale
carries on. `ExchangeRateErrors.GoldRateUnavailable`/`SilverRateUnavailable` (503) still exist, but for
a different door — sealing a fiş's own rate at completion, and sorting the product list by price; see
`CompleteSaleDocumentCommand` and PRICING-MODES.md.

> **`TenantScrapRates` and `TenantCoinRates` are read through `TenantRateSheet`, never straight off the
> context.** The global tenant filter is `CurrentTenantId == null || TenantId == CurrentTenantId`, and
> that null arm is a SuperAdmin bypass returning *every* shop's rows — keyed by hallmark or by coin,
> two configured shops make `ToDictionaryAsync` throw and one makes a document quietly measure its
> metal against a stranger's milyem. The sheet writes the predicate out (the documented exception to
> "never hand-write `WHERE TenantId = X`") and hands a request with no shop **no rows**, which falls
> back to the hallmark and the catalog. Every reader goes through it: the board, this service and both
> settings screens. The two `Save…` commands need tracked rows, so they repeat the predicate and refuse
> a request with no shop outright.

### Where the rates come from in development

The provider API does not exist yet, so `ExchangeRates` is filled two ways, and both write the same
captured payload: `tools/demo-data/run-seed-exchange-rates.ps1` for a freshly built database, and
`ExchangeRate:UseDevFeed` (Development only) for a tick that keeps them fresh while the app runs. A
freshly seeded test database has no scrap or coin rates at all — every purity and coin then falls back
to the hallmark and the catalog figure, which is the honest starting point. `run-seed-valuation-rates.ps1`
seeds the gold hurda milyem rows (alış/satış/has, one per karat); a manual script (`05-has-7000.sql`) is
what pins HAS to a round 7.000 and sets a 14K hurda and çeyrek sheet together, for checking a
profit figure by hand. `run-reset-trading-history.ps1` clears a tenant's fişler, vault transactions and
movements, and cari ledger, back to nothing — see `tools/demo-data/README.md`.

Two traps that make an empty-looking table:

- **The read path filters on `QueryDate >= now - MaxRateAgeMinutes`.** A one-shot insert goes
  invisible when that window passes, and the failure surfaces hours after whatever change appears to
  have caused it.
- **Anomaly detection compares against the last `SnapshotRowsPerPair` rows.** Writing one row into a
  database that still holds an earlier feed at another price level gets it rejected as `Anomalous` —
  correctly. Both writers fill the whole baseline for that reason.

`HaremFeedMapper` carries the unit rule the eventual API will need: Turkish gold is quoted per **gram**
(`ALTIN`), the international symbols per **troy ounce** (`XAUUSD`, `XAUEUR`). `BuyingPrice` is read
back as a gram rate, so an unconverted ounce misprices everything by 31× and still looks like a price.
Silver is the exception that is re-sourced rather than converted: the feed's own `XAGUSD` ounce price
does not reconcile with its `GUMTRY ÷ USDTRY`, while `GUMUSD` does. See
[EXCHANGE-RATE-CONTRACT.md](../exchange-rates/EXCHANGE-RATE-CONTRACT.md) — coins are no longer part of
that contract at all.

---

## Worked Example

The sale from the customer call, priced end to end. Has altın at **4,000 TL/g**; the tenant's scrap
sheet has 22K bought at **890‰**, with its has milyemi still at the hallmark (916‰, unedited); the
tenant's sarrafiye sheet buys a yeni çeyrek at **1,585 has**, at the catalog's own **1,605 has** figure.

A customer buys a three-piece set for **100,000 TL** and settles it with 50,000 cash, a 25,000 card
slip, two çeyrek, and some old 22K chain.

### Two çeyrek

```
buy multiplier      = 1.585 has              ← TenantCoinRate.BuyPureGoldGrams
unit price          = 1.585 × 4,000          = 6,340.00 TL     (rounded to the kuruş)
amount              = 6,340.00 × 2           = 12,680.00 TL
pure gold booked    = 1.605 × 2              = 3.210000 g      ← PureGoldGrams, the catalog/market figure
```

**Note what the price is not.** It is not the coin's metal content (`1.606664 × 4,000 = 6,426.66`,
invariant 3): the market pays for the minting, and no arithmetic over the weight recovers that. It is
also not the market's own quote, which this model no longer reads at all — it is the shop's own
buying multiplier, times today's has rate.

### 28.25 g of 22K scrap

```
unit price       = 0.890 × 4,000       = 3,560.00 TL/g      ← payable fineness
amount           = 3,560.00 × 28.25    = 100,570.00 TL
pure gold booked = 28.25 × 0.916       = 25.877 g            ← nominal fineness
```

Had the shop paid the 916‰ hallmark it would have handed over 103,508.00 TL for the same
25.877 g — **2,938.00 TL more**. That difference is the shop's margin, and it exists only because
`Amount` and `PureGoldGrams` follow different finenesses (invariant 1).

### The document

| Direction | Line | Amount | Fine gold |
| --- | --- | ---: | ---: |
| out | 3-piece set | 100,000.00 | *(from the product)* |
| in | cash TRY | 50,000.00 | — |
| in | card, 3 instalments | 25,000.00 | — |
| in | 2 × çeyrek | 12,680.00 | +3.210000 g |
| in | 28.25 g 22K scrap | 100,570.00 | +25.877 g |
| | **collected** | **188,250.00** | **+29.087000 g** |

Collected exceeds the sale, so the shop owes **88,250.00 TL** back — settled in cash from the drawer,
or left as a credit on the customer's current account. Which of those it is belongs to the sale
document, not here. What the shop *earned* is a separate figure from any of the above — see
[POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md) § What a fiş earned.

> Amounts above are what this layer returns. Posting them to a drawer and a ledger is
> `VAULT-CASH-SYSTEM.md` and `CUSTOMER-CURRENT-ACCOUNT.md`.

---

## The Karat Mirror Problem

`Karat21` (875‰) was added for this work — 21 ayar is standard in the Gulf trade and reaches Turkish
counters as scrap. Adding a karat means touching **five** places, and only one of them is checked by
the compiler:

| # | Site | Failure mode if missed |
| --- | --- | --- |
| 1 | `Domain/Products/Karat.cs` — enum, `KaratFineness` const, `FinenessByKarat`, `GoldKarats` | `GetFineness()` **throws** |
| 2 | `Application/Products/Common/StockValuation.cs` → `Measure()` | row contributes **0 g** — every gram total under-reports |
| 3 | `Application/Products/GetProducts/GetProductsQuery.cs` → `PriceSortExpression` | falls through to `Silver999Fineness` — **a 21K bracelet sorts as 999‰ silver** |
| 4 | Orval `core/api/models/karat.ts` | regenerate; never hand-edit |
| 5 | `shared/utils/product-helpers.ts` → `KARAT_OPTIONS` | fineness resolves to 0 — reads on the form as "no workmanship" |

Sites 2 and 3 exist because `KaratExtensions.GetFineness()` is a dictionary lookup EF cannot
translate, so the fineness table is mirrored by hand as a flat ternary chain at every query site.
**Mirrored tables drift, and neither drift breaks the build.**

`KaratFineness.GoldBarKarats` (24K/22K/14K — the hallmarks with a direct bar quote, invariant 2) is a
second, narrower mirror with the same failure mode: `shared/valuables/valuable.ts` →
`GOLD_BAR_KARATS` restates it for the "Gram Altın" purity picker, and `ValuationService
.ValueBullionAsync`'s `purity switch` restates it a third time to pick `GRAM_ALTIN`/`AYAR_22`/
`AYAR_14`. Falling out of step in either direction is silent: a karat missing from the picker just
never gets offered, and one missing from the service throws `UnreachableException` only when a stale
row or a direct API call reaches it.

Both mirrors are pinned, each side of the wire by its own test — by two different methods, because the
two chains are reachable in different ways.

Site 2 is an ordinary projection over scalar columns, so `Tests/Products/StockValuationTests.cs` runs
`StockValuation.Measure` client-side over real `Product` rows and compares each row against
`ProductCost` called on that same product. Both sides have to agree, so dropping a karat from the chain
— or the işçilik from either side — diverges them.

Site 3 answers a *price*: the fineness multiplied by a net weight, an işçilik and one of five rates, so
evaluating the expression whole says nothing about which branch the purity took. `Tests/TestSupport/
FinenessChains.cs` walks the EF expression tree instead, lifts the `Purity == Karat.X ? …` chain out of
it, compiles it to a `Karat? → decimal`, and `Tests/Products/PriceSortFinenessChainTests` evaluates that
for every enum member.

The sales report held a third mirror until it began reading a sealed has (`Product.SoldFineValue`, and
`SaleDocumentItem.FineValue` for older sales); it computes no fineness now, and `SalesFinenessChainTests`
went with it.

`Tests/Products/HallmarkTableSeamTests.cs` holds the client's copies to the same table by reading its
source — site 5's coefficients, and `valuable.ts`'s `GOLD_BAR_KARATS` and `SILVER_BAR_KARATS` against
the domain sets they restate. The client's list is matched on the **wire** spelling
(`JsonStringEnumMemberNameAttribute`), not the enum member name.

`PriceSortExpression` was extracted from the handler body to make site 3 reachable at all. It is
`internal static` for the same reason `GetSalesReportQueryHandler.Measure` is.

---

## Tests

`src/backend/Tests/Valuables/` — no database, no rate feed.

| File | Pins |
| --- | --- |
| `PureMetalTests` | has conversion per karat; agreement with the hand-mirrored query chains; no rounding; coin arithmetic |
| `ValuableRefTests` | one-discriminator invariant; family checks; `AssetKey` distinctness and format; value equality |
| `SettlementUnitTests` | currency/metal partition is total and exclusive; `DisplayCurrency` mapping both ways; shared numbering |
| `GoldCoinCatalogTests` | the coins the counter asks for; 916‰; **series relationships**; unique codes and display order |
| `ValuationMathTests` | **payable vs nominal fineness**; a coin priced off its has multiplier, not its weight; a missing rate is unquoted, not zero; rounding order |
| `ValuationRatesTests` | hallmark and catalog fallback; side selection; bullion ignores the scrap spread |
| `WorkedExampleTests` | **[the worked example above](#worked-example), executed** — every number on this page is asserted, so the explanation cannot drift from the code |

Elsewhere:

- `Tests/Products/KaratTests` — every declared karat has a fineness and a metal classification.
- `Tests/Products/PriceSortFinenessChainTests` — mirror site 3.
- `Tests/Products/StockValuationTests` — mirror site 2, against `ProductCost` row by row.
- `Tests/Common/ErrorTranslationTests` — every `ValuableErrors` code is translated in all three
  languages.

### Indexes

The two tenant rate tables get no standalone `TenantId` index: their composite unique indexes already
lead with `TenantId`, so `EntityIndexConventions` skips it.
