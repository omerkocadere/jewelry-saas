# Valuables & Valuation

**Last Updated**: September 11, 2026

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
6. [Valuation](#valuation)
7. [Worked Example](#worked-example)
8. [The Karat Mirror Problem](#the-karat-mirror-problem)
9. [Tests](#tests)

---

## Overview

A jeweler's counter deals in things that are not products. A customer pays for a bracelet with two
çeyrek and a fistful of old chain; the shop weighs the chain, reads its karat, and quotes a price.
None of that has a barcode, a `Product` row, or a place in the store's stock.

This layer gives those things one vocabulary and one price list.

Key design decisions:

- **Fine gold ("has") is the unit of account.** Five çeyrek, 28.25 g of 22K scrap and a 24K bar are
  only comparable once each is expressed as grams of fine gold.
- **What a shop pays for metal and what the metal is are two different numbers**, and both come out
  of every valuation. See [Money & Metal Invariants](#money--metal-invariants).
- **A quoted price is a suggestion, not a verdict.** Jewelers negotiate. Every price this layer
  produces pre-fills a field the operator can overwrite.
- **Coins are catalog data, not an enum.** A çeyrek ziynet and a çeyrek cumhuriyet are both 916‰ and
  weigh differently; shops trade regional variants a recompile would be needed to admit.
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
| `ValuationResult.Amount` | the **payable** fineness (tenant policy) | what the customer is paid |
| `ValuationResult.PureGoldGrams` | the **nominal** fineness (physics) | what enters the vault |

Price the scrap at 916 and the shop buys at a loss. Book the stock at 890 and the vault's has total
drifts below the metal actually in the drawer. `ValuationMath` keeps them apart by construction:
`PureMetal.Grams` only ever takes a `Karat`.

### 2. Has altın and gram altın are two instruments, not one

**Has** is the metal — the reference scrap is valued against, `CurrencyCode.HAS_ALTIN`, feed symbol
`ALTIN`. **Gram altın** is a stamped bar, a manufactured product with its own market: `GRAM_ALTIN`,
feed symbol `KULCEALTIN`, which the provider files under `SARRAFIYE` beside the coins. The 24K bar
bids under has and asks over it, on a spread twice as wide. Pricing a bar off has cost the shop about
27 lira a gram on each side of the trade.

So bullion follows the coin rule, not the scrap rule: the market's two sides are the two sides of the
trade, and the quote already **is** the price of a gram of bar — multiplying it by a fineness invents
a discount nobody agreed to. `ValuationMath.Bullion` is where that lives.

**Three hallmarks, three independent quotes — no ratio between them.** The provider quotes gram altın
directly at 24K (`GRAM_ALTIN`), 22K (`AYAR_22`) and 14K (`AYAR_14`); a bar exists at no other hallmark
(`ValuableKind.GoldBar` is restricted to `KaratFineness.GoldBarKarats` — see
[The Karat Mirror Problem](#the-karat-mirror-problem)). Deriving 22K from the 24K quote by fineness
ratio was tried and dropped: it repeated the has/gram-altın mistake one level down, discounting a bar
by an arithmetic nobody in the market agreed to. Each hallmark's `Amount` is exactly its own market
quote — mapping purity → `CurrencyCode` lives in `ValuationService.ValueBullionAsync`.

On screen the karat follows the kind rather than persisting across a change of kind: `ValuablePicker`
opens gold on **24K** and silver on **925** (`defaultPurity`, beside the per-kind option lists in
`valuable.ts`) — fine metal, so an unchanged default is the top of the list rather than a plausible
middle of it. Carrying the previous kind's karat over is what once offered gram altın at 22K — and
offered sterling at 22K, which is not a hallmark it has and which only failed at the backend, after
the weight and the price were typed.

Scrap keeps the other rule: one reference gram rate (has, any hallmark), and the shop's own buying and
selling milyem as the spread. Laying the market's bid/ask on top of that would charge the same spread
twice — and scrap has no hallmark restriction, because the shop's own milyem prices any of them.

### 2a. Silver has one instrument, so its bar reads the market's two sides

Gold's bar rule does not transfer symbol for symbol: the provider publishes exactly one silver
instrument, `GUMUS_TL` — a gram of fine silver. There is no `GRAM_GUMUS` beside it, so a silver bar
cannot be priced off "the bar's own market" the way `GoldBar` is.

What separates `SilverBar` from `ScrapSilver` is therefore the **spread**, not the symbol:

| | rate read | spread comes from |
| --- | --- | --- |
| `ScrapSilver` | `GUMUS_TL`, one side | the shop's own milyem (`TenantScrapRate`) |
| `SilverBar` | `GUMUS_TL`, **both** sides — bid buying, ask selling | the market |

999 is the quote's own basis, so a bar lands on exactly the quoted price — no fineness ratio, and
`ValuationMath.SilverBullion` takes no purity at all, precisely so nobody generalises one back in.
`SilverBarKarats` keeps the kind at 999 for the same reason: sterling reaches the counter as jewelry
or as hurda, and both already have a home.

If the feed ever gains a silver-ingot symbol, `ValuationService.ValueSilverBullionAsync` is the one
method that changes and the two sides keep their meaning.

### 3. A coin's price is quoted, never derived from its weight

A çeyrek does not cost what the gold in it costs — minting, recognisability and demand sit on top,
and that gap moves on its own. The price comes from the provider's own quote for that coin, carried
in `ExchangeRates` under the coin's `CurrencyCode`. Deriving it from `GramWeight × Fineness × gram
rate` put the gremse 3% away from where it actually traded, and nothing on screen said so.

The catalog weights still fix `PureGoldGrams`, which is physics and stays true whatever the price
does. **Price and metal move independently**: the shop's margin moves `Amount` and never
`PureGoldGrams`.

### 3a. Nothing prices at zero when a quote is missing

A coin no provider carries (reşat, hamit, anything a shop adds) and any coin at all during an outage
come back **unquoted** — `ValuationResult.UnitPrice` is `null`, not `0`. The counter leaves the field
empty and the seller types a price. Scrap behaves the same when the gram rate is unavailable: a
provider outage must not stop a sale, and a zero is a çeyrek handed over for nothing.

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

### 7. Precision

| Column | Precision | Why |
| --- | --- | --- |
| Money | `(18,2)` | house rule |
| Weighed grams | `(9,2)` | a jeweler's scale reads two decimals |
| **`GoldCoin.GramWeight`** | **`(9,4)`** | **a mint specification is not a scale reading** — a çeyrek is 1.7540 g, and 1.75 misprices every coin tender by ~0.2% |
| Fineness coefficients | `(6,4)` | milyem is quoted to the thousandth; shops use half-milyem steps |
| Margin percent | `(6,2)` | non-negative — the column says which way it widens |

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
    ScrapSilver = 5, // held by millesimal purity — quantity is grams
    SilverBar = 6,   // gümüş külçe, 999 only — quantity is grams
}
```

Scrap and bars are separate even though both are "grams of metal at a purity": they are counted apart
at the drawer, and they price apart (invariant 2). That holds on both metals — a 999 ingot booked as
`ScrapSilver` is paid at the shop's hurda milyem, which is a discount that belongs to alloy of unknown
provenance. Measured at a 74,20 gram rate against a 930 milyem: **5.190 lira a kilo.**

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
    public static ValuableRef ScrapSilver(Karat purity);
    public static ValuableRef SilverBar(Karat purity);
    public static ValuableRef Coin(int goldCoinId);

    public string AssetKey { get; }   // "CASH:TRY", "SCRAP:22", "BAR:24", "SLVR:925", "SBAR:999", "COIN:7"
    public bool IsValid();
}
```

**Exactly one discriminator is set**, and it must be of the right family — a gold karat for
`ScrapGold`, a silver purity for `ScrapSilver`, `999` and nothing else for `SilverBar`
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
public static decimal Grams(Karat purity, decimal weightInGrams);
public static decimal Grams(decimal gramWeight, decimal fineness, decimal count = 1m);
```

Nominal fineness only, no rounding (invariants 1 and 6). Runtime only — `GetFineness()` is a
dictionary lookup EF cannot translate.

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
    public string Code { get; set; }        // sync key + i18n key; never changes once shipped
    public decimal GramWeight { get; set; } // (9,4) — see invariant 7
    public decimal Fineness { get; set; }   // (6,4)
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; }

    public decimal PureGoldGrams => PureMetal.Grams(GramWeight, Fineness);  // not a column
}
```

`GoldCoinCatalog` owns the specifications in code. Two series, held apart because they weigh
differently:

| Code | Grams | Series | Relationship |
| --- | --- | --- | --- |
| `CEYREK_{ESKI,YENI}` | 1.7540 | ziynet | base |
| `YARIM_{ESKI,YENI}` | 3.5080 | ziynet | 2 × çeyrek |
| `TAM_{ESKI,YENI}` | 7.0160 | ziynet | 4 × çeyrek |
| `ATA_{ESKI,YENI}` | 7.2160 | cumhuriyet | base |
| `RESAT` | 7.2160 | Ottoman | = ata |
| `HAMIT` | 7.2160 | Ottoman | = ata |
| `GREMSE_{ESKI,YENI}` | 18.0400 | cumhuriyet | 2.5 × ata |
| `BESIBIRLIK_{ESKI,YENI}` | 36.0800 | cumhuriyet | 5 × ata |

All at 916‰. The catalog defines only the çeyrek and the ata as literals and derives the rest, so the
relationships cannot drift; the tests assert them anyway, because a typo in a coin weight does not
throw — it silently misprices every coin tender.

### Eski and yeni are one coin at one weight

Two rows per coin because the **market** quotes the mintages 0.3%–1.9% apart, not because they weigh
differently — they do not, and a test pins that. Each mintage carries its own `RateSymbol`, so the
split is what lets the two prices arrive at all. A shop counting them together settles at the wrong
number on every piece.

Reşat and hamit take no mintage, and no `RateSymbol` either: they are Ottoman, and **no provider
quotes them under any name**. They price at whatever the seller types, permanently — which is the
same path any coin takes during an outage, so it is one behaviour rather than a special case.

### `RateSymbol` links a coin to its quote

`GoldCoin.RateSymbol` is a nullable `CurrencyCode`. Null means nobody quotes this coin: the two
Ottoman pieces, and anything a shop adds itself.

**Why coins are enum members when the catalog is data.** The two lists answer different questions.
`GoldCoin` is what a shop *trades* and a shop can extend it; `CurrencyCode` is what a provider
*quotes*, which is the provider's fixed list. A coin a shop invents is quoted by nobody, so it needs
no symbol and loses nothing.

### `GoldCoinSeeder` syncs, it does not seed-once

Weights are mint specifications owned by code, so a correction has to reach databases that already
have the row. Matched on `Code`; `GramWeight`, `Fineness` and `DisplayOrder` are synced on every
startup.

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

Two flat per-tenant override tables, shaped after `TenantCategorySetting`: keyed by what they
override, with no parent settings entity above them.

| Entity | Unique key | Carries |
| --- | --- | --- |
| `TenantScrapRate` | `(TenantId, Purity)` | `BuyFineness`, `SellFineness` |
| `TenantCoinMargin` | `(TenantId, GoldCoinId)` | `BuyMarginPercent`, `SellMarginPercent` |

**The two are not the same kind of number.** A scrap fineness *builds* the price — the shop owns both
sides of it. A coin margin sits *outside* a price the market already set, so both its columns are
non-negative and both widen the provider's spread: which column it is carries the direction, and a
sign would be a second, contradictory answer.

**A row equal to the hallmark is deleted, never stored.** It prices identically to no row at all, so
keeping it would be a second way to say the same thing — and the two would part company the day a
hallmark constant is corrected. `ValuationSettings` therefore returns the complete sheet with the
fallbacks filled in and takes the complete sheet back, rather than patching rows.

Both verbs are `TenantAdmin`, the read included: the buying milyem *is* the markup on every trade,
and a seller who could read it could work out the shop's margin on their own tickets. The counter
never needs it — pricing goes through `Valuations`, which resolves these server-side and returns a
price.

### The fallback is the hallmark itself

`ValuationRates` resolves both, and says what happens when a tenant has configured neither:

```csharp
public static decimal PayableFineness(Karat purity, TenantScrapRate? rate, ValuationSide side);
public static decimal PayableFinenessFor(ValuableRef asset, TenantScrapRate? rate, ValuationSide side);
public static decimal MarginPercent(TenantCoinMargin? margin, ValuationSide side);
public static IEnumerable<TenantScrapRate> DefaultScrapRates();
```

A shop that has not set its rates must still be able to take scrap over the counter. Pricing metal at
exactly what it is means the shop makes no margin but **never accidentally buys at a loss**.
Inventing a default margin would be worse: the shop would pay less than the jeweler agreed, with
nothing on screen saying why.

The coin fallback follows the same reasoning and lands somewhere better: zero margin prices the coin
at exactly what the market quotes, which is a defensible price on day one rather than an absent one.

`DefaultScrapRates()` covers **every** purity, not only the gold ones — a shop that buys silver
scrap should not have to discover a missing row to find out it cannot.

---

## Valuation

### `ValuationMath` — pure

`src/backend/Domain/Valuables/ValuationMath.cs`. No rate fetched, no tenant read.

```csharp
public sealed record ValuationResult(
    decimal? UnitPrice,     // per gram / per coin / per unit of foreign currency; null = unquoted
    decimal? Amount,        // UnitPrice × quantity, in the display currency; null with it
    decimal PureGoldGrams,  // fine metal that physically moved, at NOMINAL fineness. Never null
    decimal? RateUsed       // the gram rate, or the coin's own quote; null when there was none
)
{
    public static ValuationResult Unquoted(decimal pureGoldGrams = 0m);
    public bool IsQuoted { get; }
}

public static ValuationResult Metal(Karat purity, decimal grams, decimal payableFineness, decimal gramRate);
public static ValuationResult Coin(decimal pureGoldGramsPerCoin, decimal count,
                                   decimal quotedPrice, decimal marginPercent, ValuationSide side);
public static ValuationResult Cash(decimal amount, decimal rate);
```

`UnitPrice` is nullable and not zero-as-sentinel **on purpose**. It used to be zero, which the POS
pre-filled straight into the price field: a seller who did not look could hand over a çeyrek for
nothing, and every figure downstream added up. Nullable makes the compiler ask each caller.

### `IValuationService` — the adapter

`Application/Common/Interfaces/Services/IValuationService.cs`, implemented by
`Infrastructure/Services/Valuation/ValuationService.cs` (Scoped).

Resolves the inputs the maths cannot know — the live gram rate for metal, the coin's own quote from
`IExchangeRateService.GetQuoteAsync`, the tenant's scrap fineness and coin margin — and does **no
arithmetic of its own**. That is what keeps the maths pinned by tests needing neither a database nor a
rate feed.

Coins are quoted in lira only, which is what providers publish; a document in another currency
converts through the ordinary cross-rate.

```csharp
Task<Result<ValuationResult>> ValueAsync(
    ValuableRef asset, decimal quantity, ValuationSide side,
    DisplayCurrency currency, CancellationToken cancellationToken = default);
```

| Situation | Result |
| --- | --- |
| Ref fails `IsValid()` | `Valuable.InvalidReference` (400) |
| Negative quantity | `Valuable.NegativeQuantity` (400) |
| Cash in the display currency | priced at 1:1 |
| Cash in USD/EUR | converted via `GetConversionRatesAsync` |
| **Cash in GBP** | **success, `RateUsed = null`, price 0** — operator types it |
| Scrap / bullion, gold rate missing | `ExchangeRate.Query.GoldRateUnavailable` (503) |
| Silver scrap, silver rate missing | `ExchangeRate.Query.SilverRateUnavailable` (503) |
| Coin not in the catalog | `Valuable.Coin.NotFound` (404) |

An unquotable currency is **not an error**. Refusing the tender would be wrong, and quoting sterling
as if it were lira would be worse — so the price comes back empty and the operator fills it in.

> The tenant filter scopes `TenantScrapRates` and `TenantCoinMargins` automatically. No handwritten
> `TenantId` predicate belongs in this service.

### Where the rates come from in development

The provider API does not exist yet, so `ExchangeRates` is filled two ways, and both write the same
captured payload: `tools/demo-data/run-seed-exchange-rates.ps1` for a freshly built database, and
`ExchangeRate:UseDevFeed` (Development only) for a tick that keeps them fresh while the app runs.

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
does not reconcile with its `GUMTRY ÷ USDTRY`, while `GUMUSD` does.

---

## Worked Example

The sale from the customer call, priced end to end. Gold at **4,000 TL/g**, the tenant buying 22K
scrap at **890‰**, and the provider bidding **10,803 TL** for a yeni çeyrek with the shop taking
**1%** under that.

A customer buys a three-piece set for **100,000 TL** and settles it with 50,000 cash, a 25,000 card
slip, two çeyrek, and some old 22K chain.

### Two çeyrek

```
market bid          = 10,803.00 TL     ← the provider's quote for this coin
unit price          = 10,803.00 × (1 − 0.01)
                    = 10,694.97 TL     (rounded to the kuruş)
amount              = 10,694.97 × 2    = 21,389.94 TL
pure gold booked    = 1.606664 × 2     = 3.213328 g   ← 1.7540 g × 0.916, physics
```

**Note what the price is not.** The gold in a çeyrek is worth `1.606664 × 4000 = 6,426.66` — the
market pays two thirds more for the minting, and no arithmetic over the weight recovers that. The
weight is here only to book the metal; the margin moved the money and left it alone — invariant 3.

### 28.25 g of 22K scrap

```
unit price       = 0.890 × 4000        = 3,560.00 TL/g      ← payable fineness
amount           = 3,560.00 × 28.25    = 100,570.00 TL
pure gold booked = 28.25 × 0.916       = 25.877 g           ← nominal fineness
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
| in | 2 × çeyrek | 21,389.94 | +3.213328 g |
| in | 28.25 g 22K scrap | 100,570.00 | +25.877 g |
| | **collected** | **196,959.94** | **+29.090328 g** |

Collected exceeds the sale, so the shop owes **96,959.94 TL** back — settled in cash from the drawer,
or left as a credit on the customer's current account. Which of those it is belongs to the sale
document, not here.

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
| 2 | `Application/Reports/GetSalesReport/GetSalesReportQuery.cs` → `Measure()` | row contributes **0 g** — every gram total under-reports |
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

Both mirrors are pinned, each side of the wire by its own test. `Tests/TestSupport/FinenessChains.cs`
walks the EF expression tree, lifts each `Purity == Karat.X ? …` chain out of it, compiles it to a
`Karat? → decimal`, and evaluates it for every enum member — sites 2 and 3. Evaluating the
surrounding projection is not an option: it reads navigations and calls `EF.Functions.DateDiffDay`,
neither of which runs client-side.

`Tests/Products/HallmarkTableSeamTests.cs` holds the client's copies to the same table by reading its
source — site 5's coefficients, and `valuable.ts`'s `GOLD_BAR_KARATS` and `SILVER_BAR_KARATS` against
the domain sets they restate. The client's list is matched on the **wire** spelling
(`JsonStringEnumMemberNameAttribute`), not the enum member name.

`PriceSortExpression` was extracted from the handler body to make site 3 reachable at all. It is
`internal static` for the same reason `GetSalesReportQueryHandler.Measure` is.

---

## Tests

`src/backend/Tests/Valuables/` — 86 tests, no database, no rate feed.

| File | Pins |
| --- | --- |
| `PureMetalTests` | has conversion per karat; agreement with the sales-report convention; no rounding; coin arithmetic |
| `ValuableRefTests` | one-discriminator invariant; family checks; `AssetKey` distinctness and format; value equality |
| `SettlementUnitTests` | currency/metal partition is total and exclusive; `DisplayCurrency` mapping both ways; shared numbering |
| `GoldCoinCatalogTests` | the coins the counter asks for; 916‰; **series relationships**; unique codes and display order |
| `ValuationMathTests` | **payable vs nominal fineness**; a coin priced off its quote and *not* off its weight; margin widens both ways; unquoted is null, not zero; rounding order |
| `ValuationRatesTests` | hallmark fallback; side selection; bullion ignores the scrap spread; defaults cover every purity |
| `WorkedExampleTests` | **[the worked example above](#worked-example), executed** — every number on this page is asserted, so the explanation cannot drift from the code |

Elsewhere:

- `Tests/Products/KaratTests` — every declared karat has a fineness and a metal classification.
- `Tests/Products/PriceSortFinenessChainTests` — mirror site 3.
- `Tests/Reports/SalesFinenessChainTests` — mirror site 2, both chains.
- `Tests/Common/ErrorTranslationTests` — every `ValuableErrors` code is translated in all three
  languages.

### Indexes

The two tenant rate tables get no standalone `TenantId` index: their composite unique indexes already
lead with `TenantId`, so `EntityIndexConventions` skips it.
