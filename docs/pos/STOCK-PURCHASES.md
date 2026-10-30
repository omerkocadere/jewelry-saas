# Stock Purchases

**Last Updated**: October 6, 2026

Goods bought by weight from a workshop or a wholesaler (mal alış): what lands in a drawer, what the
supplier is owed for it, and how a piece labelled out of those goods keeps the two honest.

> The drawer and its ledger: [VAULT-CASH-SYSTEM.md](VAULT-CASH-SYSTEM.md) · the card and its account:
> [COUNTERPARTY-CURRENT-ACCOUNT.md](COUNTERPARTY-CURRENT-ACCOUNT.md) · valuable kinds and has:
> [VALUABLES-AND-VALUATION.md](VALUABLES-AND-VALUATION.md) · who sees cost:
> [ROLES-AND-VISIBILITY.md](../auth/ROLES-AND-VISIBILITY.md)

---

## How the parts fit

**A purchase is a quantity and a debt, and nothing else.** A line is a hallmark, a weight and the
labour it was bought at. Recording it does two things in one transaction: the grams go into a drawer
as unbarcoded jewellery (`ValuableKind.GoldJewelry`), and the supplier's current account is debited —
one ledger entry per unit. There is no stock cost anywhere: see [Not built](#not-built).

**The supplier is a customer card with a role**, not an entity of its own. `CounterpartyRole` says
whether the tenant sells to a card or buys from it; the account behind it is the same multi-unit ledger,
so a firm the tenant both buys from and sells to nets on one balance.

**Labelling takes the weight back out.** A piece created with `SourceVaultId` removes its net weight
from that drawer's unbarcoded goods, at its own hallmark, in the transaction that creates it. So "how
much of the delivery is still unlabelled" is simply the drawer's balance, and a drawer count weighs it
like anything else there.

**General stock is two halves that are never one row.** Labelled pieces are `Product`s on a store's
shelf; unlabelled goods are grams in a drawer. The Mağaza Mevcudu screen shows both and adds neither to the
other's count.

**Paying a supplier needs nothing new.** Money goes out as a cari `Payment`, which moves a drawer.
Metal goes out on a fiş rung to the supplier's card — gram altın as an item line (24K, the one gold a fiş hands out), the residual carried
in has — which lands on the same account with the opposite sign. A seller who reaches that drawer
reads the fiş, without the supplier's name on it.

---

## Invariants

- **No rate, anywhere.** The metal is owed in has: grams × the hallmark's fineness. Labour quoted in
  milyem is has too; labour quoted in money is owed in that money. Nothing is converted into anything,
  so a purchase asks for no rate and carries no rate lock.
- **Has is one debt.** The metal of every line and every milyem labour post as a single has entry;
  each currency of money labour posts as its own. The ledger never nets across units.
- **What a purchase came to and where the supplier stands are two facts, shown apart.** A payment lands
  on the account and is matched to no purchase, so the purchase's amount (`Debts`) is fixed at the
  purchase and never moves, while the supplier's open balances (`CounterpartyBalances`, read from the
  account in one batch per page, never derived from the purchase) are the account's. The list and the
  purchase's page head the first "amount", never "debt" — a "debt" on a paid purchase is a claim the
  ledger does not make — and print the second in words and colour (`app-counterparty-standing`).
- **Lines keep the milligram, the account is debited to the centigram** — the ledger's own two
  decimals, rounded once in the fold that adds the debt up (`StockPurchaseDebt.Of`), the only place
  it is added up.
- **Unbarcoded jewellery counts at its hallmark in full**, with no tenant row to overrule it: the tenant
  sets a çarpan for what it trades over the counter, and these goods are not traded there.
- **A delivery line is never 24 ayar** (`KaratFineness.AlloyedGoldKarats`): gold that pure is gram
  altın, which is held as `Gold`, not labelled out as a piece.
- **It goes on no fiş, on either side, and cannot be quoted** (`IsOnTheCounter`). A fiş that took it
  would print a profit with no labour in it.
- **A purchase is never edited.** Cancelling reverses the drawer and the account in their own blocks,
  and is refused once the drawer no longer holds the goods — labelled, moved or taken out since — or
  once the supplier's card has been deleted, which closed its account
  (`CurrentAccount.Reversal.AccountClosed`; see `COUNTERPARTY-CURRENT-ACCOUNT.md` → Things that will bite).
