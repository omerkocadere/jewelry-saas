# Roles, and what each may see

Four roles, and three different questions the code asks about them. Getting the wrong question is the
failure this file exists to prevent — it has happened three times, and each time the code compiled,
the screens drew, and nothing failed until somebody looked.

> Role constants: `Domain/Common/Roles.cs`, mirrored in `core/constants/app-roles.ts`.
> Endpoint policies: the table in `.claude/rules/backend.md`.

## The four roles

| Role | Is | Scope |
| --- | --- | --- |
| `SuperAdmin` | the platform's own operator | every tenant; **`TenantId` is null** |
| `TenantAdmin` | the tenant's owner | the whole tenant |
| `StockOfficer` | whoever puts stock on the shelf | one store |
| `StoreStaff` | the seller at the counter | one store: its kasa, and the drawers assigned to them |

## The three questions

**Never ask "is this an admin" and hope it lines up.** Pick the question the code is actually asking:

| Question | Ask | Where it applies |
| --- | --- | --- |
| May they **see what a piece cost**? | `CanSeeProductCost` | workmanship, margin, fixed cost, and the has figures derived from them; a wholesaler's or a workshop's card and everything on its account |
| May they **see what the tenant made**? | `CanSeeEarnings` | a fiş's profit and every leg's has value (fiş, fiş list, Kasa Hareketleri), the day summary's has figures, a customer's has bought, the profit report |
| Do they **reach the whole tenant**, or overrule someone? | `IsAnyAdmin` | store scope, drawer access, cancelling another person's transfer |

The first two are named on `ICurrentUser` and mirrored on `SessionStore` name for name. The third stays
a plain role test, because there the question really is whether the person is an admin.

**What is at the bank is gated by the data, not by a fourth question.** A bank account is a vault with
no store, so every narrowing written as `StoreId == mine` drops it and `VaultUser` never names one —
which leaves it visible to exactly the people who have no store, meaning admins. Naming an account as
where money landed — a card settling, a havale against a customer's debt — is a different act and
stays open to every tenant role: the seller picks the account, and picking one tells them nothing
about what is in it. The two questions are two endpoints rather than one payload that varies by role —
`GET /api/BankAccounts` is the picker and carries names and IBANs, never a figure;
`GET /api/BankAccounts/balances` is the owner's and carries the figures.

**`CanSeeProductCost` is wider than the admins, and has to be.** A stock officer *types* the
workmanship and the margin in when they add a piece. Gating it on `IsAnyAdmin` hid nothing from them
and wiped both fields on their next save, because the edit form loads what it will save.

**`CanSeeEarnings` is narrower.** Knowing what a piece cost is part of putting it on the shelf. Knowing
what the tenant earned on it is not part of any job but the owner's.

> `CanManageStore` (and `canManageStore`, `CanManageStorePolicy`) look like these and are neither:
> they mirror the *write* policy and exclude `SuperAdmin`, who does see costs. Do not reach for them to
> hide a figure — the backend one exists for a handler whose endpoint admits the counter but refuses
> part of the request to it.

## Traps

**Ownership is not a role.** `isOwner` on the scan path means "from this tenant", which every seller
passes. It answers what a *stranger* may see — the barcode, the sale block, the name of whoever rang
it up — and has never been the right test for money.

**A partial redaction is no redaction.** A field is confidential if the cost can be rebuilt from it.
`(Workmanship + Fineness) × NetWeight` *is* the cost, and the product screen prints that subtraction.
Nulling the cost and leaving the workmanship redacts nothing.

**Nor is a withheld column one the role may sort by.** An order ranks the rows by it, and a comparison in
the sort text reads the figure out. A list offers each caller only the columns they may read
(`QueryParamsBase.SortableBy` — the product list adds the margin for `CanSeeProductCost` alone), and
`SortValidationBehaviour` refuses every other order.
`ProductConfidentiality` holds that list for a piece **and for the Mağaza Mevcudu screen**
(`CanSeeProductCost`, both in `Application/Confidentiality/`) and `EarningsConfidentiality` for
everything `CanSeeEarnings` hides — a fiş's profit rows and every leg's
has value, wherever that fiş is shown whole: its own detail, the fiş list, and a drawer's Kasa
Hareketleri, which reads a fiş from its document rather than from the drawer's own movements. A
drawer movement itself carries nothing to redact — it is a bare quantity, never a price or a cost.
For both, handlers build in full and hand the DTO over; none decides inline. Which *cards* a reader
sees is a third rule, narrowed in the query — `CounterpartyAccess` (`Application/Counterparties/Common/`). A test enumerates each shape
against a seller allow-list, so a new money field fails rather than ships. A has figure is caught by
the same rule as the money it came from: a fiş's profit is nothing but the difference of its legs'
has values, so leaving those standing would leave the profit one subtraction away.

