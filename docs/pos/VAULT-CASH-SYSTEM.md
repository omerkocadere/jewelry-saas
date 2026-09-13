# Vault & Cash System

**Last Updated**: September 11, 2026

The places a shop keeps value — the drawers a person opens, and the accounts a card settles into —
and the immutable history that explains what is in them.

> For `ValuableRef`, the coin catalog and the fineness arithmetic, see
> [VALUABLES-AND-VALUATION.md](VALUABLES-AND-VALUATION.md).

---

## Table of Contents

1. [How the parts fit](#how-the-parts-fit)
2. [Authorization is a row, not a claim](#authorization-is-a-row-not-a-claim)
3. [The drawer's invariant](#the-drawers-invariant)
4. [The Ledger](#the-ledger)
5. [What the drawers cost](#what-the-drawers-cost)
6. [What totals and what does not](#what-totals-and-what-does-not)
7. [The running balance on the history](#the-running-balance-on-the-history)
8. [Physical stock and cost are two screens](#physical-stock-and-cost-are-two-screens)
9. [Moving value between drawers](#moving-value-between-drawers)
10. [Counting a drawer](#counting-a-drawer)
11. [Worked Example](#worked-example)
12. [Things that will bite](#things-that-will-bite)
13. [Where things live](#where-things-live)

---

## How the parts fit

A shop runs several drawers inside one store — the sales call describes seven, each with a till two or
three sellers share. A drawer holds cash, minted coins, scrap and bullion: things that are counted,
weighed or tallied, and that have no barcode.

**Barcoded stock is not in a drawer.** A `Product` belongs to its `Store` and moves by
`TransferRequest`. That split is what lets vaults exist at all without disturbing the transfer and
inventory flows.

**A bank account is a `Vault` of kind `Bank`, and that is not a stretch of the abstraction.**
`VaultAssetPosition` is keyed by tenant and valuable with **no vault in its key** — quantity lives in
a place, cost belongs to the shop — so a lira at Garanti and a lira in the çekmece were always the
same `CASH:TRY` sharing one carrying cost. What was missing was the movement: card and havale money
reached no ledger at all, so a shop taking half its turnover on card priced every payout against the
average of the till alone. Bringing it in needed no new arithmetic; the seal, the never-negative
balance, transfers and counts all applied unchanged.

Two things differ and `Vault` enforces both itself: a drawer stands in a store and an account stands
in none (`StoreId` is nullable, and the null is what keeps an account out of the same-store transfer
rule — a havale is not a journey somebody makes), and an account is denominated and holds only that
money (`Vault.Holds`). Both are set through `Vault.OpenDrawer` / `Vault.OpenBankAccount`; the fields
have no public setters, because three writers set them and the fourth would be the one that forgot.

**Every read that returns a _set_ of vaults says which kinds it serves.** `.Drawers()`,
`.BankAccounts()` or `.OfAnyKind()` (`Application/Vaults/Common/VaultKinds.cs`); the third filters
nothing and exists to be written, so "I meant both" is a sentence somebody typed rather than what
happens when they type nothing. The split used to be remembered at each call site and was forgotten at
three, none of which failed loudly — a drawer-management screen listing accounts, a picker whose own
docblock said "every open drawer", a rule applied in the browser. `VaultKindSeamTests` holds the rule
now; naming one vault by id is exempt, and so is adding one.

The counter keeps the two words apart even though the model keeps one entity: **kasa** means çekmece
everywhere in the UI, and the bank has its own menu group and its own `/bank` routes.

**A drawer and a current account are both "accounts", and forcing them into one abstraction leaks.**
A `VaultBalance` is a physical count — you can open the drawer and check it. A
`CurrentAccountBalance` is a settlement figure that exists only by agreement. The rules below are the
ones that differ.

**A balance is a running total, not a sum over movements.** A drawer open a year has thousands, and
this is read on every counter screen. `RowVersion` on `VaultBalance` is what makes that safe: two
sellers taking from the same drawer would otherwise both read "5 çeyrek", both write "4", and lose a
sale.

**One movement and the balance it moved are written in one `SaveChanges`.** They are the same fact,
and a balance surviving without the movement that explains it is what the ledger promises cannot
happen.

Every writer into this ledger is now built — manual movements, the sale document
([POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md)), transfers and counts. Each added handlers against the
types `VaultMovementType` and `VaultSourceKind` already named; none reshaped the ledger.

---

## Authorization is a row, not a claim

**This is the single most dangerous thing in the module.**

A user belongs to one store at most and the `store_id` claim carries that single value. But two or
three sellers share one drawer and one seller works several — the relationship is many-to-many, so it
**cannot ride in the token**, and no route guard or endpoint policy can answer it. Only `VaultUser`
can, and only if a handler asks.

The failure is silent: a handler that forgets gives every seller in the tenant the run of every
drawer, and the response looks exactly like a correct one. The tenant filter does not narrow to a
store and narrows to a drawer even less.

`VaultAccess` is the **single writer** for that rule — `Accessible()` narrows a query, and
`FindWritableAsync` loads a drawer for writing or says why not. An admin reaches every drawer in the
tenant: they are who assigns the rest, and a manager locked out of a drawer cannot fix a miscount in
it.

The three refusals are deliberately distinct, and the middle one is the reason: not in the tenant is
404; **in the tenant but not assigned is 403**, because the drawer is a real thing the staff name out
loud and "no such vault" sends a seller looking for a bug instead of to their manager; closed is 409.

`VaultAssignment.ApplyAsync` is the single writer for the other side of the same rule. It matches
`TenantId` by hand — `ApplicationUser` is Identity's table and carries **no** global tenant filter, so
without that check a well-formed id from another shop is accepted and that user gets a drawer they can
read, write and empty. `null` means "leave assignments alone"; an empty list means "remove them all".

---

## The drawer's invariant

**A drawer cannot hold less than nothing.** That is what a current account does not have — a customer
may owe the shop or the shop the customer, but a çeyrek that is not there cannot be handed over, and a
balance that says otherwise is one the morning count contradicts with no way to explain the
difference.

`VaultBalance.TryApply` enforces it, and **splits its two guards by who made the mistake**:

- Not enough in the drawer returns `false` — an ordinary counter condition the person standing there
  can fix. The handler turns it into `VaultErrors.InsufficientQuantity` (409). The balance is left
  untouched; a refusal must not half-apply.
- A movement addressed to another drawer or another valuable **throws**. Both are programmer errors
  that would corrupt a balance silently, and swallowing them as a refusal would hide a bug behind a
  message about stock.

Zero is allowed. An empty drawer is an ordinary drawer.

---

## The Ledger

**Positive means the drawer holds more.** One convention everywhere, and direction is a property of
the movement type rather than of the caller — a flipped sign does not fail, it produces a drawer
balance that is a perfectly valid number and wrong.

`VaultMovementTypeExtensions.NaturalSign()` fixes the direction of every type except
`CountAdjustment`, which returns `null` and makes the caller say: one direction writes off metal that
is physically there, the other invents metal that is not.

`IsRecordableByHand()` refuses everything a document produces. A tender typed straight onto a drawer
would be value with nothing behind it and nothing to reverse when the document is cancelled. The
counter's dialog does not offer those types and the handler rejects them anyway.

A document supplies **two** movement types, not one: whatever the customer handed over is a
`SaleTender` and whatever left the drawer is a `SaleItemOut`. That covers a purchase too — the shop
buying scrap is scrap in and cash out — which is why there is no separate purchase type to keep in
step.

Movements are never edited or deleted; a mistake is corrected by recording the opposite movement.
`ActorFullName` is snapshotted, never joined: the history has to keep reading after the seller leaves
and their user row is soft-deleted.

A `DbUpdateConcurrencyException` becomes 409 `Vault.Conflict.BalanceChanged`: **retry, do not merge** —
the quantity the caller read is stale, and merging would invent metal.

---

## Every movement is stamped in has

`VaultMovement` seals the has gram rate and two figures derived from it, at write time, because a rate
cannot be recovered afterwards — the same reason `SaleDocument.CurrentAccountRate` exists.

**The two figures differ, and confusing them is the trap.** `PureGoldValue` is what was **paid**, and
never the fine gold the metal carries — that is `PureMetal`'s answer, which `VaultHoldings` totals.
`CostBasisPureGold` is what a position measures against: the shop's **own** valuation rather than the
money that changed hands, because scrap taken under its milyem has already booked that discount as
tender profit on the fiş, and carrying the paid figure would earn it a second time when the metal
leaves. It is meaningful only on the way in — nothing acquires a cost by leaving.

**`VaultPosting` applies the seal, and asks whether the vault may hold the valuable at all**
(`Vault.Holds`) — which is why it is an injected service rather than a static helper: it is the
drawer's single writer, so a new posting path inherits both without anyone deciding to. Asked at the
callers instead, the kind rule was written at two of the six. Callers name which of three seals they
mean with `MovementBasis`; a bare nullable rate could not tell "look one up" from "the original had
none", and the second silently became the first.

**A reversal carries the original's seal, its absence included.** Today's rate would book an exchange
gain on a transaction that, once cancelled, never took a position.

Null when the movement has no `Amount` or no `ValuationCurrency`, and for any currency the feed carries
no pair for — **on the way out only. Sterling therefore cannot arrive at all**, and is refused by the
validator (`VaultErrors.CurrencyNotPriceable`) against the field the counter picked it in, rather than
by the drawer as a 409 with nothing on screen to fix. **Nothing enters a drawer uncosted:** an arrival
that cannot be sealed fails the command (`VaultErrors.ArrivalNotCosted`) rather than being written,
because one such row makes `CarryingUnitCost` refuse for that valuable for good and nothing rewrites a
sealed movement afterwards. A transfer is exempt because the replay skips it, and a carried seal is
exempt because otherwise a fiş written before this rule could never be cancelled.

**A count is exempt too, and it is the one exemption that admits an uncosted arrival.** A surplus
enters at the average the drawer already holds, so a shop holding none of that valuable has no average
to enter it at. Demanding a figure refused the whole sheet over a line nothing could cost — a 409
naming nothing on it — and the documented cure was unreachable in both directions:
`ResetVaultCostBasis` will not name a cost for something the drawers do not hold, which is precisely
the state the refused count was there to end. Entering it at zero is the door this whole model exists
to close, since found metal would then book as pure profit the moment it left. So the count is written,
the valuable is marked unsealed, the position screen says so, and an anchor is now reachable because
the drawer holds something to cost.

**All three copies of the transfer exemption are keyed on `SourceKind`, and they have to be the same
spelling** — the guard above, `VaultPositionMath.Apply`'s skip, and `VaultMovementConfiguration`'s
check constraint. (The count's exemption is a separate thing and narrower: it is written on the
movement type, and only on `CostedWhenArriving`. A count still carries a value — `Adjust` writes a
zero, because it sold to nobody — so `ValuedWhenPriced` asks nothing of it.)
A transfer has three legs and only two are called `TransferIn`/`TransferOut`: a refused or cancelled
one returns to the source as a `Reversal` — crediting the source with *receiving* value it had itself
sent would double the day's incoming metal — and that leg carries no `Amount`. Exempting by movement
type therefore missed it, and a transfer containing a coin or scrap could not be cancelled at all:
`ArrivalNotCosted`, on the cancel button, with nothing on screen to fix. Cash escaped only by accident,
through the self-pricing in `VaultMovement.Create`. What makes a transfer neutral is that it is a
transfer.

**One reader decides what rate a write is sealed at** — `PureGoldRates`, scoped to the request, so a
fiş and the drawer movements it writes cannot carry different figures. The feed outranks everything
while it can answer inside its freshness window; a rate a person typed is used only in its silence and
is stamped `PureGoldRateSource.Entered`, because a hand-entered figure that reads like the feed's is a
profit column nobody can audit. **A rate outside the window may be shown and never priced:**
`GetLastKnownMetalGramRateAsync` exists for the screen to offer a suggestion with its age, and no write
path may read it.

**A typed rate is bounded, because nothing downstream can check it.** `TypedPureGoldRateRule` applies
one rule at all three doors that accept one — the fiş, a hand-posted movement, a cari entry — and
`PureGoldRateBounds` is the band: above zero, under `ValidationLimits.MaxTypedAmount`, and within a
factor of four of the last known rate for that currency. Deliberately absurd rather than tight: a real
rate can move and the counter is who judges a surprising figure, so what is refused is only what no
rate could be. `1` typed for `7.000` on a ₺60.000 fiş settled in has posted a sixty-thousand-gram debt
to a cari, and every figure downstream added up. The validator measures against the same last-known
number the counter is shown under the field, so the client's ±10% notice and this refusal cannot
disagree about what "far" means.

---

## What the drawers cost

`VaultAssetPosition` holds what each valuable is held at, per tenant, on a weighted average.
`VaultPosting` advances it as it writes each movement — the drawer's cost has a live row the way its
quantity always did — and `VaultPositionMath.Replay` is the fold of the same `Apply` step, used to
rebuild or verify a row rather than to answer a read. `VaultCostBasis` is the separate thing: what a
human declared, append-only.

It is a running total like the quantity beside it, so it carries a `RowVersion` for the same reason
`VaultBalance` does — and needs it more. A drawer that loses a race reports a quantity a jeweler can
walk over and count; a cost that loses one is wrong in grams nobody can weigh, and every payout
measured against it books the wrong kâr until somebody replays the ledger. The cost reset is the
writer that makes this concrete: it declares a basis from a snapshot it read a moment earlier, and a
fiş completing in between would be overwritten by it. Like every other writer here it answers with
409 `Vault.Conflict.BalanceChanged` rather than merging.

Six rules decide every figure:

- **Per tenant, never per drawer.** Carrying metal from the depo to the çekmece is not trade, so
  `TransferIn`/`TransferOut` leave the replay and the basis is held across every drawer. Per drawer,
  the receiving side "buys" at today's rate while the sending side "sells". Quantity lives in a drawer;
  cost belongs to the shop.
- **A reversal puts back exactly what was relieved**, carried on its seal. An outgoing movement records
  what the average gave up (`CostBasisPureGold`) and what it therefore earned; the reversal restores
  both, negated. Without that record a cancellation balanced the drawer while the average drifted, once
  per voided fiş — which is why cancelled documents used to be dropped from the replay whole.
- **Only an arrival can leave a position incomplete.** Metal going out is relieved at an average
  already in has, so a payout written during a feed outage still knows what it took — only its own
  profit goes unanswered. Counting it as unsealed instead left every later sale of that valuable
  uncosted over a figure the drawer had all along.
- **The first anchor books nothing.** Declaring what the shop already holds is an opening balance;
  every later one books the difference as realised, signed. Absorbing it instead would let a good month
  be erased by typing a bigger number, and nothing downstream would disagree.
- **A count is not a trade.** It changes how many there are, never what one cost, so a surplus enters
  at the drawer's own average and a shortage leaves at it — neither needs a rate, both halves being in
  has already. A surplus entering at nothing would book found metal as profit and let a shop
  manufacture a good month by recording badly; a shortage fetches nothing, so it books the loss. Where
  the average is itself unknown the surplus is **refused** rather than entered uncosted, and the only
  cure is `ResetVaultCostBasis` — a jeweler telling the drawer what it holds.
- **Metal in transit still counts as held, and the writer asks it as well as the screen.** A pending
  transfer is in no drawer's contents by design, but the shop owns it; leaving it out contradicts the
  first rule, and because the replay skips both transfer legs the position disagrees with the drawers
  for as long as somebody is walking between two counters. The screen reports that as unreconciled;
  the writer refuses outright — no fiş line of that valuable books profit, and a count surplus cannot
  be closed. `VaultLedgerReads.HeldAsync` is the one read both go through.

An anchor is append-only — superseding one is how a period closes, and the history is the only thing
that explains where a period's profit went. **Declaring one moves the live position to it**, unsealed
count included — the repair the position screen offers a jeweler looking at a dash. The position is
reconciled against the drawers' own balances and reports the disagreement rather than a figure nobody
can check; `VaultPositionSeeder` is for a tenant that has no rows at all, not the route by which a
declaration takes effect.

**What the shop earned is not on the position.** A movement carries its own
`RealizedProfitPureGold` — what the drawer gave up less what it got, read in the direction of travel —
so a gain can be summed in SQL, attributed to a fiş, and read on the row a jeweler is looking at. An
accumulator on the position would be a second answer to a question the ledger already answers, and the
screen showing it was the second "kâr" a jeweler could not reconcile with the day's.

---

## What totals and what does not

`VaultHoldings.Of` is the one place a drawer is reduced to figures, and what it refuses to add is the
point:

- **Fine gold totals across rows.** Çeyrek, hurda and külçe are only comparable once each is has, and
  that total is the headline a jeweler reads first.
- **Cash never joins the metal total, and never sums across currencies.** Lira and grams share no
  scale, and neither do lira and dollars; a total over either pair is a number in no unit at all — and
  one that looks entirely plausible on a phone.
- **A coin missing from the catalog contributes nothing** rather than being valued at a guessed
  weight. A wrong number under the headline figure is worse than a missing one.

**Fine grams are recomputed on every read, never stored per movement.** A stored copy would be a
second answer to the same question, free to drift; recomputing means a corrected coin weight fixes
every drawer at once instead of only the rows written after it. The **price** is the opposite — it was
negotiated, nothing can re-derive it, so `UnitPrice` / `Amount` / `ValuationCurrency` are snapshotted
on the movement.

---

## The running balance on the history

`VaultMovementDto.BalanceAfter` answers "why does this drawer hold what it holds" — the arithmetic is
`RunningBalance`, and four rules govern when it may be shown at all.

**Counted back from the drawer, never replayed forward.** `VaultPosting` is the only writer that moves
a balance, so for one drawer and one valuable `VaultBalance.Quantity` *is* the sum of every movement. A
forward replay agrees whenever nothing is wrong and produces a plausible different number when
something is — and the screen would be showing the replay. (`VaultPositionRowDto.ReconcilesWithLedger`
exists because the *tenant-wide* replay can legitimately disagree; a single-drawer count-back cannot.)

**"Newer" is absolute, and spelled as the full sort order** — `OccurredAt > x || (OccurredAt == x &&
Id > y)`. Two movements on a multi-line fiş share a second, and comparing the timestamp alone drops
one. Absolute rather than page-relative is what keeps the column exact on page nine and under a date
range alike: the rows a March filter hides still moved the drawer.

**Null unless the query names exactly one valuable, and the server decides that.** Down a mixed list
the column reads ₺32.000, then 5 adet, then 9,99 gr — three units that look like a series and are not.
A screen must not be able to ask for a figure that would be meaningless.

**Null under a movement-type filter.** A type filter punches holes in the order and the rows it hides
moved the drawer all the same. A date range does not: it is contiguous in the sort order.

**Nothing rounds.** Quantities are `(18,2)` on both tables and decimal subtraction is exact; the
module's three-decimal `Round` is for computed fine-metal grams, and a jeweler checking this column
against the till is counting kuruş.

> **The picker's options come from `VaultBalances`, not a DISTINCT over the movements.** `VaultPosting`
> opens a balance row for any valuable it has never seen, and a row that reaches zero is kept — so that
> table already *is* every valuable the drawer has ever held, at one index seek. `VaultSummaryDto`
> cannot serve it: that shape drops cash and drops zero rows, and a valuable that emptied is usually
> the one somebody is hunting.

---

## Physical stock and cost are two screens

`GET /api/Assets` answers "mağazada toplam kaç gram altınım var" — the drawers **and** the shelves,
which nothing added together before. `GET /api/Vaults/position` answers what it cost. They are
separate for three reasons, and merging them re-creates all three:

- **Scope.** `VaultCostBasis` is per tenant by design (see *What the drawers cost*), so cost cannot be
  narrowed to a branch. Physical stock can, and is.
- **Visibility.** Physical stock is what a seller already sees drawer by drawer and product by product;
  a cost basis is the shop's margin from the other end, and stays behind `adminGuard`.
- **Arithmetic.** A product's cost in has carries its işçilik and the metal inside it does not — the
  reference ring cost 5,131 has and holds 4,626. On one screen the two invite a subtraction that prints
  a permanent loss equal to the shop's own labour, on every piece it has ever made.

**The physical total may only be added to a metal-only fold** — `VaultHoldings.OfAssets`, where cash
contributes zero by construction. `VaultPositionTotalsDto.MarketPureGold` converts cash at today's gold
price, so adding shelf metal to *that* yields a figure that is part gold and part money under a heading
reading "elimdeki altın".

**A pending transfer is in the totals and on its own rows.** The shop owns it; no drawer holds it.
Folded into the matching drawer row the screen would print 25 gr where the çekmece card prints 20, and
neither figure would be wrong.

---

## Moving value between drawers

**The value leaves the source drawer when the transfer is created, not when it is accepted.** A
jeweler who has taken two çeyrek out of the safe and walked them to the front counter no longer has
them in the safe. So `Pending` *is* in transit — the value is in neither drawer, and neither drawer's
count should find it. That is the whole reason `VaultTransfer` exists rather than a movement pair, and
it is what every screen, handler and status label has to keep saying.

**How much approval a handover needs is a tenant setting**, `TenantSettings.VaultTransferApprovalMode`
— a statement about how much the shop's staff are trusted, not a choice the person starting a transfer
makes. Two of the three modes land the value at once and differ only in who may start one; only
`RequireApproval` leaves it in transit, and only its transfers can be refused.

**Both drawers must be in the same store — and only when both are drawers.** Value crossing between
branches is a physical journey somebody makes, and settling it as a drawer transfer would move metal
between towns with one tap and no record of the trip. Neither half of that applies to a bank account:
it stands in no branch and money reaches it by wire, so drawer↔bank and bank↔bank are allowed. The
check is written as a kind test rather than left to the null comparison, or two accounts would pass
by accident and read as a rule somebody had thought about. Neither end may be handed something it
cannot hold.

The reviewer is whoever works the **target** drawer, and never the person who started it — that is
what the strict mode is for. Admins are exempt; they are who the rule is enforced on behalf of.

---

## Counting a drawer

**The morning check and the evening close are the same operation.** Opening the day is a count whose
expected figures happen to be yesterday's closing ones. Two entities for it would be two code paths
for one act, one of which would eventually get the sign wrong.

**An uncounted line is not a line counted as zero.** A drawer carries a dozen asset rows and a seller
counts the ones that matter; reading the rest as zero writes off the whole drawer on the strength of
what nobody looked at. `VaultCountLine.CountedQuantity` is null for "nobody looked" and `0` for "the
seller looked and it was empty", the close acts on only the second, and the screen says so in words
because the two are one keystroke apart.

**The close settles against the live balance, never against the sheet's frozen expectation.** A sale
can complete while a sheet is open; adjusting by the difference the sheet showed would undo that sale
and leave the drawer holding what it held before the customer walked in. The point of a count is to
leave the drawer holding what was physically counted, and only the live figure gets there — which is
also why `AppliedDifference` is recorded rather than recomputed from `ExpectedQuantity`.

**Closing writes `CountAdjustment` movements and never sets a balance directly.** A count is the
operation most tempted to, and a quantity that changed with no movement explaining it is exactly what
the ledger promises cannot happen.

**A surplus enters at the average, and says so when there is none.** A count changes how many there
are, never what one cost, so the average does not move. Where the shop holds none of that valuable
there is no average: the movement carries no cost, the position counts it as an unsealed arrival, and
the figures for that valuable are withheld until somebody declares one. The sheet still closes — see
*Nothing enters a drawer uncosted* above for why refusing it had no cure behind it.

---

## Worked Example

Two drawers and a count, run against live balances.

**A transfer, while it is still pending.** The safe holds 38,25 g of 22K scrap; 10 g are sent to the
counter drawer, which is empty.

| | Safe | Counter | In transit |
| --- | --- | --- | --- |
| Before | 38,25 g | — | — |
| Transfer created | **28,25 g** | — | 10 g |
| Target accepts | 28,25 g | **10 g** | — |

The value leaves the source when the transfer is *created*, not when it is accepted — the jeweler who
carried it to the counter no longer has it in the safe. `Pending` is that in-transit state, and it is
the whole reason the entity exists rather than a movement pair.

A refusal returns the 10 g as a `Reversal`, never a `TransferIn`. Crediting the safe with *receiving*
value it had itself sent would inflate the day's incoming metal by twice the transfer.

**A count that corrects one row and leaves the rest alone.** The sheet is opened on a drawer holding
62.400 TL and 68,25 g of scrap. The counter weighs the scrap at 68,00 g and does not count the cash.

| Row | Sheet | Live at close | Written |
| --- | --- | --- | --- |
| 22K scrap | 68,00 g counted | 68,25 g | `CountAdjustment` **−0,25 g** |
| Cash TRY | not counted | 62.400,00 | *nothing* |

Two rules are doing the work. An uncounted row is `null`, never zero — treating it as zero would empty
the drawer of every valuable nobody got to. And the difference is taken against the balance **at close
time**, not against the figure the sheet snapshotted: a sale can settle while the sheet is open, and
adjusting by the older difference would undo that sale.

---

## Things that will bite

- **EF adds `WHERE <col> IS NOT NULL` to a unique index over nullable columns**, and every
  `VaultBalance` row leaves at least two of its three discriminators null — cash sets only `Currency`,
  scrap only `Purity`, a coin only `GoldCoinId`. The generated filter therefore matches **no rows**
  and the index constrains nothing. `HasFilter(null)` restores SQL Server's own rule, which treats
  NULLs as equal. Any future entity holding a `ValuableRef` needs the same.
- **Joining `Users` carries Identity's soft-delete filter**, so a departed colleague's assignment
  disappears from the result rather than showing as a leaver — a drawer that reads unstaffed with a row
  nobody can see to clear. `UserNameExtensions.ResolveAsync` is the one place `WithDeleted()` is
  allowed and exists for exactly this.
- **`VaultMovement` → `Vault` is `Restrict`, `VaultBalance` → `Vault` is `Cascade`.** A drawer is
  closed (`IsActive = false`), never deleted out from under the movements that explain where its
  contents went; balances are derived from those movements and may go with it.
- **A non-nullable value type on an `[AsParameters]` query record is required by minimal-API
  binding** — the request is rejected with 400 before any property initialiser runs. Make such a filter
  nullable and default it in the handler.
- **`AssetKey` cannot be computed in SQL.** It is a switch over four columns, translatable only as a
  CASE chain nobody would keep in step with `ValuableRef`. Movement lists fill it after
  materialisation, from the one implementation.
- **Returning a refused transfer as a `TransferIn` instead of a `Reversal`.** It balances, and it
  credits the source drawer with receiving value it never sent anywhere — inflating the day's incoming
  metal by the whole transfer. Same reasoning as a cancelled fiş; `VaultTransferPosting` is the one
  place all three legs are built.
- **One open count per drawer is a filtered unique index, not a handler check.** Two sheets open at
  once are two people counting a moving target, and whichever closes second writes adjustments against
  a balance the first already corrected. The handler checks too, but only so the caller reads a
  sentence instead of a constraint violation — it loses the race, and losing it is fine.
- **`ngModel` inside a `<form>` without `name` or `standalone` throws NG01352 and silently never writes
  back.** The control paints the figure the user typed while the model stays empty, so the button that
  reads it appears to do nothing. Any add-a-line control that is not a field of the surrounding form
  needs `[ngModelOptions]="{ standalone: true }"`.
- **Drawer figures are not cached** — every one changes with each collection, sale and transfer, and
  one thirty seconds stale is one a seller will act on. The two exceptions are the coin catalog
  (`CacheTags.GoldCoins`) and the position report (`CacheTags.VaultPosition`), which answers a cost
  question rather than a counter one and is read by an owner. **Every command that
  writes a movement must invalidate that tag** — sales, cancellations, transfers, counts, collections
  and hand-typed movements all do, and one that forgets shows a stale position with nothing on screen
  to suggest it.

---

## Where things live

| Concern | Where |
| --- | --- |
| Entities, sign convention, the negative guard, drawer totals | `Domain/Vaults/` |
| The authorization rule, handlers, DTOs | `Application/Vaults/` (`Common/VaultAccess.cs` first) |
| Transfer handlers and the three posting legs | `Application/VaultTransfers/` |
| Count handlers | `Application/VaultCounts/` |
| Routes and policies | `Api/Endpoints/Vaults.cs`, `VaultTransfers.cs`, `VaultCounts.cs` |
| Screens | `angular/src/app/features/vaults/` |
| A drawer's contents, rendered the same on "Kasam" and at the counter | `shared/valuables/vault-contents/` |
| Tests | `Tests/Vaults/` |

The endpoint policies decide only which **kind** of operation a role may attempt; which drawer it
reaches is `VaultAccess`, in the handler. Opening, closing and staffing a drawer is `TenantAdmin`;
reading one and recording movements against it is open to any tenant role, because the seller at the
counter is usually `StoreStaff` and a flow the person doing the job cannot complete is a broken flow.
Who may *start* a transfer is not a policy either: it is the tenant's approval mode, and a policy
compiled into the route would apply the strictest shop's rule to every shop.

**The drawer screen renders the same cards at every width.** Not a mobile fallback: a drawer's
contents are a handful of unlike rows — pieces, grams, lira — and a table of them needs a column per
unit with one number in each. Directions print as a signed quantity rather than a word, because the
movement type already names the direction for every type but a count adjustment, and colour alone
never carries meaning.
