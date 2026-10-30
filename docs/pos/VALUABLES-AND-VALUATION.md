# Valuables & Valuation

**Last Updated**: October 7, 2026

The shared vocabulary for the unbarcoded valuables a jeweler's counter trades in — cash, minted coins
(sarrafiye), gold by weight and silver bars — and the arithmetic that turns a quantity of one into
money and into fine gold.

Foundation for the cash drawer, the current account and the multi-tender sale document. It owns no
screens of its own.

---

## Table of Contents

1. [Overview](#overview)
2. [Money & Metal Invariants](#money--metal-invariants)
3. [Domain](#domain)
4. [The Coin Catalog](#the-coin-catalog)
5. [Tenant Rates](#tenant-rates)
6. [The tenant's own has price](#the-tenants-own-has-price)
7. [Valuation](#valuation)
8. [Worked Example](#worked-example)
9. [The Karat Mirror Problem](#the-karat-mirror-problem)
10. [Tests](#tests)

---

## Overview

A jeweler's counter deals in things that are not products. A customer pays for a bracelet with two
çeyrek and a fistful of old chain; the tenant weighs the chain, reads its karat, and quotes a price.
None of that has a barcode, a `Product` row, or a place in the store's stock.

This layer gives those things one vocabulary and one price list.

Key design decisions:

- **Fine gold ("has") is the unit of account.** Five çeyrek, 28.25 g of 22K gold and a 24K gram altın
  are only comparable once each is expressed as grams of fine gold. Silver has its own register, has
  gümüş, and the two are never added together.
- **What a tenant pays for metal and what the metal is are two different numbers**, and both come out
  of every valuation. See [Money & Metal Invariants](#money--metal-invariants).
- **A quoted price is a suggestion, not a verdict.** Jewelers negotiate. Every price this layer
  produces pre-fills a field the operator can overwrite.
- **Coins are catalog data, not an enum.** A çeyrek ziynet and a çeyrek cumhuriyet are both 916‰ and
  weigh differently; tenants trade regional variants a recompile would be needed to admit.
- **A coin is priced in has, by the tenant's own multiplier — never by a provider quote.** See
  [invariant 3](#3-a-coin-is-priced-in-has-by-the-tenants-own-multiplier).
- **Barcoded stock is not a valuable.** A `Product` belongs to a store and moves by
  `TransferRequest`. Nothing here touches it.

---

## Money & Metal Invariants

The rules that everything downstream depends on. Most bugs in this area are a violation of one of
them.

### 1. Payable fineness ≠ nominal fineness

A jeweler buys 22K gold at around **890‰**, not at its **916‰** hallmark. That 26‰ gap is the
margin — it is the entire reason the tenant makes money on metal.

| | Follows | Used for |
| --- | --- | --- |
| `ValuationResult.Amount` | the **payable** fineness (`TenantGoldRate.Buy/SellFineness`) | what the customer is paid |
| `ValuationResult.PureGoldGrams` | the **nominal** fineness (physics) | what enters the vault |

Price the gold at 916 and the tenant buys at a loss. Book the stock at 890 and the vault's has total
drifts below the metal actually in the drawer. `ValuationMath` keeps them apart by construction, and a
**third**, independent figure — `TenantGoldRate.PureFineness`, the has milyemi — decides what a fiş's
profit is measured against: a tenant that buys 22K at 890 and counts it at 900 books that ten-milyem gap
as işlem kârı the moment the chain crosses the counter. See
[POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md) § What a fiş earned.

### 2. Metal is priced at the tenant's milyem × the live has kur

**Has** is the metal — `CurrencyCode.HAS_ALTIN`, feed symbol `ALTIN` — and every metal price in the
application is a figure × its live bid. A gram of gold costs the tenant's **alış** or **satış milyemi**
for its karat × the live has altın rate, and a gram of silver bar the same off has gümüş:
`ValuationService.ValueMetalAsync` → `ValuationMath.Metal`. The spread is the tenant's two milyem; laying
the market's bid/ask on top would charge the same spread twice. The feed's own bar quotes (`GRAM_ALTIN`,
`AYAR_22`, `AYAR_14`) are still written, never to price a valuable.

**Gold is one valuable, held by karat — and 24 ayar is gram altın.** What a customer brings in and the
gram altın the tenant hands out are the same metal at different karats, so they share one row per ayar and
its three figures (`TenantGoldRate`); there is no hurda sheet and no külçe sheet to disagree about the
same ten grams. **The counter takes gold in at any karat and hands it out at 24K only**
(`KaratFineness.GramGoldKarat`): 22 and 14 ayar leave as finished pieces, which are barcoded stock. The
server refuses any other karat on a giving line — `ValuableErrors.OnlyGramGoldIsHandedOut`, in
`CompleteSaleDocumentCommandValidator`'s `SaleItemInputValidator` — and the till mirrors it
(`GRAM_GOLD_KARAT`, `givenShelf`, `canBeHandedOut` in `shared/valuables/valuable.ts`), so its giving side
offers gold at 24K alone while the drawer dialogs, counts and transfers still move any karat. A satış on
another karat is a figure for the price boards; no fiş reads it.

**On screen the one kind is two shelves.** A jeweler keeps *gram altın* (24K) and *hurda* (every karat
below it, `ALLOYED_GOLD_KARATS`) apart, so a drawer dialog opens them from two buttons — `ValuableShelf`
in `valuable.ts`, which is a kind or one of those two halves, never a second kind on the server. A line of
gold at 22K is named "22K Hurda", and only 24K is "Gram Altın". 24 ayar is never hurda and never
jewellery: `KaratFineness.AlloyedGoldKarats` is what jewellery and a delivery line may be made at.

On screen a karat never outlives its kind, and is never guessed. Every screen that picks a valuable —
both POS baskets and the drawer movement, transfer and count line — picks it from the palette
(`shared/valuables/valuable-palette`): one tile per whole valuable, so 22K gold and 24K gold are two
tiles and there is no karat to carry over or to default. The POS line dialogs open on the row's or the
tile's own valuable; only with neither do they seed `defaultPurity` — gold on **24K**, a silver bar on
**999**.

### 2a. Silver has no scrap

`SilverBarKarats` keeps the silver bar at 999 for the same reason 925 sterling never gets a hurda row of
its own: finished silver jewelry reaches the counter as barcoded stock, not as a valuable, so the tenant
has no reason to buy silver by weight to melt and there is no silver counterpart to gold taken in by
weight. A silver bar's line books no gold (`PureGoldGrams` is 0); what it counts for in has gümüş is `FineValuation.Of`.

### 3. A coin is priced in has, by the tenant's own multiplier

A sarraf prices a coin the way it prices anything: **in has, not in lira.** A çeyrek is "1,605 has",
bought at 1,585 and sold at 1,625, and the lira price is whatever that many grams cost today at the
has altın rate. `TenantCoinRate` carries the three figures per coin — `PureGoldGrams` (what a piece
counts for on the drawer and the fiş), `BuyPureGoldGrams`, `SellPureGoldGrams` (the two prices). On
screen they carry gold's names — hasa dönüşüm çarpanı, alış milyemi, satış milyemi — counted per piece
rather than per gram. A tenant with no row for a coin trades at exactly `GoldCoin.PureGoldGrams`, the
catalog's own market convention: no margin, no accidental loss.

This replaced reading a provider's per-piece lira quote (`GoldCoin.RateSymbol`, since removed) plus a
percentage margin (`TenantCoinMargin`, since removed). That model could not price a coin nobody
quotes — reşat, hamit, anything a tenant adds itself — and could not price *any* coin during a feed
outage, because the coin's own price was the thing missing. Now every coin in the catalog prices off
the same has altın gram rate as gold, so reşat and hamit are ordinary rows rather than a
special case.

**`GoldCoin.PureGoldGrams` is the market's settlement figure, not the assay.** A çeyrek's metal
assays to `1.7540 × 0.916 = 1.606664` g; the market has settled a çeyrek at 1,605 for as long as
Turkish sarrafiye boards have existed, and that is the number every board in the country counts,
prices and trades on. It is therefore a **stored** column on `GoldCoin`, corrected by
`GoldCoinCatalog`/`GoldCoinSeeder` on every startup — not derived from `GramWeight × Fineness`, which
would silently drift a milyem and a half from what the tenant's own sarrafiye sheet says.

**Price and metal move independently, same as gold.** The tenant's alış and satış milyemi move the
price; the hasa dönüşüm çarpanı — `GoldCoin.PureGoldGrams`, or the tenant's own `PureGoldGrams`
override — books the drawer regardless of what either side paid for a piece.

### 3a. A coin comes back unquoted only when the has altın rate itself is missing

There is no longer a "coin nobody quotes" case. Every coin — including reşat and hamit, which no
provider has ever published a price for — prices through the same has altın gram rate as gold, via
the tenant's own multiplier. The only way a coin, a gold line or a silver bar comes back
unquoted (`ValuationResult.UnitPrice = null`, not zero) is the underlying gram rate being unavailable —
a feed outage. The counter leaves the field empty and the seller types a price; **the sale still
completes.** A provider outage must not stop a sale, and a zero is a çeyrek handed over for nothing.

The one deliberate exception is a **gram-denominated residual**, which still fails without a rate.
There is nothing for a human to type there, and guessing invents a debt in the wrong size.

### 3b. A gram-denominated residual converts at the **has** rate, through one door

`SettlementUnit.PureGoldGram` is fine gold by definition — "13 gram borç" means 13 grams of *has*, so
a customer settling it with 22K jewelry brings `13 ÷ 0.916 = 14.19` g of metal. Converting money into
that unit therefore divides by the **has** gram rate (`HAS_ALTIN`), never by a bar quote
(`GRAM_ALTIN`): a bar quote is the price of a manufactured product, not of the metal.

**The preview and the write read one snapshot.** The till asks `GET /api/Valuations/counter-rate`
(`GetCounterRateQuery`) with its basket's rate lock, and `CompleteSaleDocumentCommand` seals on that same
lock: the feed's has rate as it stood when the basket was first priced (§ 3c). They used to come apart
three times over. First the POS previewed the conversion off a 24K *bar* quote's ask while the handler
wrote it off the *has* bid — 0.6% apart, so a 100.000 TL residual read out loud as **13,981 g** and landed
in the ledger as **14,069 g**. Then the till asked the feed alone while the fiş was sealed at the tenant's
own has fiyatı. Last, the preview was worked out when the screen was drawn and the write when "Tamamla"
was tapped, seconds of market apart.

`PureGoldRate` holds the has altın answer and reports the rate in force (`rateInForceChange`) — the
board's, or in its absence what the counter typed — which is what the residual preview divides by; only a
residual carried in silver fetches the silver pair of its own. The typed figure alone is ever declared.

The preview and the write are now one figure, because both read the basket's rate lock. A rate the client
sent is still never accepted — it would record what the tenant was *told* it was quoted. The till sends the
lock's id, and the figure is the server's own copy.

### 3c. A basket is priced and sealed on one rate lock

**One snapshot per basket.** The first pricing action on an empty basket — a scan, a counter tray opening, or
a line dialog that shows a price — asks `POST /api/Valuations/rate-locks`, and the server keeps the
exchange-rate snapshot that request read under an id for `ExchangeRate:RateLockMinutes` (10). Every price
the till then asks for carries the id (`scanProduct`, `getProductById`, `valueValuable`, `getPriceBoard`,
`getCounterRate`), and so does `CompleteSaleDocumentCommand`, which is refused without one.
`RateLockBehaviour` pins the request's `IExchangeRateService` to the locked snapshot before the handler
runs, so no handler knows a lock exists: the label, the standard values, the cost, the has rates and the
fixed-cost conversions all read one copy.

**Why.** A label used to be priced when the piece was scanned and the fiş sealed when "Tamamla" was
tapped. Has altın moves every few seconds: prod fiş `2026-00001` was priced at 6.645,74 and sealed at
6.647,03, so a 0%-margin sale reported −0,001 has and asked the owner to confirm a ₺4,12 loss. On one
snapshot the fiş's rate reproduces its own prices.

**A lock is taken by what needs a price, never by a surface opening.** A dialog on money in the fiş's own
currency — a wire, a card, lira over the counter or handed back as change — shows no price, its quote asks
nothing, and its opening takes no lock (`opensOnAQuote`). "Havale" on an empty basket used to open a new
lock on every press, and both price boards and the rate read-out were read again on it: four requests for
a dialog that prices nothing. Turned to dollars while it is open, the dialog's quote asks the till for the
lock itself (`LineLock.need`, once per thing wanted). Under lines there is nothing to ask:
the dialog is shown the basket's own lock. Over an empty basket it is a new one, whatever the holder was
left holding (`SaleDraft.lockForOpenLine`). The refusal over a lapsed rate is not narrowed: "Kur eskidi.
Önce kuru yenile." stops every line dialog, priced or not.

**A basket with a line in it holds a lock that was taken for this basket.** "Havale" pressed and cancelled
asks the server nothing; saved as the basket's first line, the basket takes a new lock as the line lands
(`SaleDraft.addTender` → `RateLockHolder.begin`) — whatever the holder was left holding: nothing, a lapsed
lock, or a live one from a tray opened and shut. The line itself says whether it brought a lock. One that
carries a label was read on the basket's lock — a tile, a quote, a scanned piece — and changes nothing. One
with no label from a dialog on money at par always takes a new lock, since that dialog took none. Any other
line with no label — a tile at par, a price typed by hand where nothing quoted — came from a tray, a quoting
dialog or a scan, which did ask for the basket's lock: a live one stays, and a new one is taken only when
none is live. The line lands at once and the lock follows; until it is here nothing is priced, the basket is
not stale, and "Tamamla" is greyed. `lockForSealing` never opens a lock: opened as the fiş was sent, it sealed
a residual in has at a rate nobody had read out — the read-out's lock-less figure dated from when the screen
was drawn. If the basket's lock will not open, the basket holds none and reads as one whose rate has to be
renewed (`SaleDraft.rateStale`): the interceptor reports the open, the bar offers "Kuru yenile", and nothing
is priced or sealed until that tap takes a lock.

**A fiş is sealed at the rate on screen, or it waits.** "Tamamla" is greyed while the basket's lock is on its
way, and for one round trip more: until the rate read-out has read its figure on the lock the basket holds
(`SaleDraft.sealsAtRateReadOn`, told by `PureGoldRate.rateReadOnChange`). The read-out keeps the figure it
had on screen while a new lock's own is asked for — the row does not blank — and a tap in that moment sealed
a has figure other than the one shown. The same after a renewal, while the read-out moves to the new lock.
No sentence is said for it: it is a wait, not something to fix. A read-out with no figure on hand and its ask
still out has read nothing yet, and says that rather than the lock it was handed: a rate typed after an
earlier read failed is still in force then, and the lock being asked may hold one of its own. And it cannot
stick: a lock that will not open leaves the bar's renewal, an ask in flight ends as an answer or as a failure,
and a read-out whose ask failed is showing its box, not the earlier figure.

**A lock left behind prices nothing.** An empty basket may still hold the lock of a pricing action nothing
came of — a tray opened and shut, a piece that was refused. Its next pricing action takes a new one
(`SaleDraft.lockForPricing` → `RateLockHolder.fresh`), and if that one will not open the basket holds none.
Kept, as a renewal keeps a basket's own, the old lock was live again the moment the open failed, and the
tray that had just asked for a new one priced its first line on it. The interceptor reports the open; the
tray's tiles carry no price, the read-out goes back to the rate of the moment, and the next pricing action
asks again. A failure that lands after the basket was released drops nothing: what is held by then is the
next basket's (`fresh` and `begin` both).

Nor is a line dialog shown it. Over an empty basket a dialog is shown only a lock it asked for itself
(`SaleDraft.lineLock`): as it opened on something that needs a price (`lockForLine`), or when its quote
asked (`lockForOpenLine`). Handed whatever the holder held, "Havale" opened on lira over a tray's lock from
minutes ago and turned to dollars found that lock live and asked for none, and its line — labelled, so
nothing looked again as it landed — began the basket on it: the first price told at a rate up to ten
minutes old. A dialog that has not asked is shown nothing of the holder at all, neither an open another
action has in flight nor a lapse, so it never waits on, or calls lapsed, a lock it will not be shown. Once
it has asked, every later price in that opening finds its lock live and asks for nothing. What it asked for
is its own only while it is open: the basket forgets it as the dialog closes, whichever way it is left, and
as the basket is reset (`SaleDraft.lineClosed`, `reset`). So the rule does not rest on the next opening
telling the basket anything — a dialog put on screen without a word is shown no lock of an empty basket's
until its own quote asks. Under lines a dialog is shown the basket's own lock, and "the rate has to be
renewed" for both ways a basket gets there: its lock lapsed, or its own would not open.

**A board is read only while its tray is open.** A side's price board (`injectPriceBoard`) is asked when a
tray of that side is open — and on screen: a phone shows one basket's tray at a time — and the basket holds
a live lock, once per lock (`boardQuestion`). Shut and opened again on the same lock, a tray asks nothing:
the answer on hand is that lock's, and on a lock it cannot change. A lock taken while no tray is open — a
piece scanned, a dialog — reads no board at all; both sides used to be read on every lock the basket took.
The answer goes with its lock, tray open or shut, so a tray opened on another lock shows no price until
that lock's own answer lands. A dialog's quote is kept on the same terms (`injectValuableQuote`): one
request per question per lock, so the dialog opened again on the same valuable, or a coin picked a second
time, asks nothing and shows its figure at once.

**No clock asks the server while a lock is held.** An open tray's board and an open dialog's quote used to
be asked again every fifteen seconds. On a lock every answer to one question is the same figure, so all a
re-ask could find was a lock the server had dropped early — a restart — and the next request that carries
the lock finds that anyway, records the lapse and says "Kur eskidi": a scan and the fiş (`recordLapse`), a
quote, a board and the read-out's rate (`reportingRefusal` → `RateLockHolder.refuse`). A renewal never
sends the old lock at all. A lock running out is counted on this device and turns the screen without a
request; the countdown is the only timer the till runs. A board or a quote whose ask *failed* has no
answer, and is asked again by a tap, never by a timer: its own retry, the tray or the dialog next opening,
or the question changing — another valuable, another lock.

**A request that failed is said as that, never as "no rate".** A board says it in its tray and a quote under
its price box (`PriceBoard.failed`, `ValuableQuote.failed`), each with the shared `<app-load-error>` and its
retry, and each request claims its own errors (`suppressErrors()`) so the failure is not toasted as well.
A lock that would not open is said the same way under a dialog's price box: with no lock no quote is sent at
all, so that — not a failed quote — is how a dropped connection usually meets a first line, and it used to
read "Kur yok". Its retry asks the till for the lock again (`LineLock.need`), and the lock
landing asks the price; the open itself is reported by the interceptor, as every failed open is.
"Kur yok — fiyatı elle girin" is kept for the case it is true of: the server answered, and nothing quotes
this valuable. It is an instruction, and a seller who obeys it saves a line with no label, which a renewal
never moves — so it must not be said about a dropped connection. The price box stays usable either way.
The dialogs read the lock they are shown as signals (`[lock]="draft.lineLock"`), not as three values bound
in the till's template: a value is a pass behind the basket's answer to the quote's own ask, and for that
pass — a price wanted, no lock, none coming — the failure's notice was drawn, and it fades as it leaves.

**The rate never comes from the client.** The till carries an id; the figures are the server's own copy.
An unknown or expired id is `RateLock.Expired` (409) — which is also what a restart looks like, since the
locks live in process memory (`RateLocks`, shaped after `PriceScreenPairings`).

**A price enters the basket only on the lock the basket holds.** A scan awaits its lock, then its price,
then adds the line; the basket can leave that lock in between (the sale before it completed and the basket
was reset; an empty basket took a new lock for another pricing action). `SaleDraft.pricedOnHeldLock` is asked
before the line goes in, and a price that came back on a lock the basket has left is read once more on the
one it holds. A tray is keyed on the live lock id and a dialog on the lock it is shown, so neither shows a
price while a new lock is on its way.

**A price may be kept; a rate may not.** Past the ten minutes the bar says "Kur eskidi" where "Tamamla" was,
and the till renews on a tap (`RateRenewalFlow`): a new lock, every line's tenant price read again on it
(`readTenantPrices`), both outcomes worked out (`renewalOf`). If the lines still at their label come to the same
money, they are written back and "Tamamla" returns. If not, the question is put **before anything is
written** — "Yeni fiyat ₺Y" or "Eski fiyat ₺X kalsın" — and the basket takes the answer only if it is still
the basket the prices were read for, on the lock it holds (`SaleDraft.reprice`). Both figures are the lines
at their label netted as the fiş nets them, and both are stated in the direction the old one runs: the new
one is under zero only when a trade-in's net has crossed to the other side — the customer was to pay ₺10
and the tenant now pays ₺15 is "Yeni fiyat −₺15,00". A question nobody answered —
its lock ran out, the basket was edited — is not "eski fiyat kalsın": the bar goes back to "Kur eskidi" and
the next renewal asks again. A line that cannot be read stops the whole renewal and is named; a piece nothing
can price on the new lock keeps its price and loses its label (the server's 0 is "no rate", never a price).
Nothing in a basket re-prices by itself, and a hand-typed price is never touched. A renewal interrupted
because the basket was emptied meanwhile says nothing: there is nothing left to renew, and an empty basket
takes a new lock with its next pricing action.

**A lock opened in the feed's silence is silent, and stays silent after the feed is back** — its snapshot
does not change. The counter types the rate (`PureGoldRate`), and the same "Sepet kuru" row the read-out
has sits over the input while the lock is held: the time left, and "Kuru yenile". One tap takes a new lock;
if that one has a rate the typed figure is dropped, and if the feed is still silent it stands. A piece
scanned in that silence has no price on the lock and is asked for, never added at zero — see
`POS-SALES-SYSTEM.md`.

**The read-out is always handed the lock the basket holds, lapsed or not, and it offers the renewal itself
whenever the bar does not.** Under lines a lapsed lock is still their rate: the read-out keeps it, muted,
and the bar says "Kur eskidi · Kuru yenile" (`SaleDraft.rateStale`, which is also what the read-out is
told). Over an empty basket nothing is stale and the bar says nothing, so the read-out keeps its own
"Kuru yenile" beside the muted figure — or, for a lock opened in the feed's silence, beside the caption
over "Kur beslemesi yok" and the input — with no time left to state. That tap is the same renewal; on an
empty basket it opens a new lock and installs nothing. Nothing is re-keyed by the clock or by the basket
emptying, so neither sends a request: a lock running out turns the screen and asks the server nothing.

**The till counts a lock on its own clock, from the moment it asked for it** (`heldLockOf`): the server's
`LifetimeSeconds`, less five seconds, from when the open was sent — never the server's timestamp, and never
from when the answer arrived, which would let the answer's journey eat the margin. The countdown on screen
runs a timer only while a lock is counting down.

### 4. Quantity is always positive

Direction is carried by `ValuationSide` and by the ledger entry that records the result, never by
the sign of a quantity. A negative quantity is `ValuableErrors.NegativeQuantity`.

### 5. Amount = round(UnitPrice) × quantity

The unit price is rounded **first** — to the minor unit for metal and coins, to four decimals for cash,
whose unit price is a kur (a lira in dollars is 0,0243) — then the amount is derived from it. The
operator reads the unit price and may overwrite it, so the line has to check out as price ×
quantity; deriving the amount from an unrounded intermediate prints a line whose own arithmetic does
not add up. `MidpointRounding.AwayFromZero` — the kuruş goes to the customer.

### 6. No rounding inside a conversion

`PureMetal` does not round. Rounding every intermediate conversion and then summing is how a day's
ledger ends up short by a tenth of a gram. Callers round at the display or storage edge.
`ValuationMath.RoundFineGrams`/`FineGramsOf` are the one place fine-gram figures round, to three
decimals, away from zero. A stock purchase's has debt is rounded once more, to the cari ledger's two,
where it is added up (`StockPurchaseDebt.Of`).

### 7. Precision

| Column | Precision | Why |
| --- | --- | --- |
| Money | `(18,2)` | house rule |
| Weighed grams | `(9,2)` | a jeweler's scale reads two decimals |
| **`GoldCoin.GramWeight`** | **`(9,4)`** | **a mint specification is not a scale reading** — a çeyrek is 1.7540 g, and 1.75 misprices every coin tender by ~0.2% |
| Fineness coefficients (`TenantGoldRate.*Fineness`) | `(6,4)` | milyem is quoted to the thousandth; the screen takes whole milyem (`PrecisionScale(4, 3)`), and stored half milyem were rounded once by `NormalizeFinenessToWholeMilyem` |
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
    Gold = 3,        // altın, held by karat — quantity is grams; 24K is gram altın, the rest is taken in
    // 4 and 5 are gaps: GoldBar (folded into Gold) and ScrapSilver (retired) — see below
    SilverBar = 6,   // gümüş külçe, 999 only — quantity is grams
    GoldJewelry = 7, // etiketsiz mamul, held by alloyed karat (never 24K) — quantity is grams; never on a fiş
}
```

**Unbarcoded jewellery is a valuable the counter does not trade.** It is held, moved by hand,
transferred and counted like the rest, and it is on no fiş, no quote and no price board
(`IsOnTheCounter`); it counts at its hallmark in full, with no çarpan of the tenant's. See
[STOCK-PURCHASES.md](STOCK-PURCHASES.md).

**There is no gümüş hurda, and no gold-bar kind.** A drawer's only silver valuable is a stamped bar.
Finished silver jewelry is barcoded stock, not a valuable, and the tenants this serves do not buy silver by
weight to melt — so there is no counterpart to `Gold` and no silver milyem to set. `ScrapSilver` was
retired whole: the kind, its milyem rows, the POS picker option and the copy that named it. `GoldBar` was
folded into `Gold`, whose 24K row is gram altın. 4 and 5 are deliberate gaps, never reused, so every
stored int keeps meaning what it meant (`TenderKind`'s 6 and 7 likewise).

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
    public Karat? Purity { get; init; }             // gold, a silver bar and unbarcoded jewellery only
    public int? GoldCoinId { get; init; }           // GoldCoin only

    public static ValuableRef Cash(SettlementUnit currency);
    public static ValuableRef Gold(Karat purity);
    public static ValuableRef SilverBar(Karat purity);
    public static ValuableRef GoldJewelry(Karat purity);
    public static ValuableRef Coin(int goldCoinId);

    public string AssetKey { get; }   // "CASH:TRY", "GOLD:22", "SBAR:999", "JEWEL:18", "COIN:7"
    public bool IsValid();
}
```

**Exactly one discriminator is set**, and it must be of the right family — a gold karat for
`Gold`, an alloyed one (below 24K) for `GoldJewelry`, `999` and nothing else for `SilverBar`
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
metal's weight leak into the other's total would overstate the tenant's position by the whole misrouted
drawer.

**There is no `SilverOf`, and there was no room for one.** What a drawer or a fiş counts a silver
valuable at is `FineValuation.Of`, on the tenant's own board rather than at the hallmark, exactly as for
gold; a second entry point answering the same question at nominal fineness only was dead in production
and would have been the copy that disagreed. `Grams(purity, weight)` remains for the one arm that needs
it — 999 is the only mark a silver bar exists at, so it has no milyem spread to set.

### `ValuableErrors`

| Code | Type | Raised when |
| --- | --- | --- |
| `Valuable.InvalidReference` | 400 | the ref fails `IsValid()` |
| `Valuable.Coin.NotFound` | 404 | a tender names a coin not in the catalog |
| `Valuable.NegativeQuantity` | 400 | direction was expressed by a sign (invariant 4) |
| `Valuable.NotOnTheCounter` | 400 | unbarcoded jewellery was put on a fiş line, or a quote was asked for it |
| `Valuable.OnlyGramGoldIsHandedOut` | 400 | gold of any karat but 24K was put on a fiş's giving (item) line (invariant 2) |

All five are translated in `AppTranslations.{tr,en,de}.json`; `ErrorTranslationTests` fails the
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
and — like every coin now — price through the tenant's own multiplier rather than through a provider
quote that never existed for them in the first place.

### `GoldCoinSeeder` syncs, it does not seed-once

Weights and has figures are mint/market conventions owned by code, so a correction has to reach
databases that already have the row. Matched on `Code`; `GramWeight`, `Fineness`, `PureGoldGrams` and
`DisplayOrder` are synced on every startup.

Two deliberate exclusions:

- **`IsActive` is not synced** — a tenant that retired a coin it does not trade should not have it
  reappear on every restart.
- **Rows the catalog no longer lists are left alone** — a retired coin still has movements and
  tenders pointing at it. Retiring is `IsActive = false`, never a delete.

**The read query returns retired coins, flagged, and does not filter them.** Filtering there looks
right and breaks the screens: a drawer resolves a coin's name from that list, so a balance holding a
retired coin would render as "unknown" — the tenant's own metal, unnamed. Hiding them belongs to the
picker, and only the picker.

---

## Tenant Rates

Six flat per-tenant override tables, shaped after `TenantCategorySetting`: keyed by what they
override, with no parent settings entity above them.

| Entity | Unique key | Carries |
| --- | --- | --- |
| `TenantGoldRate` | `(TenantId, Purity)` | `BuyFineness`, `SellFineness`, `PureFineness` |
| `TenantCoinRate` | `(TenantId, GoldCoinId)` | `PureGoldGrams`, `BuyPureGoldGrams`, `SellPureGoldGrams` |
| `TenantSilverBarRate` | `(TenantId, Purity)` | `BuyFineness`, `SellFineness`, `PureFineness` |
| `TenantFineRate` | `(TenantId, Metal, Currency)` | `GramPrice` |
| `TenantCurrencyRate` | `(TenantId, Currency)` | `BuyMargin`, `SellMargin` |
| `TenantPureGoldRate` | `(TenantId)` | `BuyFineness`, `SellFineness` |

**One concept runs through the first three, and it has one name: the hasa dönüşüm çarpanı** — has grams
one unit of a valuable counts for. A çeyrek at 1,605 per piece, a gram of 22K gold at 0,900 per gram, a
gram of silver bar at its own figure: one multiplication with three sources for the multiplier. They are
resolved into one table while the board is built (`ValuationRates.FineConversions` →
`ValuationBoard.FineConversions`), keyed by the `ValuableRef` itself, so `FineValuation.Of` is left with
`quantity × çarpan` and decides nothing. The columns keep their own names because their units differ —
grams per piece for a coin, a coefficient per gram for metal — but the question they answer is one
question, and the screens say so.

**The fourth is not a çarpan at all.** `TenantFineRate` is a *price*: what the tenant says a gram of fine
metal costs. A çarpan is a convention that holds for years; a price moves every minute. Filing them under
one name would put a figure nobody revisits beside one that goes stale in an afternoon — see
[The tenant's own has price](#the-tenants-own-has-price).

**The fifth is a margin on a quote the market already sides.** `TenantCurrencyRate` is the lira a tenant
takes off the feed's bid when it takes a USD or EUR note in, and adds to the ask when it hands one out
(`ValuationRates.CashPayableRate`). A note has a market spread of its own, so the tenant's margin sits on
the side it trades on and never across the middle. It applies against lira only (`SpreadCurrencies`),
and a row of 0/0 is deleted rather than stored. Only a tenant that keeps its books in lira has one to set
(`ValuationRates.SpreadQuoteCurrency`): every fiş is in the tenant's own currency, and a dollar or euro fiş
converts a note at the plain rate — so the settings sheet sends such a tenant no spread rows, and its page
shows no spread card. Rows saved while it was in lira stay, hidden, until it switches back.

**The sixth prices a line, not a valuable: the has line of the tenant's price boards.** "Has Altın" heads
every Turkish board, and `TenantPureGoldRate` is the tenant's alış and satış milyem on it —
`ValuationService.QuotePureGoldAsync` prices a gram of has as that milyem × the live has rate, the rule
gold follows at 1000‰. Nothing at the counter is sold as has (gram altın is 995 and the 24K row's), so
there is no çarpan and no drawer or fiş reads it. With no row both sides are the rate itself; a row of 1/1
is deleted rather than stored; the validator holds alış ≤ 1 ≤ satış (`Valuation.PureGoldBuyOverHas`,
`Valuation.PureGoldSellUnderHas`) — `ForbidLoss`'s ordering with has itself as the çarpan. It is one row,
so the command's "left out" is `null` rather than an empty list. See
[PRICE-SCREENS.md](../price-screens/PRICE-SCREENS.md).

**Gold's three figures answer three different questions.** `BuyFineness`/`SellFineness` build the two
prices — the tenant owns both sides of it. `PureFineness`, its çarpan, is separate on purpose: it
is what a fiş's profit is measured against, so a tenant that buys 22K at 890 milyem and counts it at 900
books that gap as işlem kârı the moment the chain crosses the counter, independent of what it later
sells the metal for. Defaults to the hallmark when the tenant has set no row, which is what makes an
unconfigured purchase earn exactly nothing. Only the 24K row's satış is ever charged at the counter; on
another karat it is the figure a price board shows beside the alış.

**The silver bar carries the same three figures** (`TenantSilverBarRate`; 999 alone, so one row at most
per tenant): `BuyFineness`/`SellFineness` build the two prices against the live has gümüş rate, and
`PureFineness` is what the tenant counts a gram of bar as. Both tables implement `IFinenessRate`, so one
routine reads either (`ValuationRates.PayableFineness`, `CountedFineness`) and one saves either.

**Which figures may pass 1.** A stamped gram altın does not change hands at its metal content: the
market pays a premium for a certified, resaleable bar. A tenant that books one at 0,995 understates the
metal it is holding by that premium, and one that sells at 0,995 gives the premium away. So gold's
**satış** and all three of a silver bar's figures may pass 1 — bounded at
`ValidationLimits.MaxFineConversion`, a digit-slip guard rather than a market view. Gold's alış and
çarpan never pass the karat's hallmark: gold taken in is refined, and there is no premium to carry.

**Coin's three figures are the has equivalent of the same three questions.** `PureGoldGrams` is what
the drawer books and the fiş counts a piece as; `BuyPureGoldGrams`/`SellPureGoldGrams` are the two
prices. A missing row means all three fall back to `GoldCoin.PureGoldGrams` — the tenant trades at
exactly the catalog convention, earning nothing and losing nothing.

**A gold or silver bar row at the hallmark on all three figures is deleted, never stored** — it prices
identically to no row at all, so keeping it would be a second way to say the same thing, and the two
would part company the day a hallmark constant is corrected. `ValuationSettings` (Değerleme Ayarları —
gold, sarrafiye, the silver bar, the has line, the has fiyatı and the döviz farkı on one screen) returns
the complete sheet with the fallbacks filled in. Each card saves on its own, sending its own section
whole through the same command with the others left empty — the command leaves a section it was not
sent alone.

**Every row can go back to its default** — the figure the counter uses when nothing is set: the hallmark
for gold and the silver bar, the catalog's has for a coin (`CoinRateDto.CatalogPureGoldGrams`, sent so the screen
never remembers or works it out), the has itself (1000) for the has line, no spread for a note. The button only fills the
boxes; the card's Kaydet saves them, and the rules above then store no row — except for a coin, whose row
is kept at the catalog figure. The coin's save shape is `CoinRateInput`, narrower than the row the sheet
reads, for `FineRateInput`'s reason: the code and the catalog figure are context, not the tenant's to write.

**A coin row is different: every row sent is stored, even one that equals the catalog figure.** A
hallmark is a physical constant; a coin's catalog has is a market convention the seeder itself may
correct and push out to every database. A tenant that typed 1,605 has said 1,605 deliberately — dropping
the row because it happens to match today's convention would let the next correction silently restate
what the owner chose. Coins are edited and saved with the rest of the sheet for the same reason gold is:
the three figures on a row are read together, and landing half of a change is a spread nobody chose.

**Neither reads or writes a provider quote.** Both verbs are `TenantAdmin`, the read included: a
buying milyem, for gold or for a coin, *is* the tenant's margin on every trade, and a seller who could
read it could work out the tenant's own margin on their own tickets. The counter never needs either
directly — pricing goes through `Valuations`, which resolves both server-side and returns a price.

**No row may be set to lose metal (2026-09): alış ≤ hasa dönüşüm çarpanı ≤ satış, on every gold, coin
and silver bar row, and gold is never bought or counted over its hallmark.** A buying figure over the
çarpan pays for more has than the tenant counts — every purchase a loss; a selling figure under it takes in
less — every sale a loss; gold over its mark books has a refinery will never pay for. These used to be allowed (or, for the
hallmark, only warned about) as "a commercial decision"; the owner's rule is that the board may not be
set to lose, and a one-off concession belongs on the fiş, where the seller types the agreed price and the
profit shows it. The rule is `SaveValuationSettingsCommandValidator.ForbidLoss` on the server and
`forbidLoss` on the screen, and each refusal lands under the box that crossed the line — never as a
page-level banner. A silver bar's figures and gold's satış may sit over the hallmark: that is the premium
a certified piece carries.

Beyond that, the validator refuses a figure that cannot mean anything: a gold alış or çarpan outside 0–1,
a satış or a silver bar figure past twice its weight, a has figure at or below zero, a figure that is not
a whole milyem, a purity the sheet does not hold (a silver mark on the gold sheet), or a duplicate row.

**Milyem is typed whole (2026-10): 890, not 0,890.** Every milyem box on the sheet — gold, the silver bar,
the has line — takes a whole number of milyem, the way a jeweler says it and the way a product's işçilik is typed.
The wire is unchanged: the API carries the fraction (0,89), and the screen converts at its edges with
`toMilyem` on the way in and `fromMilyem` on the way out (`shared/utils/product-helpers`, the same pair the
işçilik uses), so a draft holds milyem and a payload never does. The validator is the narrower door to
match: `PrecisionScale(4, 3)`, which is whole milyem — a half milyem (0,8925) is refused because the box
could not show it back and the next save would round it away — and its lowest figure is the floor, one
milyem (0,001). The ceilings are the same figures in milyem: 1000 on gold's alış and çarpan, 2000 on its
satış, on every silver bar figure and on the has satış, and the has alış stops at the has itself (1000). The coin card (has grams per piece) and the
döviz farkı (lira) are not milyem and are untouched. The number box takes no decimal sign, so "0,890"
typed the old way lands as 890; a figure that drops a digit ("0,89" → 89) is as valid as any alış under its
çarpan, and what catches the same slip on satış or çarpan is the ordering above, not a bound.

**A çarpan meets two has figures, and the screen names both.** A **price** is always çarpan × the
feed's live has altın **alış (bid)** — `ValuationService`, never the satış, never the `KULCEALTIN` bar,
and never the tenant's has fiyatı: trading at the live Harem rate is the product. **A fiş's has count** —
its has equivalent, its profit, its loss check — is measured at that same feed rate, on the basket's
rate lock (`Valuer.DocumentBoardAsync`). **The has value of what the tenant holds** — the drawer's, and
Mağaza Mevcudu's — is `Valuer.HoldingsBoardAsync`, measured at the tenant's own günün has fiyatı when it has
one. The sarrafiye price preview reads the feed for the first reason.

---

## The tenant's own has price

`TenantFineRate` is **günün has fiyatı**: the figure the owner sets in the morning, per metal and per
currency — "bugün has 7.000". Three rules, all the owner's (2026-09; the second reversed 2026-10-03):

- **It never prices anything.** Alış and satış always come off the live feed (`ValuationService`); the
  tenant trades at the Harem rate, which is the product.
- **It never counts a fiş.** A fiş is where profit and loss are decided, so everything on it runs on one
  rate, the market's: its label, its loss check, the has its money counts for, and a debt carried in
  grams. Sealed at the tenant's figure instead, a fiş's profit was the margin plus the gap between two
  rates, and the label the till printed could sit under the floor the server enforced.
- **It counts what the tenant holds.** The drawer's has value (Kasa), Mağaza Mevcudu and a transfer's has are
  measured at it (`Valuer.HoldingsBoardAsync`): 100.000 ₺ in the drawer is one has figure, not a patchwork
  of whatever rate each fiş happened to be rung at.

**It is for one day.** `TenantFineRate.Day` is the tenant day the figure was set for, and
`TenantRateSheet.FineRatesAsync` reads only today's rows (`TimeProviderExtensions.GetTenantToday` — Turkey's
clock, not UTC, so the day turns at midnight at the counter). Yesterday's row is read as no row: the pair
measures has at the feed until the owner sets the new day's figure. No sweep deletes it, and every save
that writes a figure stamps today, so re-entering yesterday's number is still today's figure. Without the
rule a forgotten figure counted today's has at yesterday's price — an 11.050 ₺ sale booked as 1,842 g
where today's rate says 1,625 — with nothing on the counter saying so. Migration `ShopFineRateDay` dated
every existing row on the day it was last set, which retired them all at once.

`GramPrice` arriving as `null` deletes the row — an absent row already means "the feed".

**Where it sits among the sources.** `PureGoldRateSource` names three. On a fiş only `Feed` and `Entered`
ever appear; `Tenant` outranks both for the has value of holdings, and nowhere else:

| Source | Who | When it wins |
| --- | --- | --- |
| `Tenant` | the owner, on Değerleme Ayarları | on the day it was set for |
| `Feed` | the provider | whenever no figure for today covers the pair |
| `Entered` | whoever is at the counter, on one fiş | in the feed's silence, and nowhere else |

A seller typing a rate is working around an outage; letting that overwrite a live quote would put the
document's profit in the hands of whoever happened to be at the till. An owner setting the day's has
fiyatı is declaring policy, exactly as they declare a çarpan.

**Composed in one place.** `FineGramRates` answers what the market said, or what the counter typed in its
silence, and knows nothing of the tenant's row; `Valuer` lays the tenant's board over it for holdings
(`HoldingsBoardAsync`), where the tenant's çarpanları are already composed, and leaves it off for a
document (`DocumentBoardAsync`).

**Both registers, through one door.** `IExchangeRateService.GetMetalGramRateAsync` answers for has altın
and has gümüş alike, so `FineGramRates` covers both, and a tenant that sets its own figures can still value
its drawer during a feed outage. A fiş cannot lean on that figure: in the feed's silence a gold fiş takes
the rate the counter types, and a silver fiş reports no profit.

**What the settings screen shows beside it:** the date it was set; the market's own newest figure,
however old (`GetLastKnownMetalGramRateAsync`), with the feed symbol it was read from and a note when it
has stopped moving; and the drift as a percentage once it passes `DEVIATION_WARNING_PERCENT`.
`PureGoldRateBounds.IsPlausible` refuses a slipped digit on save, measured against that same last known
figure.

**Gold's default is the hallmark (2026-09, the owner's decision).** A karat with no row buys, sells and
counts at its stamp — 0,995 for 24K — which is the "nothing set, no margin" rule, even though it sells
gram altın under the market's own bar ask. A tenant that sells gram altın sets the 24K satış milyemi.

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

public static ValuationResult Metal(decimal grams, decimal payableFineness, decimal gramRate, decimal pureGoldGrams);
public static ValuationResult Coin(decimal pureGoldGramsPerCoin, decimal payablePureGoldGramsPerCoin,
                                    decimal count, decimal gramRate);
public static ValuationResult Cash(decimal amount, decimal rate);
```

`UnitPrice` is nullable and not zero-as-sentinel **on purpose**. It used to be zero, which the POS
pre-filled straight into the price field: a seller who did not look could hand over a çeyrek for
nothing, and every figure downstream added up. Nullable makes the compiler ask each caller.

`Coin` is exactly the shape of `Metal`: one figure prices the line, a different one books the metal,
so the tenant's margin never becomes gold in a drawer and the drawer never quietly pays for the margin.

### `IValuationService` — the adapter

`Application/Common/Interfaces/Services/IValuationService.cs`, implemented by
`Application/Valuables/Common/ValuationService.cs` (Scoped), beside `Valuer` — it does no I/O of its own.

Resolves the inputs the maths cannot know — the live gram rate, the tenant's gold and silver bar fineness
and coin has multipliers (through `TenantRateSheet`, read once per scope) — and does **no arithmetic of
its own**. That is what keeps the maths pinned by tests needing neither a database nor a rate feed.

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
| Cash in USD/EUR, quoted in TRY | the side's kur: feed bid − alış farkı, or ask + satış farkı (`CashPayableRate`); unquoted when the pair is missing or the margin eats the bid |
| Cash in USD/EUR, quoted in another currency | converted at the ask via `GetConversionRatesAsync` |
| **Cash in GBP** | **success, `RateUsed = null`, price empty** — operator types it |
| Gold, a silver bar or a coin, the relevant gram rate unavailable | **success, unquoted** — the fine gold is still booked; the seller types a price |

**A missing rate is never a hard failure here.** It was, once — the counter could not take scrap at
all during a feed outage, with a customer standing there and a scale that still read a weight. Every
quotable line now degrades the same way sterling always did: empty price, seller fills it in, sale
carries on. `ExchangeRateErrors.GoldRateUnavailable`/`SilverRateUnavailable` (503) still exist, but for
a different door — sealing a fiş's own rate at completion, and sorting the product list by price; see
`CompleteSaleDocumentCommand` and PRICING-MODES.md.

> **`TenantGoldRates`, `TenantSilverBarRates`, `TenantCoinRates` and `TenantCurrencyRates` are read through `TenantRateSheet`,
> never straight off the context.** The global tenant filter is `CurrentTenantId == null || TenantId ==
> CurrentTenantId`, and that null arm is a SuperAdmin bypass returning *every* tenant's rows — keyed by hallmark, coin or currency,
> two configured tenants make `ToDictionaryAsync` throw and one makes a document quietly measure its
> metal against a stranger's milyem. The sheet writes the predicate out (the documented exception to
> "never hand-write `WHERE TenantId = X`") and hands a request with no tenant **no rows**, which falls
> back to the hallmark and the catalog. Every reader goes through it: the board, this service and both
> settings screens. The two `Save…` commands need tracked rows, so they repeat the predicate and refuse
> a request with no tenant outright.

### Where the rates come from in development

The provider API does not exist yet, so `ExchangeRates` is filled two ways, and both write the same
captured payload: `tools/demo-data/run-seed-exchange-rates.ps1` for a freshly built database, and
`ExchangeRate:UseDevFeed` (Development only) for a tick that keeps them fresh while the app runs. A
freshly seeded test database has no gold or coin rates at all — every purity and coin then falls back
to the hallmark and the catalog figure, which is the honest starting point. `run-seed-valuation-rates.ps1`
seeds the gold milyem rows (alış/satış/has, one per karat); a manual script (`05-has-7000.sql`) is
what pins HAS to a round 7.000 and sets a 14K gold and çeyrek sheet together, for checking a
profit figure by hand. `run-reset-trading-history.ps1` clears a tenant's fişler, vault transactions and
movements, and cari ledger, back to nothing — see `tools/demo-data/README.md`.

The opposite lever is `ExchangeRate:SimulateOutage` (Development only, switched on per process with the
environment variable `ExchangeRate__SimulateOutage=true`): the rate service then answers as though the
feed had gone silent while the table goes on being written, which is how the counter's outage flow is
rehearsed — see `Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md` § Rehearsing an outage.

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

The sale from the customer call, priced end to end. Has altın at **4,000 TL/g**; the tenant's gold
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
also not the market's own quote, which this model no longer reads at all — it is the tenant's own
buying multiplier, times today's has rate.

### 28.25 g of 22K gold

```
unit price       = 0.890 × 4,000       = 3,560.00 TL/g      ← payable fineness
amount           = 3,560.00 × 28.25    = 100,570.00 TL
pure gold booked = 28.25 × 0.916       = 25.877 g            ← nominal fineness
```

Had the tenant paid the 916‰ hallmark it would have handed over 103,508.00 TL for the same
25.877 g — **2,938.00 TL more**. That difference is the tenant's margin, and it exists only because
`Amount` and `PureGoldGrams` follow different finenesses (invariant 1).

### The document

| Direction | Line | Amount | Fine gold |
| --- | --- | ---: | ---: |
| out | 3-piece set | 100,000.00 | *(from the product)* |
| in | cash TRY | 50,000.00 | — |
| in | card, 3 instalments | 25,000.00 | — |
| in | 2 × çeyrek | 12,680.00 | +3.210000 g |
| in | 28.25 g 22K gold | 100,570.00 | +25.877 g |
| | **collected** | **188,250.00** | **+29.087000 g** |

Collected exceeds the sale, so the tenant owes **88,250.00 TL** back — settled in cash from the drawer,
or left as a credit on the customer's current account. Which of those it is belongs to the sale
document, not here. What the tenant *earned* is a separate figure from any of the above — see
[POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md) § What a fiş earned.

> Amounts above are what this layer returns. Posting them to a drawer and a ledger is
> `VAULT-CASH-SYSTEM.md` and `COUNTERPARTY-CURRENT-ACCOUNT.md`.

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

`KaratFineness.SilverBarKarats` (999) and `GramGoldKarat` (24K, invariant 2) are a second, narrower mirror
with the same failure mode: `shared/valuables/valuable.ts` → `SILVER_BAR_KARATS` and `GRAM_GOLD_KARAT`
restate them for the purity pickers. Falling out of step is silent: a karat missing from the picker just
never gets offered. Only the silver set is pinned (below); the 24K constant is not.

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
source — site 5's coefficients, and `valuable.ts`'s `SILVER_BAR_KARATS` against the domain set it
restates. The client's list is matched on the **wire** spelling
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
| `ValuationRatesTests` | hallmark and catalog fallback; side selection; a silver bar row read the way a gold one is |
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
