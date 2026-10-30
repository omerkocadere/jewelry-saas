# Vault & Cash System

**Last Updated**: September 26, 2026

The places a tenant keeps value — the drawers a person opens, and the accounts a card settles into —
and the immutable history that explains what is in them.

> For `ValuableRef`, the coin catalog and the fineness arithmetic, see
> [VALUABLES-AND-VALUATION.md](VALUABLES-AND-VALUATION.md). For what a fiş earned and how it is
> computed, see [POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md) § What a fiş earned. For goods taken in by
> weight and the pieces labelled out of them, see [STOCK-PURCHASES.md](STOCK-PURCHASES.md).

---

## Table of Contents

1. [How the parts fit](#how-the-parts-fit)
2. [Authorization is a row, not a claim](#authorization-is-a-row-not-a-claim)
3. [The drawer's invariant](#the-drawers-invariant)
4. [The Ledger](#the-ledger)
5. [Kasa Hareketleri pages by transaction](#kasa-hareketleri-pages-by-transaction)
6. [What totals and what does not](#what-totals-and-what-does-not)
7. [Moving value between drawers](#moving-value-between-drawers)
8. [Counting a drawer](#counting-a-drawer)
9. [Worked Example](#worked-example)
10. [Things that will bite](#things-that-will-bite)
11. [Deploying this model](#deploying-this-model)
12. [Where things live](#where-things-live)

---

## How the parts fit

A tenant runs several drawers inside one store — the sales call describes seven, each with a till two or
three sellers share. A drawer holds cash, minted coins, gold by weight at any karat, silver bars and
finished jewellery that has not been barcoded yet (etiketsiz mamul): things that are counted, weighed or tallied, and that have no
barcode.

**Barcoded stock is not in a drawer.** A `Product` belongs to its `Store` and moves by
`TransferRequest`. That split is what lets vaults exist at all without disturbing the transfer and
inventory flows.

**A bank account is a `Vault` of kind `Bank`, and that is not a stretch of the abstraction.** A card or
a havale settles into a vault like any drawer's cash: same seal-free ledger, same balance, same
tenant-wide holding. What was missing before this model existed was the movement itself — card and
havale money reached no ledger at all, so a tenant taking half its turnover on card had no screen that
could say what it held there. Bringing it in needed no new machinery: the never-negative balance,
transfers and counts all apply unchanged. Money nothing else brought — the balance an account already
had on day one, a bank charge — is typed in on the account's own ledger like a drawer's entry, as an
amount of its own money (`VaultSummaryDto.Currency` tells the dialog which).

Two things differ and `Vault` enforces both itself: a drawer stands in a store and an account stands
in none (`StoreId` is nullable, and the null is what keeps an account out of the same-store transfer
rule — a havale is not a journey somebody makes), and an account is denominated and holds only that
money (`Vault.Holds`). Both are set through `Vault.OpenDrawer` / `Vault.OpenBankAccount`; the fields
have no public setters, because three writers set them and the fourth would be the one that forgot.

**Every read that returns a _set_ of vaults says which kinds it serves.** `.Drawers()`,
`.BankAccounts()` or `.OfAnyKind()` (`Application/Vaults/Common/VaultKinds.cs`); the third filters
nothing and exists to be written, so "I meant both" is a sentence somebody typed rather than what
happens when they type nothing. `VaultKindSeamTests` holds the rule now; naming one vault by id is
exempt, and so is adding one.

The counter keeps the two words apart even though the model keeps one entity: **kasa** means çekmece
everywhere in the UI, and the bank has its own menu group and its own `/bank` routes.

**Every store has exactly one kasa of its own** (`Vault.IsStoreDefault`). It is opened in the same
save as the store, by both doors that create one (`StoreKasa`), held to one per store by a filtered
unique index, and never moved to another store — renamed or closed like any drawer, but a move is
refused, and it is deleted only with its store, never on its own. Its name is built from the store's at
the moment the kasa is opened; renaming the store later leaves it alone. Everyone standing in the store works it without an assignment (next section), and it is the
drawer the till and the cari dialog start on (`defaultDrawerId`, frontend). That is what lets money
always name a drawer at no cost to the counter. An admin who spans stores has no one kasa, so they
start on the drawer they last picked on that device (`RememberedDrawer`) — and otherwise on nothing,
never on a guess; the memory never outranks a kasa. A store is deleted only with every drawer in it empty and
no transfer into or out of them pending (`Store.Delete.TransferPending` — a pending transfer's value is in
neither drawer), and its drawers are soft-deleted with it — the FK's `Restrict` guards a hard delete, not this one.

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
([POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md)), transfers, counts, the stock purchase and the labelling
of a piece out of a drawer's unbarcoded goods. The last two each added a movement type and a source
kind (`StockPurchase`; `Labelled` / `Product`); the others wrote against types already named, and none
reshaped the ledger.

---

## Authorization is a row, not a claim

**This is the single most dangerous thing in the module.**

A user belongs to one store at most and the `store_id` claim carries that single value. But two or
three sellers share one drawer and one seller works several — the relationship is many-to-many, so it
**cannot ride in the token**, and no route guard or endpoint policy can answer it. `VaultUser` does,
with one exception the store owns: its kasa, which everyone whose `store_id` is that store works.
Both halves are one expression, `Vault.WorkedBy`, composed into SQL by every read that asks — the Kasa
screen, the pickers' `CanWork`, who may receive a transfer, who is notified of one — so none of them
restates the rule and none can forget the kasa.

The failure is silent: a handler that forgets gives every seller in the tenant the run of every
drawer, and the response looks exactly like a correct one. The tenant filter does not narrow to a
store and narrows to a drawer even less.

`VaultAccess` is the **single writer** for that rule — `Accessible()` narrows a query, and
`FindWritableAsync` loads a drawer for writing or says why not. An admin reaches every drawer in the
tenant: they are who assigns the rest, and a manager locked out of a drawer cannot fix a miscount in
it. `FindSettlementTargetAsync` is the one widening: money settling a cari debt may also name **any
open bank account**, the way a card tender names one — nobody is assigned to Garanti, and naming where
a havale landed reveals nothing of what is in it.

The three refusals are deliberately distinct, and the middle one is the reason: not in the tenant is
404; **in the tenant but not assigned is 403**, because the drawer is a real thing the staff name out
loud and "no such vault" sends a seller looking for a bug instead of to their manager; closed is 409.

`VaultAssignment.ApplyAsync` is the single writer for the other side of the same rule. It also matches
`TenantId` by hand: `ApplicationUser` does carry the tenant filter, but that filter turns into a bypass
whenever the session has no tenant, and a user from another tenant handed a drawer can read, write and
empty it. `null` means "leave assignments alone"; an empty list means "remove them all". Only a
**newcomer** is checked: a row already on the drawer is kept as sent, so a leaver the form sends back
stays until someone unticks them instead of refusing every save of that drawer.

---

## The drawer's invariant

**A drawer cannot hold less than nothing.** That is what a current account does not have — a customer
may owe the tenant or the tenant the customer, but a çeyrek that is not there cannot be handed over, and a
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

`VaultMovementTypeExtensions.NaturalSign()` fixes the direction of every type except `Reversal`, which
returns `null` and makes the caller say which way: undoing a tender puts metal back, undoing an item
takes it out, and neither is the safe guess for an undo. `CountAdjustment` used to be the same kind of
gap and is retired now — value 6 is deliberately unused, because a count no longer writes to the
drawer at all (see *Counting a drawer*); the enum keeps the hole so every stored int keeps meaning
what it meant.

`IsRecordableByHand()` refuses everything a document produces. A tender typed straight onto a drawer
would be value with nothing behind it and nothing to reverse when the document is cancelled. The
counter's dialog does not offer those types and the handler rejects them anyway.

A document supplies **two** movement types, not one: whatever the customer handed over is a
`SaleTender` and whatever left the drawer is a `SaleItemOut`. That covers a purchase over the counter
too — the tenant buying scrap is scrap in and cash out — which is why a fiş has no separate purchase type
to keep in step. Goods taken in from a supplier are not a fiş and do have one, `StockPurchase`; a piece
barcoded out of them leaves as `Labelled`.

**A movement carries a quantity and nothing else — no price, no rate, no cost.** What a leg was worth
lives on the fiş that produced it (`SaleDocument.Profits`); every other write into this ledger — a
transfer, a deposit, a cari collection — earns nothing, so a quantity is the whole of what there is to
say. `VaultPosting` (`Application/Vaults/Common/VaultPosting.cs`) is the drawer's single writer and
values nothing: it finds or opens the transaction a movement belongs to, checks the drawer may hold
the valuable (`Vault.Holds`), applies the movement to the balance, and queues both for the same
`SaveChanges`.

Movements are never edited or deleted; a mistake is corrected by recording the opposite movement.
**A hand-typed entry is taken back whole** — "İptal et", or "Düzelt", which records the right entry
and takes the wrong one back in the same save (`RecordVaultMovementCommand.Replaces`); both go through
`HandTypedEntries`. Only a hand-typed entry: anything with a document behind it is undone where it was
made, or the document would outlive its movements. A piece labelled out of a drawer is the one line
with no undo of its own: editing or deleting the product moves nothing, and the weight is put back by a
hand-typed entry. **Its reversal lines carry the entry's own date**,
unlike a cancelled fiş's or a returned transfer's, which are dated at the undo: a sale that was
cancelled happened, a typo did not. **Unless a count has closed at or after the entry's date** — then
it is dated at the undo, after the count: a closed count is a closed period, and an undo slipped in
before it would leave the count's recorded difference reconciling with nothing. A tie counts as closed
over: an undo dated at the undo is right whichever came first. Every posting of several lines —
a correction, a fiş's cancellation — goes through `VaultPosting.ApplyAllAsync`, arrivals before
departures, so it is judged on its net rather than refused halfway.
`ActorFullName` is snapshotted, never joined: the history has to keep reading after the seller leaves
and their user row is soft-deleted.

A `DbUpdateConcurrencyException` becomes 409 `Vault.Conflict.BalanceChanged`: **retry, do not merge** —
the quantity the caller read is stale, and merging would invent metal. `VaultPosting.ApplyAsync` marks
every balance row it touches as written, even one a batch brings back to where it started — it is what
makes two net-nought "Düzelt"s of one entry collide. It is not a no-op to optimise away.

---

## Kasa Hareketleri pages by transaction

**A `VaultTransaction` is the header; a `VaultMovement` is a line.** A fiş that moves three valuables
through one drawer is one block with one number, shown whole — not three loose movements a reader has
to match up by hand. `Kasa Hareketleri` (`GetVaultTransactionsQuery`, `GET /api/Vaults/transactions`)
pages, filters and sorts by these headers and never by movement, so a page costs the same on a drawer
open a day or a decade, and a fiş's legs are never split across a page boundary.

**One header per drawer and source.** `VaultPosting.EnsureTransactionAsync` finds the header a source
already has on a drawer before it opens another — a fiş with three legs on one drawer writes one
header, not three. A hand-typed entry always gets a transaction of its own, with a line per valuable it
names — "3 çeyrek, 10 yarım, 2 tam" is one transaction — sharing one movement type, date and note, and
landing all or nothing (`RecordVaultMovementCommand`).
A transfer has a header at each end; a fiş has one on the drawer it was rung on **and** one in every
bank account a tender of it settled into.

**A fiş always has a header on its own register vault, even one that moved nothing there.** A fiş paid
wholly by card writes no movement on the drawer it was rung on — the money lands in a bank vault
instead — and that drawer still lists the fiş, with no legs against it. Every completed fiş has a
transaction on its register vault for that reason, whatever it moved.

**A fiş block is read from its document, whole**, never from movements — a fiş's profit is the
difference of its own items, tenders and residual, not of the part that happened to touch this drawer.
Everything else (a transfer, a cari entry, a hand-typed row) reads its own movements on this drawer.
`SaleLegProjection.Of` and `MovementLegProjection.Of` build the two shapes; both produce the same
`LegDto` list the fiş screen draws.

**"Bakiye" is counted back from the drawer's balance, in the order of the date** (`VaultBalancesAfter`):
what the drawer held of a valuable after a movement is `VaultBalance` now minus everything dated after
it. It is never stored on the movement — a hand-typed entry may be dated in the past and the list is
ordered by date, so a figure written at write time would answer a different question. "After the
transaction" differs by block. A transfer, a cari entry or a hand-typed row carries **one figure per
movement**, found by the leg's id (`movement:{id}`), so a cancelled one reads line by line — the debit,
then the return, the drawer going down and back up — never one figure for the whole block. A fiş has
no movement to be matched to (its legs come from its document), so it carries **one per valuable**,
right after its **own** movements, the ones stamped with the header's time: a fiş cancelled later reads
before its undoing. It travels as `VaultTransactionDto.BalancesAfter`. A page costs **one statement**
(`VaultBalancesAfter.Read`, raw SQL because EF translates no window function) for every (drawer,
valuable) it shows: the drawer's `VaultBalance` is joined in the same statement as the movements counted
back from it, and each valuable's asset index is walked once, from the oldest line shown to now, with
the sum after each line taken as a window — the lines a filter hides are summed where they lie, and
only the page's own come back. That walk is why the index carries `Quantity`.

**The history of all the drawers is the same query with no vault in it** ("Tüm Kasalar",
`/my-vault/all`). Which drawers a history covers — and the valuable and person pickers beside it — is
one rule, `VaultScope`: a vault by id (a drawer, or a bank account opened from Banka; 403 / 404 as for
any single vault), else one store's drawers (`StoreId`), else **every drawer the reader may work**
(`VaultAccess.Accessible`, so a seller reads their own store's kasa and what they are assigned to, an
admin the lot). With no vault named it is drawers only: a bank account is not a kasa. A store beside a
vault only narrows; a store the reader works nothing in is an empty list, not an error. Because a
header belongs to one drawer, **a transfer is two blocks with one number** — the debit in the source
drawer's ledger and the credit in the target's, each with its own balance (`VaultBalancesAfter` counts
per (drawer, valuable)) — and a fiş is one block, on the drawer it was rung on. `VaultTransactionDto`
carries `VaultId` and `VaultName` so the rows tell their drawers apart. The screen is read-only there:
a new entry, a correction and an undo need one drawer, and the drawer's name on each block opens its
own history. The paging query is still a range of headers (`VaultId IN (…)`, one seek a drawer merged by
time); `VaultHistoryAcrossDrawersTests` pins it, the seller's reach and the 403.

**The history's person filter is by `ActorId`, never the name** — the name on a movement is a snapshot,
kept so the history reads after the seller leaves. The picker (`GetVaultActorsQuery`) is read off the
movements, not the drawer's users, so a person who has left is still one to choose. Like the type and
the valuable, it selects transactions by a movement of theirs, so a fiş paid wholly by card (no
movement here) is never found by it. The `(VaultId, ActorId, OccurredAt, Id)` index is pinned in
`VaultTransactionIndexTests`.

**What a seller may not read is withheld by `EarningsConfidentiality`**, applied over the built DTO,
never inline in the handler: the fiş's profit rows, whether they could be computed, the sealed gold
and silver rates, and every leg's `FineValue` — because a fiş's profit is nothing but the difference of
its legs' has values, so leaving those standing would leave the profit one subtraction away. A
transaction that is not a fiş earns nothing and carries no profit to withhold. Two links are withheld
in the query itself, being rows rather than figures: the customer on a cari line whose card is a
supplier's (`CounterpartyAccess`), and the purchase behind a stock-purchase line for anyone its screen is
closed to. See
[ROLES-AND-VISIBILITY.md](../auth/ROLES-AND-VISIBILITY.md).

**"Hareket No"** (`TransactionNumber.For`): a fiş's own `DocumentNo` — the number on the paper in the
customer's hand; everything else a fixed letter plus an id it already has — `T` transfer, `S` count,
`C` cari entry, `A` stock purchase (alış), `E` a piece labelled out of the drawer (etiket, the
product's id), each by its source's id, so a transfer reads the same at both ends; `M` a hand-typed
movement, by its own transaction's id. The switch is exhaustive over every `VaultSourceKind` on
purpose, count included, even though a count no longer writes a movement and so never actually
produces a row here — the numbering must not throw over a kind nobody expected to see.

**The number is searchable, and it is the one history filter that selects by the header itself**
(`TransactionNumber.Narrow`): a letter and an id is exact, a fiş's number is matched from the front, and
a number nobody has lists nothing rather than failing. Because it needs no movement, it finds a fiş paid
wholly by card, which the type, valuable and person filters never do.

---

## What totals and what does not

`VaultHoldings.Of` is the one place a drawer is reduced to figures, and what it refuses to add is the
point:

- **Fine gold totals across rows.** Çeyrek and gold of every karat are only comparable once each is has, and
  that total is the figure a jeweler reads off the foot of the list.
- **Cash never joins the metal total, and never sums across currencies.** Lira and grams share no
  scale, and neither do lira and dollars; a total over either pair is a number in no unit at all — and
  one that looks entirely plausible on a phone.
- **A coin missing from the catalog contributes nothing** rather than being valued at a guessed
  weight. A wrong number under the headline figure is worse than a missing one.

**Fine grams are recomputed on every read, never stored per movement.** A stored copy would be a
second answer to the same question, free to drift; recomputing means a corrected coin weight or a
corrected çarpan fixes every drawer at once instead of only the rows written after it.

The Kasa screen (`GetVaultSummaryQuery`, menu **Kasa**) reads every drawer this way: has altın total
first, a separate has gümüş total when the drawer holds silver, cash floating with today's rate — which
is the tenant's own has fiyatı where it has set one, and the card says so beside the figure, because a
quote is as old as its stamp while a tenant's decision stays in force until somebody changes it — and
`IsTotalPureGoldComplete` / `IsTotalPureSilverComplete` false whenever a holding **of that
register** has no rate to be valued at — "kur yok" rather than a short figure presented as the whole
drawer. Per register, because an unvalued sterling note shortens the drawer's gold and leaves its
silver bars exactly right; one flag warned over both and was wrong about one of them every time. Open
to every role: a drawer holds no shelf stock, so nothing here can be subtracted from anything to reach
a workmanship, and no figure on this screen can rebuild a fiş's profit on its own.

**`GET /api/Assets` (Mağaza Mevcudu) answers a different question** — what the tenant holds across drawers
*and* shelves together, in the has a fiş would count it at. It is the one place a drawer's metal is folded
into a shelf total, and it may be because both sides answer that same question: the drawers go through
the request's `ValuationBoard` exactly as this screen's own rows do (`VaultHoldings.Of` →
`FineValuation.Of`), and a shelf piece counts at its net gram × (milyem + işçilik) (`StockValuation`, see
PRICING-MODES.md). Unbarcoded jewellery is the exception: no fiş carries it, it counts at its hallmark
in full, and it takes on its işçilik only when it is labelled onto the shelf. It used to stand on the catalog's çarpan and the plain ayar milyem instead, so a tenant
that had set either read two different figures for one drawer on two screens.

Its drawer rows are **one per valuable, not one per drawer** (`AssetFold.MetalRows` groups by
`ValuableRef` before dropping noughts): which drawer holds what is the Kasa screen's question, and a çeyrek
in two drawers used to print as two "Çeyrek" rows. The drawers' cash is on the same card under its own
"Nakit" heading, each currency with its has at today's rate, and outside the card's has total, which
is metal. The money's has (`MoneyInGoldDto`, split drawers / bank) has a summary tile of its own and
is **never** added to the metal figure headed "elimdeki altın" — which is what keeps grams on that
heading that a drawer can actually be opened to find. Cash in a pending transfer is the tenant's too: on
lines of its own (`VaultAssetsDto.InTransitCash`), and counted in `MoneyInGoldDto.VaultFineGoldGrams` as
metal in flight is in the gold figure.

Which makes the shelf half a cost, so unlike the Kasa screen that endpoint is **not** open to every role:
it goes through `ProductConfidentiality`, and a caller without `CanSeeProductCost` reads the drawers whole
and the shelves as counts and grams with no has on them — nor on the total that contains them. The Kasa
screen stays open because nothing in a drawer hides a workmanship.

---

## Moving value between drawers

**The value leaves the source drawer when the transfer is created, not when it is accepted.** A
jeweler who has taken two çeyrek out of the safe and walked them to the front counter no longer has
them in the safe. So `Pending` *is* in transit — the value is in neither drawer, and neither drawer's
count should find it. That is the whole reason `VaultTransfer` exists rather than a movement pair, and
it is what every screen, handler and status label has to keep saying.

**Every transfer waits to be accepted.** There is no tenant setting and no way to land one at once: a
transfer is a request, decided the way a product transfer between stores is. A one-person tenant has an
admin accept its own, which the review allows.

**It may cross stores, and a bank account is just another end.** Whoever works the **source** drawer
(or an admin) starts one; whoever works the **target** drawer (or an admin) accepts or refuses it, and
never the person who started it — admins are exempt, being who the rule is enforced on behalf of. A
store's own kasa is worked by everyone standing in that store, so the receiving store's staff accept
what arrives. Neither end may be handed something it cannot hold.

**The transfer dialog reads its own picker, `GetTransferVaultsQuery`, not `GetVaultOptions`.** The
latter stays narrowed to the caller's own store; a transfer's list adds each other store's *kasa* —
never its other drawers or the tenant's accounts — so a seller can name where value is going without
learning every drawer in the company. It also lists any drawer the caller works, wherever it stands.
**The picker's list is the server's rule, not only a screen's** (`VaultTransferAccess.NameableBy`):
`CreateVaultTransferCommand` answers a target outside it `Vault.Get.NotFound`, exactly as it answers an
id that names nothing, so guessing ids learns no drawer's name.

**A closed target takes nothing.** Creation refuses an inactive target, and so does acceptance
(`Vault.Inactive`): the drawer may be closed while a transfer into it waits, and accepted then the value
would land where no picker shows it and nothing can move it out. Refusing it still works — that sends
the value back to the source, which is what a closed target needs.

A refusal or a cancellation returns the value as a `Reversal`, never a `TransferIn` — crediting the
source with *receiving* value it had itself sent would double the day's incoming metal.

The transfer screens mirror the product transfers screen — its table, its filters, its words and its
status colours (`TRANSFER-REQUESTS.md` owns that one). The list says no has figure, only the dialog's
total; and the two people filters are a manager's: the tenant's users load for a manager's session only.

---

## Counting a drawer

**The morning check and the evening close are the same operation.** Opening the day is a count whose
expected figures happen to be yesterday's closing ones. Two entities for it would be two code paths
for one act, one of which would eventually get the sign wrong.

**An uncounted line is not a line counted as zero.** A drawer carries a dozen asset rows and a seller
counts the ones that matter; reading the rest as zero writes off the whole drawer on the strength of
what nobody looked at. `VaultCountLine.CountedQuantity` is null for "nobody looked" and `0` for "the
seller looked and it was empty", and the screen says so in words because the two are one keystroke
apart.

**The close settles against the live balance, never against the sheet's frozen expectation.** A sale
can complete while a sheet is open; comparing against the figure the sheet showed instead would report
that sale as a shortage — the seller counted correctly, and the sheet would say the drawer is missing
what the customer walked out with. `VaultCount.Settle` measures each line against the balance at close
time, held for this drawer alone under an update lock so a sale in flight waits the few milliseconds
rather than racing the close.

**Closing writes nothing to the drawer.** The sheet is the finding — counted, expected, and the
difference at the moment of closing — and stops there. A count cannot tell two missing grams that were
lost from two that were rung up wrong or never there, and moving the drawer on that guess would bury
the question under a movement nobody decided on. `CloseVaultCountCommand` records the difference on
every line and writes no `VaultMovement`; the count-result dialog shows what closed, and a real
shortage or surplus is the admin's to correct **by hand**, with an ordinary deposit, withdrawal or
opening-balance movement that says what happened. Nothing here is costed or valued — a count changes
how many there are, never what one is worth.

---

## Worked Example

One drawer, a sale that crosses it, and a count that finds a difference.

**A sale.** The counter drawer holds 38,25 g of 22K gold and 62.400,00 ₺. A customer buys a ring for
12.000 ₺, paying 10.000 ₺ cash and 2,60 g of 14K hurda for the rest. Completing the fiş writes one
`VaultTransaction` on this drawer with two `SaleTender` lines — cash and hurda — and no `SaleItemOut`,
because the ring is a product, and selling one moves nothing in a drawer. The 22K gold balance is untouched at
38,25 g; a new 14K row opens at 2,60 g; cash moves to 72.400,00 ₺. Kasa Hareketleri lists the
transaction once, under the fiş's `DocumentNo`, with both legs and — for an admin — the fiş's profit;
a seller sees the same block with no profit and no leg has values.

**A count that corrects one row and leaves the rest alone.** The sheet is opened on the same drawer,
its 22K gold still at 38,25 g. The counter weighs it at 38,00 g (0,25 g short) and does not count the
cash or the new 14K row.

| Row | Sheet | Live at close | Written |
| --- | --- | --- | --- |
| 22K gold | 38,00 g counted | 38,25 g | *nothing* — sheet records **−0,25 g** |
| Cash TRY | not counted | 72.400,00 | *nothing* |

Two rules are doing the work. An uncounted row is `null`, never zero — treating it as zero would empty
the drawer of every valuable nobody got to. And the difference is taken against the balance **at close
time**, not against the figure the sheet snapshotted. Closing the sheet writes nothing to the drawer
either way; if the admin decides the 0,25 g is really gone, they record it themselves as a withdrawal,
with their own note of why.

---

## Things that will bite

- **EF adds `WHERE <col> IS NOT NULL` to a unique index over nullable columns**, and every
  `VaultBalance` row leaves at least two of its three discriminators null — cash sets only `Currency`,
  gold only `Purity`, a coin only `GoldCoinId`. The generated filter therefore matches **no rows**
  and the index constrains nothing. `HasFilter(null)` restores SQL Server's own rule, which treats
  NULLs as equal. Any future entity holding a `ValuableRef` needs the same.
- **Joining `Users` carries Identity's soft-delete filter**, so a departed colleague's assignment
  disappears from the result rather than showing as a leaver — a drawer that reads unstaffed with a row
  nobody can see to clear. `UserNameExtensions.ResolveAsync` is the one place `WithDeleted()` is
  allowed and exists for exactly this.
- **`VaultMovement` → `Vault` is `Restrict`, `VaultBalance` → `Vault` is `Cascade`.** A drawer is
  closed (`IsActive = false`), never deleted out from under the movements that explain where its
  contents went; balances are derived from those movements and may go with it.
- **A drawer is deleted only while nothing names it.** `VaultHistory.WithoutHistory` is the one
  question — every table that carries a drawer id — and both `DeleteVaultCommand` and the admin
  list's `VaultDto.CanDelete` ask it, so the "Sil" button and the refusal cannot disagree. Add a table
  that names a drawer and it goes in that list, or a drawer with a fiş on it becomes deletable. The
  delete is soft, which frees the name (the unique index skips deleted rows) and leaves the row in
  place for `VaultNames`. A store's own kasa and a bank account are refused outright.
- **A non-nullable value type on an `[AsParameters]` query record is required by minimal-API
  binding** — the request is rejected with 400 before any property initialiser runs. Make such a filter
  nullable and default it in the handler.
- **`AssetKey` cannot be computed in SQL.** It is a switch over four columns, translatable only as a
  CASE chain nobody would keep in step with `ValuableRef`. Movement and leg lists fill it after
  materialisation, from the one implementation.
- **Returning a refused transfer as a `TransferIn` instead of a `Reversal`.** It balances, and it
  credits the source drawer with receiving value it never sent anywhere — inflating the day's incoming
  metal by the whole transfer. Same reasoning as a cancelled fiş; `VaultTransferPosting` is the one
  place all three legs are built.
- **One open count per drawer is a filtered unique index, not a handler check.** Two sheets open at
  once are two people counting a moving target, and whichever closes second writes a settlement against
  a balance the first already read. The handler checks too, but only so the caller reads a
  sentence instead of a constraint violation — it loses the race, and losing it is fine.
- **`ngModel` inside a `<form>` without `name` or `standalone` throws NG01352 and silently never writes
  back.** The control paints the figure the user typed while the model stays empty, so the button that
  reads it appears to do nothing. Any add-a-line control that is not a field of the surrounding form
  needs `[ngModelOptions]="{ standalone: true }"`.
- **Nothing in this module is cached, and none of its commands invalidate a tag.** Every drawer read is
  live — a balance, a summary, a transaction page — because one thirty seconds stale is one a seller
  will act on. `CacheTags.GoldCoins` is the coin catalog's own global exception and has nothing to do
  with a drawer's figures. Two writes here carry cache tags, each for what it does outside the drawer:
  completing or cancelling a **fiş** (`SalesReport`, `TenantReport`, `ProfitReport`), because it also
  moves `Product.Sold*` and the profit report, and creating a piece out of a drawer's unbarcoded goods
  (`TenantReport`), because it adds a product; see [CACHE-SYSTEM.md](../platform/CACHE-SYSTEM.md).

---

## Deploying this model

This replaced the old carrying-cost/vault-position model in one migration, on live production data.
What matters after that migration has run:

- **Count the scrap-silver lines before running it, per tenant.** The migration deletes them and does
  **not** touch the totals stored on the documents they belonged to. A completed fiş that carried one
  afterwards prints legs that no longer add up to its own `ItemsTotal` / `TendersTotal`, and any past
  day's summary — which sums the legs — restates by what was removed.

  ```sql
  -- ValuableKind.ScrapSilver = 5 · TenderKind.ScrapSilver = 7 · SaleDocumentStatus.Completed = 1
  SELECT d.[TenantId], COUNT(*) AS Lines
    FROM [SaleDocumentItems] i JOIN [SaleDocuments] d ON d.[Id] = i.[SaleDocumentId]
   WHERE i.[Kind] = 5 AND d.[Status] = 1 GROUP BY d.[TenantId];

  SELECT d.[TenantId], COUNT(*) AS Tenders
    FROM [SaleDocumentTenders] t JOIN [SaleDocuments] d ON d.[Id] = t.[SaleDocumentId]
   WHERE (t.[TenderKind] = 7 OR t.[Kind] = 5) AND d.[Status] = 1 GROUP BY d.[TenantId];
  ```

  No rows: nothing to weigh up. Any row means that tenant's completed fişler and their own stored
  totals will disagree afterwards, and the migration does not reconcile them: a completed document's
  totals were sealed when it was written, and a migration that quietly restated a past fiş — one the
  customer holds a copy of — would be the worse of the two answers. Decide per tenant before running
  it: reset that tenant's trading history first (`tools/demo-data/run-reset-trading-history.ps1`), or
  accept that those fişler and those days restate, and tell the tenant.
- **A full backup first, and a real one.** The migration's `Down()` throws — restoring the backup is
  the only way back. Its own data guards `THROW` and abort the whole migration on data they cannot
  reconcile (a movement pairing its source kind and id wrongly, a sourced movement naming no saved
  source), rather than silently carrying the inconsistency forward. It runs in one transaction, so a
  failed run commits nothing: fix the data and run it again.
- **Downtime, not a rolling deploy.** Old code cannot run against the new schema and the new code
  cannot run against the old one: stop the app pool (it also stops Hangfire), run the migration, deploy
  the new build, start it again.
- **Name the database explicitly.** `dotnet ef database update` without a Development environment
  selects `ProdConnection` — pass `--connection` so the target is never implied. EF's 30-second command
  timeout is enough at today's sizes; if `VaultMovements` holds roughly 500k rows or more, generate the
  script instead (`dotnet ef migrations script 20260913065542_RetireAiStudioAngleBudget --idempotent`)
  and run it with `sqlcmd -I -b`, which has no timeout.
- **Every tenant starts with sarrafiye priced at the catalog figure** — buy = has = sell, no spread —
  until its admin sets its own figures in Değerleme Ayarları › Sarrafiye. Scrap's çarpan starts equal to
  the buying milyem it already had. Tell the tenants, or seed the defaults before deploying.
- **Gold starts at its hallmark, and a tenant that sells gram altın should not leave the 24K row there.** The
  market pays a premium for a certified bar, so 0,995 understates what the tenant is holding and gives that
  premium away on the first sale. Değerleme Ayarları › Altın is where it is set; nothing breaks until it
  is, the tenant simply earns nothing on gram altın's own margin.
- **No tenant has a has fiyatı of its own after this migration**, so every tenant keeps reading the feed
  exactly as before. A tenant that wants to work off its own board — or to keep computing profit through an
  outage, which is the only way a silver fiş can — sets it on the same screen.
- **Every live store gets a new, empty kasa** (`AddStoreKasa`, named "{store} Kasası", falling back to
  the store id on a name clash). No existing drawer is promoted, so no assignment changes — but every
  seller of that store can now work the new one, and the till and the cari dialog start on it. A tenant
  that has no use for it closes it.
- **The external feed keeps writing the twelve coin-quote codes**; the app reads none of them — see
  [EXCHANGE-RATE-CONTRACT.md](../exchange-rates/EXCHANGE-RATE-CONTRACT.md). The owner deletes the
  stored rows himself, no script, in batches under 5,000 — a bigger one escalates to a table lock.

---

## Where things live

| Concern | Where |
| --- | --- |
| Entities, sign convention, the negative guard, drawer totals | `Domain/Vaults/` |
| The authorization rule, handlers, DTOs | `Application/Vaults/` (`Common/VaultAccess.cs` first) |
| The drawer's single writer, values nothing | `Application/Vaults/Common/VaultPosting.cs` |
| Taking back or correcting a hand-typed entry | `Application/Vaults/Common/HandTypedEntries.cs` |
| A store's kasa: its name, and the one call both store-creating doors make | `Application/Vaults/Common/StoreKasa.cs` |
| Kasa Hareketleri: paging, blocks, "Hareket No", "bakiye", the pickers, the history of all drawers | `Application/Vaults/GetVaultTransactions/` (`VaultBalancesAfter.cs`), `Application/Vaults/GetVaultActors/`, `Application/Vaults/GetVaultAssets/`, `Application/Vaults/Common/` (`VaultScope.cs`, `TransactionNumber.cs`), `features/vaults/vault-movements/` |
| Transfer handlers and the three posting legs | `Application/VaultTransfers/` |
| Count handlers | `Application/VaultCounts/` |
| Physical stock across drawers and shelves (Mağaza Mevcudu) | `Application/Assets/` |
| Routes and policies | `Api/Endpoints/Vaults.cs`, `VaultTransfers.cs`, `VaultCounts.cs`, `Assets.cs` |
| Screens | `angular/src/app/features/vaults/` |
| A drawer's contents, rendered the same on "Kasa" and at the counter | `shared/valuables/vault-contents/` |
| Tests | `Tests/Vaults/` |

The endpoint policies decide only which **kind** of operation a role may attempt; which drawer it
reaches is `VaultAccess`, in the handler. Opening, closing and staffing a drawer is `TenantAdmin`;
reading one, recording movements against it and taking back a hand-typed entry on it are open to any
tenant role, because the seller at the counter is usually `StoreStaff` and a flow the person doing the
job cannot complete is a broken flow — and a seller who may record the opposite movement gains nothing
by cancelling instead, while the history keeps the mistake marked as one.
Who may *start* or *accept* a transfer is not a policy either: it is `VaultAccess` on the source or the
target drawer, which a policy compiled into the route cannot know — a request names the drawer.

**The drawer screen renders the same cards at every width.** Not a mobile fallback: a drawer's
contents are a handful of unlike rows — pieces, grams, lira — and a table of them needs a column per
unit with one number in each. Directions print as a signed quantity rather than a word, because the
movement type already names the direction for every type but a reversal, and colour alone never
carries meaning.