- **A purchase is dated now or earlier, never ahead** (`StockPurchase.OccurredAt.InFuture`, five
  minutes' slack for a phone's clock; the dialog's calendar stops at today). Dated tomorrow, it would
  sit on the statement and the drawer's history after movements that came later, and its
  cancellation — stamped now — would sort before it.
- **A purchase names a supplier's card only.** That is what keeps what the tenant paid off a statement
  the counter can open.

---

## Authorization

The endpoints admit the owner and the stock officer. Which store's purchases an officer reaches, and
which drawer one may fill, are settled in the handlers (`StockPurchaseAccess`, `VaultAccess`).

**The two rules agree: an officer reads and cancels what they may record.** Recording is allowed by
drawer, and an officer may be assigned a drawer in another branch, so `StockPurchaseAccess` admits a
purchase in their own store *or* in any drawer they work (`VaultAccess.Accessible`, inlined as a
subquery). Read by store alone, a purchase recorded into the other branch's kasa answered "not found"
the moment it was saved — and the officer, unable to see or cancel it, recorded the delivery again.

**A supplier's card is a cost.** Its balance and statement are the has and the labour of the goods on
the shelf, so a card whose role is not `Customer` is read only by those who may see product cost.
`CounterpartyAccess` is the single rule, and every handler that reaches a card or its account — by the
card's id, or by a note's, a date's or a ledger entry's — has to ask it; the tenant filter knows nothing
of roles. Out of sight answers *not found*, never *forbidden*.

Two consequences that are easy to undo by accident:

- **The role is the cost-seeing roles' to set**, and a card goods were bought from cannot be turned
  back into a customer: relabelling it would publish its statement.
- **A seller working the drawer still sees the grams arrive.** The drawer's history is theirs to read
  and a movement is a quantity. What they are not given is the purchase behind it — the row has no
  link for them — nor the supplier's name on a payment that left their drawer.

## What a supplier is called

A wholesaler or a workshop is a `Counterparty` like a customer — one card, one account — and is **not a
customer**. On every screen and in every message: *Müşteri* is whom the tenant sells to, *Tedarikçi* (a
*Toptancı* or an *Atölye*) whom it buys from, and *Cari* the word for either — a card, an account, a
balance. In code the word for either is *counterparty*, and `CounterpartyRole.Customer` is the role.

- **A screen that serves one kind is named for it; only one that serves both says "cari".** The card
  list has two doors, `/customers` and `/suppliers`, onto one component: a supplier is never a row of
  the first, and is added only through the second (`features/counterparties/card-kind.ts`). A card
  itself, of either kind, opens under `/counterparties/:id`.
- **A message that can be about either kind names neither**, which is also what keeps a seller from
  learning that a card they were refused is a supplier's.
- **Translation keys follow the same line**: what only customers have (their list's words, their CRM,
  their trade figures) stays `customer.*`; what both kinds share is `counterparty.*`.
- A customer's wording survives in the code only where it means the role — `CounterpartyRole.Customer`,
  the commission a customer bears (`CommissionBearer.Customer`) — or the outside world's own: ikas has
  customers of its own, and the invoice provider's contract names its `Customer`.

---

## Things that will bite

- **Only creation is tied to the drawer.** A weight corrected on the card afterwards, a piece deleted,
  restored or moved to another store: none of them moves the unbarcoded balance. They are corrected on
  the drawer by hand, and the count is what finds them.
- **Labour lives on the purchase and on the account — not on the drawer, and not on the piece.** A
  labelled piece's işçilik is whatever is typed on its card; nothing carries the purchase's rate over.
- **"Eklenen stok" counts barcoded pieces.** Goods bought today appear there on the day they are
  labelled, not the day they arrive.
- **A purchase holds a store, a drawer and a card in place** (restricting foreign keys). SQL tests on
  the shared container that write one must clear it after themselves; their neighbours delete all three
  without knowing a purchase exists. Soft deletes pass: a settled supplier's card can be removed, and
  its purchases keep its name by reading past the filter.
- **A supplier's account is the tenant's, not a store's.** An officer reaches only their own store's
  purchases, but the card's statement lists what every branch bought.
- **A new `ValuableKind` is not finished when it compiles.** The backend's switches fall to runtime
  defaults; what catches a missed one is the tests that walk the enum. Each kind has to be told, in
  turn: its metal, its key and validity, its has per unit, money-or-goods, and whether the counter
  trades it.

---

## Not built

**Stock labour cost.** The system does not know what a gram of its stock cost in labour. Three things
hang on that one mechanism, and none of them exists:

1. a per-hallmark "general stock" row with the average labour of the goods *on hand*;
2. every outflow — a sale, a short count — taking labour off that total at the average;
3. wholesale profit measured against it: `grams × (sale labour − average labour)`.

It is a moving weighted average: a purchase moves it, a sale does not, but a sale lowers both the
grams and the labour total in proportion. It is therefore **not** the average of the purchases, which
parts from it at the first purchase after a sale. Labour stays in the unit it was bought in; its has
equivalent is read at the live price and never stored. The row a wholesaler's own book printed, for a
test that has to reproduce it: 18 ayar, 16.005,57 g → has 12.004,18; labour 74.970,74 USD; average
4,68404 USD/g; has including labour 12.565,36 at 133,59 USD a gram of has.

Purchase lines already carry the labour, so they are its input. A drawer keeps no cost basis, by
decision, so it does not belong on the drawer's balance. Undecided: how milyem labour enters an average
kept in dollars, and whether the average is per store or per tenant.

**Also not built:** selling unbarcoded goods by weight; weighing them inside a shelf count (the drawer
count does it); silver; a hallmark at any milyem but its own; counting a purchase in "Eklenen stok".

---

## Where things live

| What | Where |
| --- | --- |
| The document, its lines, the debt fold | `Domain/StockPurchases/` |
| Record, cancel, list, read | `Application/StockPurchases/` |
| Card role and who may see a card | `Domain/Counterparties/CounterpartyRole.cs` · `Application/Counterparties/Common/CounterpartyAccess.cs` |
| Which kind a card's screens speak for | `src/angular/src/app/features/counterparties/card-kind.ts` |
| Labelling a piece out of a drawer | `Application/Products/Common/UnbarcodedGoods.cs` |
| Screens | `src/angular/src/app/features/stock-purchases/` |
