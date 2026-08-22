# Vault & Cash System

**Last Updated**: August 23, 2026

The drawers — kasa, depo, çekmece — that hold the unbarcoded valuables a jeweler's counter trades in,
and the immutable history that explains what is in them.

> For `ValuableRef`, the coin catalog and the fineness arithmetic, see
> [VALUABLES-AND-VALUATION.md](VALUABLES-AND-VALUATION.md).

---

## Table of Contents

1. [How the parts fit](#how-the-parts-fit)
2. [Authorization is a row, not a claim](#authorization-is-a-row-not-a-claim)
3. [The drawer's invariant](#the-drawers-invariant)
4. [The Ledger](#the-ledger)
5. [What totals and what does not](#what-totals-and-what-does-not)
6. [Things that will bite](#things-that-will-bite)
7. [Where things live](#where-things-live)

---

## How the parts fit

A shop runs several drawers inside one store — the sales call describes seven, each with a till two or
three sellers share. A drawer holds cash, minted coins, scrap and bullion: things that are counted,
weighed or tallied, and that have no barcode.

**Barcoded stock is not in a drawer.** A `Product` belongs to its `Store` and moves by
`TransferRequest`. That split is what lets vaults exist at all without disturbing the transfer and
inventory flows.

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

Deliberately not built yet: transfers between drawers, day-open/close counts, and the sale document
whose tenders and items will post here. `VaultMovementType` and `VaultSourceKind` already name all
three, so those phases add handlers rather than reshaping the ledger.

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
- **Nothing here is cached except the coin catalog** (`CacheTags.GoldCoins`). Every drawer figure
  changes with each collection, sale and transfer, and one that is thirty seconds stale is one a seller
  will act on.

---

## Where things live

| Concern | Where |
| --- | --- |
| Entities, sign convention, the negative guard, drawer totals | `Domain/Vaults/` |
| The authorization rule, handlers, DTOs | `Application/Vaults/` (`Common/VaultAccess.cs` first) |
| Routes and policies | `Api/Endpoints/Vaults.cs` |
| Screens | `angular/src/app/features/vaults/` |
| Tests | `Tests/Vaults/` |

The endpoint policies decide only which **kind** of operation a role may attempt; which drawer it
reaches is `VaultAccess`, in the handler. Opening, closing and staffing a drawer is `TenantAdmin`;
reading one and recording movements against it is open to any tenant role, because the seller at the
counter is usually `StoreStaff` and a flow the person doing the job cannot complete is a broken flow.

**The drawer screen renders the same cards at every width.** Not a mobile fallback: a drawer's
contents are a handful of unlike rows — pieces, grams, lira — and a table of them needs a column per
unit with one number in each. Directions print as a signed quantity rather than a word, because the
movement type already names the direction for every type but a count adjustment, and colour alone
never carries meaning.