**For most fişler that redaction is an honest UI, not the real boundary.** A seller who cannot see a
fiş's profit can still rebuild it for a sarrafiye, hurda or money-only fiş: a coin's nominal has is the
catalog figure unless the tenant overrode it, hurda is weighed at its hallmark unless the tenant overrode
that, money converts at a rate every screen of the tenant prints, and the Kasa screen shows every role a
drawer's has totals. The trade reads those margins off its own price board anyway — the owner chose to
accept that rather than hide more of the screen. Every çarpan the tenant *has* set narrows this by
accident rather than by design, so none of it is a boundary to lean on: a seller who cannot guess a
hallmark's çarpan cannot rebuild that leg, but they were never meant to be stopped by arithmetic. **On a fiş, the one figure that is a real boundary is a barcoded piece's `Workmanship`**:
`ProductConfidentiality` withholds it from `StoreStaff` — along with `SoldFineValue`, the has a sale
sealed, which divided by the weight and the hallmark the same card shows would hand the işçilik
straight back — so a seller cannot rebuild the has of a piece off the shelf from the fiş, the day
summary, the sold card or the customer card the way they can for everything else on it. A `StockOfficer` sees the product card, so from that role even this is an honest UI rather than
a real one. The other real boundary is not a figure but a card: a wholesaler's or a workshop's card,
its account and the purchases behind it are not served to `StoreStaff` at all — see
[STOCK-PURCHASES.md](../pos/STOCK-PURCHASES.md).

**One answer the till still gives about a cost, by design.** Staff are refused a price below a piece's
cost (`SalePolicy`; [POS-SALES-SYSTEM.md](../pos/POS-SALES-SYSTEM.md) → What a seller may agree to). When
the tenant's latitude is wider than a piece's margin — latitude > margin ÷ (1 + margin), or any latitude on
a zero-margin piece — the floor sits under the cost, and that refusal says "the cost is above this price",
a figure the floor did not already give. It cannot be probed for free: the price is judged after every
other refusal the fiş can meet, so a price that passes is a completed sale. The cost can be narrowed only
from below, one refusal at a time, and pinned only by selling the piece at or above it, on a fiş under
the seller's name that the owner reads. The rule is kept because the alternative, staff selling under
cost, is the loss the red line exists to stop; a tenant that wants `Workmanship` sealed against even this
keeps its latitude under its thinnest margin.

**A withheld total gives back the half you hid.** Mağaza Mevcudu prints "Has Altın" as the drawers plus the
shelves, and only the shelf half is a cost — a shelf piece's has spends its işçilik, a drawer's hurda and
sarrafiye carry none. Withholding the shelf figure and leaving the total is one subtraction from
withholding nothing, so `ProductConfidentiality.Redact(AssetsDto, …)` takes the total with it: the shelf's
has, every hallmark row's has, what fixed-cost stock cost, and the headline. What stays is what the tenant
*holds* — drawer rows at their physical metal, hallmark rows with their piece counts and grams, the
unfinished-card count, the watch count — none of which recovers a per-piece işçilik. Before withholding one
addend, check what is left of the sum.

**A withheld figure is `null`, never nought.** Nought is a number a tenant with stock is never at, stated as
if it were true, and a template that prints `0,00` for a redaction is the dishonest half of an honest
gate. `EarningsConfidentiality` empties a list for the same reason rather than filling it with zeros.

**A gate tighter than the write path destroys data.** Any form that loads what it will save must
receive every field it can write. Before hiding a field, ask who fills it in.

**The screen is not the boundary.** Hiding a column is an honest UI and nothing more — the payload is
one fetch away in any browser. Verify by logging in as the role and reading the endpoint; the three
test accounts in `.claude/CLAUDE.md` exist for exactly this.

**An empty control is its own announcement.** A column whose cells are always blank tells the reader
there is something here they are not shown. Withhold the control, not just the value.

## Store scope is not a role check

`StockOfficer` and `StoreStaff` are store-bound, and **the tenant filter does not narrow to a store**.
A handler that forgets this returns every branch's data to a one-branch user — and it is a silent
`Where` that is missing, not an exception. The rule and the reference fix live in
`.claude/rules/backend.md`.

## Deliberately not built

**No permission strings, no per-user grants.** Four roles, and the frontend mirrors exactly what the
backend enforces. A permission system would put the two out of step the first time one was added on
only one side.
