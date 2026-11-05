# Counterparty & Current Account

**Last Updated**: October 8, 2026

The counterparty card, the relationship kept around it, and the running account — cari hesap — that
records what the counterparty owes the tenant or the tenant owes them, in lira and in grams of fine gold
at the same time.

**A counterparty is whoever the tenant keeps an account with: a customer it sells to, or a wholesaler or
a workshop it buys from.** `Counterparty` is the aggregate and `CounterpartyRole` says which. The screens
say *Müşteri*, *Tedarikçi* (a *Toptancı* or an *Atölye*) and *Cari* — the word for either — and the code
says counterparty. Below, "the customer" is the party on the other side of the account, whichever role
the card has: the ledger, the ageing and the statement work the same for all three.

> For `SettlementUnit` and the metal arithmetic, see [VALUABLES-AND-VALUATION.md](VALUABLES-AND-VALUATION.md).
> For a card that is a supplier's — its role, who may see it, and the purchases that debit it — see
> [STOCK-PURCHASES.md](STOCK-PURCHASES.md).

---

## Table of Contents

1. [How the parts fit](#how-the-parts-fit)
2. [Money & Metal Invariants](#money--metal-invariants)
3. [The Ledger](#the-ledger)
4. [Ageing](#ageing)
5. [The Statement](#the-statement)
6. [Recurring Dates](#recurring-dates)
7. [Phone Numbers](#phone-numbers)
8. [KVKK Consent](#kvkk-consent)
9. [Authorization Model](#authorization-model)
10. [Worked Example](#worked-example)
11. [Things that will bite](#things-that-will-bite)
12. [Where things live](#where-things-live)

---

## How the parts fit

Veresiye — selling on credit and settling later — is ordinary in Turkish jewelry retail, and a tenant
that cannot say what a customer owes cannot trade that way.

**Two aggregates, not one.** `Counterparty` is a contact card. `CurrentAccount` owns a set of balances,
an immutable ledger behind them, and the tenant's risk limit — a card with five embedded lists is a
card nobody can query. The account is opened **with** the card, not on the first debt: the POS
has to be able to check a limit before there is any history to check it against.

**A balance is a running total, not a sum over entries.** A customer of ten years has thousands of
them, and the balance is read on every list row, every lookup and every limit check. `RowVersion` on
`CurrentAccountBalance` is what makes that safe: two sellers posting at once would otherwise silently
lose a movement.

**One entry and the balance it moved are written in one `SaveChanges`.** They are the same fact, and
a balance surviving without the movement that explains it is what the ledger promises cannot happen.

A completed fiş posts its residual here as a `Sale` or `Purchase` entry — see
[POS-SALES-SYSTEM.md](POS-SALES-SYSTEM.md); the document posts **to** this ledger rather than
replacing it.

**A collection or a payment in money names where it went, always** — a drawer the seller works, or
the bank account a havale reached (by name, without an assignment, as a card tender names one) — and
that vault moves in the same transaction: a collection writes a deposit, a payment a withdrawal,
sourced as `VaultSourceKind.CurrentAccountEntry` so the till can tell it from a deposit somebody
merely typed in. The validator refuses one with no vault; the dialog opens on the store's kasa, so the
rule costs the counter nothing. Left optional, money settled a debt, reached no till, and the count
came out over with nothing to say why. The cari list names the vault on each line; the statement does
not — it is the customer's paper.

Two combinations refuse a drawer rather than ignoring one:

- **An entry settled in fine grams.** A drawer holds 22-karat scrap and çeyrek; it has no row that
  means "has gram". The customer physically brings 15 g of scrap and that settles 13,74 g of debt —
  two facts, and only the first belongs in a till. The metal itself goes on a document.
- **A correction or an opening balance.** Both are paper: one fixes a figure, the other records what
  a customer walked in owing. A drawer movement behind either invents money the till never held.

---

## Money & Metal Invariants

The rules this module's mistakes come from. They are not recoverable after the fact: a reversed
balance is a perfectly valid number, and nothing downstream can detect it.

1. **Positive means the customer owes us.** `+` is borç, `−` is alacak — one convention across the
   entity, the DTO, the API and the screen.
2. **Direction never travels in the sign of an amount.** The factory takes a positive magnitude and
   refuses zero or negative; the entry type supplies the sign. Zero is zero **as the ledger holds it**: an
   entry is rounded to the ledger's two decimals before it moves the balance
   (`CurrentAccountEntry.AtLedgerPrecision`), and a figure that rounds to nothing is refused — so a fiş
   whose remainder would be under half a centigram of has is turned away before it exists
   (`SaleErrors.ResidualTooSmallForMetal`), and the seller leaves it in money. The till says so before
   the tap: `PosScreen.residualTooSmallForMetal` keeps "Fişi tamamla" disabled with that sentence.
3. **The two types that go both ways refuse to be created without an explicit `LedgerDirection`** —
   `Adjustment` and `OpeningBalance`. There is no safe default for a correction.
4. **A unit is never inferred.** Every amount — balance, entry, limit, statement, ageing bucket —
   travels with its `SettlementUnit`, and `CurrentAccountBalance.Post` throws on a mismatch.
5. **Never sum across units.** Grams and lira share no scale, so a total over both is a number in no
   unit at all. Ageing is computed one unit at a time for this reason.
6. **Balances and money are `decimal(18,2)`; measurements `decimal(5,2)`**, matching
   `Product.MeasurementValue` so a wearer's size and a ring's size stay comparable.

---

## The Ledger

`CurrentAccountEntryType.NaturalSign()` fixes the direction of the four one-way types; the two
correction types return `null` and the caller must say which way.

`IsPostableByHand()` refuses `Sale` and `Purchase`. Both are consequences of a document — typed
straight onto the ledger they would be a debt with nothing behind it and nothing to reverse when the
document is cancelled. The counter's posting dialog does not offer them, and the handler rejects them
anyway.

`ActorFullName` is snapshotted, never joined: a statement has to keep reading correctly after the
seller leaves and their user row is soft-deleted.

**The credit limit is a ceiling the customer may reach, not one they must stay under**, it applies
only in its own unit — a lira cap says nothing about a gold debt — and a credit balance can never
exceed it. `CurrentAccount.Exceeds` is the static form for callers holding the limit as two projected
columns; the balances list reads fifty accounts at a time and has no reason to materialise them.

**The limit is advisory everywhere — a flag, never a block.** The balances list badges accounts past
it, and the POS warns prospectively — `GetCounterpartyCreditStandingQuery` hands the counter the limit
and open balances the moment a name goes on the fiş, and the frontend's `exceedsCreditLimit`
(`@shared/money`) is the same rule in its second spelling; change one and the badge and the warning
disagree about the same customer. Nothing refuses the sale: the jeweler at the counter knows things
the limit does not, and a warning that cannot be computed (rate not in, fetch failed) stays silent
rather than blocking.

A `DbUpdateConcurrencyException` becomes 409 `CurrentAccount.Conflict.BalanceChanged`: **retry, do
not merge** — the balance the caller read is stale.

---

## Ageing

A balance cannot say who to phone: two customers owing 50,000 are not the same customer if one bought
yesterday and the other stopped paying in March.

- **FIFO.** Payments settle the oldest open debt first — what both sides assume when nobody says
  otherwise. Under any other rule a customer paying a token amount monthly shows 90-day debt forever.
- **A partial payment leaves the remainder at its original date.** That is the point of ageing.
- **A prepayment is consumed by the sale that follows it.** Money left on account before there was
  anything to owe is ordinary here.
- **Order-independent** — the movements arrive from a query, and FIFO that depends on arrival order
  is not FIFO.
- **Only debt is aged.** When the tenant owes, every bucket is zero and the credit balance is reported
  as a balance instead.
- Buckets are `0–30 / 31–60 / 61–90 / 90+`, **edges belonging to the younger side**: a 30-day term is
  not overdue on its last day.
- **The buckets total the balance whenever the customer owes.** They sit on the same screen and are
  not allowed to disagree.

Ageing is computed for the **page in hand only**. It needs every movement behind a balance, and a
tenant-wide fetch would drag years of ledger through memory to draw fifty rows.

---

## The Statement

```
opening + Σ borç − Σ alacak = closing
```

That line is what lets the page be checked by hand, which is what the page is for.

Both columns hold **positive** numbers. The stored amount is signed; a statement is not, and a minus
sign in a borç column is how a customer stops believing the paper. One unit per statement — a gram
statement and a lira statement are two documents.

Both ends of the period are optional, and the statement exists only as the spreadsheet
(`…/statement/export`): with no start there is no opening row and it runs from the first movement, with
no end it closes as of now.

The opening balance is summed **in SQL**; a decade of entries does not belong on the page, only the
number they add up to. Lines are ordered by `OccurredAt` with a **stable** sort, so a sale and the
collection written in the same transaction keep their posting order — reordering those would show the
customer a debt they never carried.

---

## Recurring Dates

A birthday or an anniversary is the single biggest reason someone walks into a jeweler's, so a date
that silently drops out of the reminder is a sale nobody knows was missed.

**The window is a set of month/day pairs, not a date range.** An anniversary repeats: on 25 December
a 10 January birthday is sixteen days away, and a range query returns nothing at all. The pairs also
match `CounterpartySpecialDate`'s persisted computed `Month`/`Day` columns and their
`(TenantId, Month, Day)` index directly, instead of evaluating `DATEPART` per row. EF cannot translate
a tuple `IN` list, so the query filters on two flat arrays and matches the exact pairs in memory over
that shortlist.

**29 February is folded onto the 28th in a common year.** Otherwise a customer born on it drops out
three years in four — a reminder a day early is still a reminder. The countdown applies the same
fold, so the list and its badge cannot disagree.

---

## Phone Numbers

The unique index compares stored text, so without a canonical form `0532 111 22 33`, `05321112233`
and `+90 532 111 22 33` are three customers with a third of the history each — and the tenant finds out
when someone denies a debt sitting on another card.

That form is **E.164** — `+905321112233` — and it is canonical for every country rather than for
Turkey alone, which is what makes a London customer an ordinary row instead of a number kept "as
typed" with nothing to compare against. `CounterpartyPhoneNumber.TryNormalize` parses with Google's
libphonenumber and a default region of `TR`; a number carrying its own `+` ignores that default.
Blank returns `null`, never `""` — the index is filtered on `NOT NULL`, and an empty string would let
exactly one customer have "no phone number". It is also filtered on `IsDeleted = 0`, so a number
frees up when its card is removed.

**Text that is a real number nowhere is rejected, not stored.** `CounterpartyCardRules` turns the
rejection into a field error. The trap it catches is a foreign number typed without its country code:
`07911 123456` is read against Turkey, where no such number exists, so the message names the `+`
rather than the tenant keeping a number it cannot dial.

**Search works on digits, not on E.164** — half a number will not parse.
`CounterpartyPhoneNumber.ToSearchDigits` drops a leading zero because the stored form has none; left in,
a counter typing the number the way they dictate it would match nothing.

**The name search reads one tenant's cards, not an index prefix.** The list, the picker and the balances
search through `WhereMatchesSearch`, the order list's way: a substring of the pre-folded, binary-collated
`Counterparty.NameSearchKey`, which the name index carries. A term that matches nothing reads 259–380 pages
at 20,000 cards. It is an exception to **Search boxes** in `.claude/rules/backend.md`.

On screen the number is the international format with the country code taken off — `532 111 22 33`.
`formatPhone` in `shared/phone/phone.ts` (the `phone` pipe beside it) renders a row and seeds the edit box, so the two cannot
read differently. Taking the code off rather than editing the trunk zero out is deliberate:
libphonenumber's *national* format writes a landline as `(0380) 123 45 67`, parentheses and all. A
foreign number keeps its code so the country stays visible.

**The box has no mask.** A mask is one fixed pattern and a phone number is not one pattern, so the
field is a plain `[formField]` input like every other in the form and the server canonicalises
whatever is typed. `inputmode="tel"` is what raises the numeric keypad at the counter.

`whatsappUrl(phone, message?)` now only strips the `+`: wa.me wants `905321112233`, and E.164 already
carries the country code. `whatsappSupportUrl` is one caller of it, not a second link shape.

---

## KVKK Consent

Consent is its own command, never a field on the edit form, so `MarketingConsentAt` records when
consent was actually given rather than when someone last corrected an address. Withdrawing keeps the
previous stamp: the tenant has to be able to show what it relied on and when that stopped being true.

**When bulk messaging arrives it must exclude non-consenting customers in the query.** Hiding a button
is not a legal boundary.

---

## Authorization Model

Reads and the ordinary writes — the card, notes, dates, measurements, tags, consent — are open to
**any tenant role including `StoreStaff`**, for a card whose role is `Customer`. The seller at the
counter is usually StoreStaff, and a flow the person doing the job cannot complete is a broken flow.
A wholesaler's or a workshop's card, and everything on its account, is read and written only by those
who may see product cost (`ICurrentUser.CanSeeProductCost`); to a seller it is *not found*
(`CounterpartyAccess`).

A collection and a payment in money are ordinary counter writes too — the seller is who the customer
hands the money to. **An opening balance, a correction and any entry in has grams are supervised**
(`CanManageStore`): they move what a customer owes with nothing reaching a drawer — a has gram names no
drawer, and the metal a customer brings is recorded on a fiş. The endpoint admits every tenant role and
the handler refuses these to the counter (`CurrentAccount.CorrectionIsSupervised`,
`CurrentAccount.MetalEntryIsSupervised`), because only the handler sees what was sent; the dialog offers
the counter money units only.

Four more exceptions: deleting a customer is `TenantAdmin` (it takes their history with it, and the
open-balance guard is all that stands between a mistake and an erased debt); setting a credit limit is
`TenantAdmin`, a risk decision rather than a counter one; editing the **tag vocabulary** is
`CanManageStore`: a tag renamed mid-shift changes what every existing chip means; setting or changing
a card's **role** belongs to those who may see product cost (`Counterparty.Role.Supervised`), and a card
goods were bought from cannot be turned back into a customer (`Counterparty.Role.LockedByPurchases`).

Store scoping does not apply — a customer belongs to the tenant, not to a branch.

---

## Worked Example

One customer, both registers, taken off a live account.

The lira page. Every figure is a `CurrentAccountEntry`; the statement splits the stored sign into
borç and alacak columns and never prints a minus in either.

| Movement | Borç | Alacak | Balance |
| --- | --- | --- | --- |
| Devir | | | 0,00 |
| Satış `2026-00001` | 20.000,00 | | 20.000,00 |
| Düzeltme (fiş iptali) | | 20.000,00 | 0,00 |
| Satış `2026-00002` | 16.256,70 | | 16.256,70 |
| Satış `2026-00003` | 1.105,65 | | 17.362,35 |
| Düzeltme | | 1.105,65 | 16.256,70 |
| Tahsilat | | 100.000,00 | **−83.743,30** |

`0 + 37.362,35 − 121.105,65 = −83.743,30`. The page closes, which is the whole point of printing it:
the customer checks it by hand. Negative means the tenant owes — they paid in more than they owed.

The gram page, for the same customer, is a different document. Fiş `2026-00004` left its residual in
fine gold, so it appears here and nowhere on the page above:

| Movement | Borç | Alacak | Balance |
| --- | --- | --- | --- |
| Devir | | | 0,00 gr |
| Satış `2026-00004` | 4,58 gr | | **4,58 gr** |

Two closing balances, opposite directions, and neither is convertible into the other without a rate
nobody has agreed. That is why `Unit` is a required parameter and not a filter.

---

## Things that will bite

- **The 360 trade figures read off `SaleDocument`, never off the ledger.** Ledger `Sale` entries are
  only what went *on account*, so counting those showed a cash-paying customer as never having bought
  anything. `TotalPurchases` sums across currencies — a rough figure; `PureGoldGramsBought` is the one
  a jeweler reads.
- **A non-nullable value type on an `[AsParameters]` query record is required by minimal-API
  binding** — the request is rejected with 400 before any property initialiser runs. Make such a
  filter nullable and default it in the handler.
- **`HasDefaultValue(true)` on a `bool` makes `false` the sentinel**, so EF drops it from the INSERT
  and the row can never be created with the non-default value. The C# initializer carries the default
  instead — the same rule `TenantSettingsConfiguration` records for `AllowPublicProducts`.
- **The account relationship is `Restrict`, not `Cascade`.** Deleting a customer must not be able to
  take the ledger that explains their balance with it.
- **Deleting a card closes its account, and a closed account takes no reversal.** A card goes only at a
  zero balance (`Counterparty.Delete.HasOpenBalance`), and `DeleteCounterpartyCommand` then calls
  `CurrentAccount.Close()`. Cancelling an old fiş or stock purchase afterwards would post its reversal
  onto a card no screen can open — so `LedgerPosting.ReverseAsync` refuses an account that is closed or
  whose card is gone with 409 `CurrentAccount.Reversal.AccountClosed`, and the cancellation rolls back
  whole. The card is asked as well as the flag: a card deleted before the delete closed accounts left its
  account open. The balance list and its totals both narrow through the live cards (`BalanceFilters`), so
  a balance stranded there by older data is in neither, and the totals still add up the rows.
- **`CounterpartyTagLink` carries the tenant of both ends.** Its `TenantId` is held by the pair
  `(TenantId, CounterpartyId)` to the card and `(TenantId, CounterpartyTagId)` to the tag, so a tag cannot
  be put on another tenant's card. The relationships are optional at the model level because both ends
  carry the soft-delete filter and the link does not, as `TransferRequestItem` is to its request.
- **`CounterpartyMeasurement` is unique on `(CounterpartyId, MeasurementType)`.** A second ring size is a
  correction, not a new fact — the write is keyed by kind for that reason.
- **Nothing in this module is cached.** Every customer list, balance, statement and movement carries
  live figures that each counter collection changes, and the tag list carries a count that a card
  deleted or tagged a minute ago moves. `CacheTags` deliberately has **no** `Customers`,
  `CurrentAccounts` or `CounterpartyTags` constant: one that nothing invalidates is an invitation to
  cache the wrong thing later.
- **A tag is carried by cards, never by join rows.** A deleted card keeps its `CounterpartyTagLink` rows,
  so the tag's count and the guard on deleting it ask the *cards* (`GetCounterpartyTagsQuery`,
  `DeleteCounterpartyTagCommand`). Counting the rows leaves a tag held by nothing anyone can open,
  and so never deletable. The count is read through `CounterpartyAccess`: a seller's leaves the suppliers' cards out.

---

## Where things live

| Concern | Where |
| --- | --- |
| Entities, sign convention, ageing, statement, date window, phone rule | `Domain/Counterparties/`, `Domain/CurrentAccounts/` |
| Handlers, DTOs, validators | `Application/Counterparties/`, `Application/CounterpartyTags/`, `Application/CurrentAccounts/` |
| Routes and policies | `Api/Endpoints/Counterparties.cs`, `CounterpartyTags.cs`, `CurrentAccounts.cs` |
| Screens | `angular/src/app/features/counterparties/` |
| Tests | `Tests/Counterparties/`, `Tests/CurrentAccounts/` |

`CounterpartyTagAssignment.ApplyAsync` is the **single writer** for which tags sit on a customer — three
screens set them, and a second copy would be the one that forgot to check the tags belong to the
tenant. `null` means "leave them alone"; an empty list means "remove all". `CounterpartyCardRules` shares
one set of field rules between the create and edit validators, with lengths mirroring the EF
configuration.

### Mobile-first, on these screens

The rules are in `.claude/rules/frontend.md`; what applying them decided here:

- **The customer and balance lists render cards on a phone and a table on a desk**, keyed on the
  viewport rather than a preference toggle. `withInfiniteScroll(() => nav.isMobile())` accumulates on
  the phone and pages on the desk.
- **`counterparty-detail` pins its one action to the viewport.** Recording a collection is why the screen
  is opened; a button under a page that long is one nobody reaches.
- **Tab panels are switched, not stacked** — each owns a resource, so keeping the inactive ones
  unmounted is what stops opening a card from firing every tab's queries.
- **Only non-empty ageing buckets are printed on the phone card.** Four zeros is noise; the number
  that matters is whatever sits in the oldest column.
