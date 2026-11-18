# POS & Sales Documents

**Last Updated**: October 3, 2026

The counter document — fiş — that records what a customer took away, what they handed over, and what
was left between the two.

> For the drawers it moves, see [VAULT-CASH-SYSTEM.md](VAULT-CASH-SYSTEM.md).
> For the ledger it posts to, see [COUNTERPARTY-CURRENT-ACCOUNT.md](COUNTERPARTY-CURRENT-ACCOUNT.md).
> For `ValuableRef` and the fineness arithmetic, see
> [VALUABLES-AND-VALUATION.md](VALUABLES-AND-VALUATION.md).
> For goods bought by weight from a supplier, which is not a fiş, see
> [STOCK-PURCHASES.md](STOCK-PURCHASES.md).
> For the invoice engine a fiş's invoice goes through — modes, the live lock, what is stored — see
> [IKAS-INTEGRATION.md § Phase 2](../marketplace/IKAS-INTEGRATION.md#phase-2--payflex-e-invoicing).

---

## Table of Contents

1. [One shape for sale, purchase and both](#one-shape-for-sale-purchase-and-both)
2. [The balance invariant](#the-balance-invariant)
3. [Two axes on a tender](#two-axes-on-a-tender)
4. [Both baskets ask the same question the same way](#both-baskets-ask-the-same-question-the-same-way)
5. [What a completed document writes](#what-a-completed-document-writes)
6. [Cancelling reverses, never deletes](#cancelling-reverses-never-deletes)
7. [What a fiş earned](#what-a-fiş-earned)
8. [What a seller may agree to](#what-a-seller-may-agree-to)
9. [Money & metal invariants](#money--metal-invariants)
10. [Invoicing a fiş](#invoicing-a-fiş)
11. [Things that will bite](#things-that-will-bite)
12. [Where things live](#where-things-live)

---

## One shape for sale, purchase and both

A jeweler's counter does not separate buying from selling. *"100.000'lik seti aldı, 30.000'lik hurda
verdi, 50.000 nakit verdi"* is one conversation, so it is one `SaleDocument`: `Items` are what the
customer took, `Tenders` are what they handed over.

Two entities instead of one would compute the residual twice, from two sides, and the two answers
would eventually disagree.

**A document has no type, and deliberately not.** `SaleDocumentKind` — satış / alım / karma, derived
from "are there items" and "is any tender metal" — drove nothing, and could not be right anyway:
**paying a customer for their hurda puts a cash line in the items basket**, because that is how money
leaves the drawer, so every purchase read as items *and* a valuable tender and was stamped `Mixed`.
Which way the goods went is `ItemsTotal`, `TendersTotal` and the residual — the document's own
arithmetic rather than a stored guess about it.

**There is no `Draft` status and no `Returned` status.** The basket lives on the seller's phone until
they hit "fişi tamamla" — a half-written document on the server would be a drawer movement nobody can
explain if the tab closes. A return is its own document, with its own date, drawer and metal; folding
it into a status would restate the original's totals and lose what actually came back.

---

## The balance invariant

Everything the document asserts about money is one subtraction, and it lives in exactly one place —
`SaleTotals`:

```csharp
public decimal CurrentAccountAmount => ItemsTotal - TendersTotal;
```

**Positive means the customer owes.** The same convention as the current-account ledger, deliberately,
because that is where the number goes. A flipped sign does not fail — it reverses a debt, the tenant
chases someone it owes money to, and nothing downstream can catch it, because a reversed balance is a
perfectly valid number.

Two refusals follow from it:

- **`CurrentAccountAmount ≠ 0` requires a customer.** Veresiye with nobody's name on it is a debt the
  tenant cannot collect. `SaleErrors.CounterpartyRequiredForCredit` (400); `SaleDocument.Complete` throws if
  a second caller ever skips the handler.
- **A document with no lines at all is not a document.** `SaleErrors.Empty` (400). Tenders with no
  items is an ordinary purchase and items with no tenders an ordinary veresiye; only an empty basket
  is refused.

The totals are **stored, not recomputed on read**. They are what the two parties agreed — a negotiated
coin price, an agreed dollar rate — and no later change to a price list may restate a closed fiş. The
frontend's `SaleDraft` mirrors the same arithmetic and the same rounding, so the number under the
seller's thumb is the number the server will compute.

**A residual can be carried in grams instead of money.** `CurrentAccountUnit` on the document says
which, and it is a choice the seller makes out loud — "kalan 20 gram olsun" — never inferred from the
basket. Gold moves, and which side of the counter that exposure lands on is precisely what the two of
them are agreeing; a fiş full of gold may still be settled in lira. `LedgerResidual` carries the
decision and the converted figure together so a unit and an amount cannot travel apart and disagree.

`CurrentAccountAmount` stays money whatever the debt is carried in — it is the balance invariant, and
`ItemsTotal − TendersTotal` has to keep adding up on the copy the customer walks out with.
`CurrentAccountUnitAmount` is what the ledger was actually debited, and `CurrentAccountRate` is the
fine-gram price it was converted at. **The rate is snapshotted, not re-derived**: once converted the
debt *is* grams, and recomputing it against tomorrow's rate would restate what the two parties settled.

Three refusals guard it: a residual in a *third* currency (`SaleErrors.ResidualCurrencyMismatch` —
that needs a second rate and the document's own totals would stop explaining the entry beside them),
a metal residual with no rate in hand (fatal, unlike a line price the seller can simply type), and a
register chosen on a fiş that settles to zero.

---

## Two axes on a tender

`TenderKind` is the instrument the seller pressed; the `ValuableRef` columns are what it is made of.
They are not the same question, and the difference is load-bearing.

**A card or a transfer lands in the account it names, never in the çekmece.** Booking either as drawer
cash would inflate the expected morning count by exactly the card total.
`TenderKindExtensions.SettlesAtABank` is the rule, and the posting loop reads it as
`SettlementVaultId ?? request.VaultId`.

**The account is a `Vault`, so that money is a holding like any other** — same balance rule, same
never-negative guard, as the till's lira. It reached no ledger at all until it was, which meant a tenant
taking half its turnover on card had no screen that could say what it held there. The per-instrument
totals still come off the documents rather than off those balances: a balance answers what is held, and
the takings question is what came in today, per fiş — which is why `SaleDocuments` carries an index on
`(VaultId, OccurredAt)`.

**The quantity posted is `SettledQuantity`, not `Quantity`.** A money tender's quantity is the goods
figure the seller typed; on a store-borne card the bank deposits less than that by its cut. Posting the
typed figure grows the balance by money that never arrived *and* books those lira at the cost of the
smaller sum, quietly improving the average every payout is measured against.

**Two queries produce them, and both fold through `TenderBreakdown`.** `GetSalesSummaryQuery` answers
for a period and one drawer or one store; `GetVaultRailTakingsQuery` answers today for every drawer at once, so the
drawer list asks once rather than once per card. The fold is shared because a day that read two ways on
two screens is a day nobody can reconcile.

## A period is split by substance before direction

**Money and goods are separated first; what came in and what went out only after that.** The two sides
of a fiş are what the drawer gave and what it took, and a purchase fills them the other way round from
a sale — so a total per side holds a sale and a purchase at once, and lira added to metal. Reported
that way, a day of one ring sold for ₺42.000 and one hurda bought for ₺60.000 came back as ₺102.000 of
sales against ₺102.000 of takings. `SaleFlow` holds the split and `GoodsKind` is its vocabulary: the
`ValuableKind` enum cannot be it, because it carries `Cash` and has no member for a barcoded piece.

**Cash counted out for a hurda is money paid, never a sale.** It is an item line like any other, and
the only thing that tells it apart is its `ValuableKind`. The same line also broke the target
comparison — see *What a fiş earned*.

**One currency narrowing covers every figure the summary returns, grams included.** The gram figures
used to span every document while the money did not, so a row's two numbers could be counted over
different sets of fişler with nothing saying so. `OtherCurrencyDocumentCount` is the remainder the
screen states instead.

**Both of them name the account instead.** `SettlesAtABank` covers card as well as havale. Without it
a day's POS takings could not be tied to the statement that pays for them, and the counter had no way
to know which terminal's commission sheet to read. Its twin `MovesTheDrawer` is gone: it asked whether
the morning count finds the money, every caller was asking whether it touches a holding the tenant
measures, and the two agreed only while an account had no balance.

**There is no `CurrentAccount` tender.** What the customer still owes is the residual, computed. A line
for it would let one document state the same debt twice and still balance.

**A card settles the fiş at what the seller typed, whoever bears the fee.**
`SaleDocumentTender.SettleCard`:

```
Net        = Charged × (1 − rate)   — whoever bears it, no exceptions
LineAmount = Net                    — a fiş is settled by money the tenant has
```

**The seller types the goods price either way; the bearer decides what the terminal is given.**
Customer bears: the terminal is given more, the deposit lands on the goods price, the fiş closes. Tenant
bears: the terminal is given the goods price, the deposit is short by the cut, and **the fiş stands
open by it** — which the counter takes in cash. That is not a workaround but the trade's own practice
and what the law leaves: 5464/17 forbids charging the cardholder a commission or anything under a
similar name, so the difference is collected off the slip.

> It closed on the charge until a ₺500 cash handover against a ₺500 card slip made the hole plain: the
> drawer was nine lira short and every figure on the document read square, with no ring in the
> transaction and so no margin for the fee to hide inside. The objection that had kept it there —
> that a shortfall names a customer as owing money they have already paid, and refuses the sale when
> there is no customer to carry it — assumed the gap was a surprise. It is the seller's own choice of
> bearer, made in front of the customer, settled at the counter or not at all.

**Grossing up divides.** The bank takes its cut of what the terminal was given, so `goods × (1 + rate)`
leaves the tenant short by the commission on the commission — 62 kuruş on 1.000 TL at 2,5%, in the one
case whose whole point is that the customer is paying it. `cardSettlement` in `sale-draft.ts` is the
Angular twin, and both sides are pinned to the same figures.

**`ChargedAmount` is stored rather than re-derived**: `GetSalesSummaryQuery` sums it in SQL, and it is
the only figure that reconciles against the bank's POS statement. The usual objection to a stored
derivation does not apply: the rate is frozen on the row, so the inputs cannot move under it.
`Charged − Net` **is** the bank's cut on every card, whoever bore it.

**The takings carry all three figures, per instrument and per bank account.** `TenderTotalDto` and
`TenderBankTotalDto` hold `Amount` (what the fişler settled), `Charged` (what the POS statement will
say) and `Net` (what the bank deposited). No two of them imply the third: a customer-borne card
separates the first two and leaves the last two equal, and a store-borne one does the reverse — so a
row carrying only two answers one of those questions with silence, and which one depends on a bearer
no total carries. What the tenant bore is `Amount − Net`, because the customer-borne rows contribute
zero to it; the subtraction picks out the store-borne ones without the bearer having to survive the
grouping, per bank as readily as per period. `SalesSummaryDto.CommissionBorne` is that same
subtraction folded over the rows the screen draws, stated by the server so the headline and the
breakdown beneath it cannot drift apart.

> `Net` was briefly dropped from these two DTOs on the reasoning that three near-identical money
> fields per row make every future report author guess which was meant. The instinct was right and the
> choice was not: `Net` is the one of the three that nothing else implies, while the "commission
> borne" column that replaced it is exactly `Amount − Net` on every row that can exist. The
> irreplaceable figure is back and the derivable one is not.

**`NetAmount` is what a card settles the fiş by**, and equals `LineAmount` on everything else and on a
customer-borne card. A closed document is never rewritten — its totals and its
cari postings are what the two sides agreed at the time.

**A card or havale line never folds into an identical one.** Each has a counterpart on the bank's own
statement, and a customer paying 50.000 in two 25.000 swipes because the card will not take it at once
is two of them; folding would make the per-bank breakdown report one transaction where the bank
reports two. Cash and metal do fold — see `coalesce` in `sale-draft.ts`.

**The rate is a setting; the bearer is not.** `CardCommissionRate` holds what each terminal charges per
instalment run and pre-fills the line, and the sheet doubles as the list of runs the counter offers —
**plus the single charge, offered against every sheet whether or not it is listed.** Tek çekim is the
absence of an instalment plan, so nobody filling in a table of instalment rates enters a row for it,
and a sheet read as the whole menu took the commonest card sale off the screen. Who bears the fee stays
a per-sale negotiation — see `CommissionBearer`.

**The unit price is the negotiated number.** A live rate pre-fills it and nothing more: *"sana doları
41'den alayım"* is the whole reason the column exists. `RateUsed` records the market rate beside it and
is **fetched by the handler, never accepted from the client** — a client-supplied rate is a record of
what the tenant was told it was quoted. A rate-feed failure is swallowed to `null`: the price was
negotiated, and a feed being down must not stop a sale.

---

## Both baskets ask the same question the same way

The two baskets are the same list of substances read in two directions, so they share their
vocabulary, their buttons and their pricing:

- **One grid, one tray** (`CounterTray`) — a kind button opens a tray of that kind's tiles under the
  grid, and a tap adds the line: a coin per tap, a weight or an amount typed in the box a tile opens.
  No dialog, and the basket stays on screen. The giving side offers `GIVEN_VALUABLE_KINDS`, the taking
  side every `ValuableKind` the counter trades (all but `GoldJewelry`, which no `TenderKind` is made
  of) plus the two payment rails (Kart, Havale) **after** them; a rail opens its
  dialog instead of a tray — and takes no rate lock doing it: money in the fiş's own currency has no
  price to ask. Saved as the basket's first line, it is what the basket takes its own lock for, as
  the line lands. Turned to another currency while it is open over an empty basket, it asks for a
  lock of its own — a dialog there is never shown one that was left behind; under lines it asks for
  nothing and is shown the basket's own (`SaleDraft.lineLock`; `VALUABLES-AND-VALUATION.md` § 3c).
  The drawer dialogs (movement, transfer, count line) use the same `KindButtons` and palette, so a
  valuable is picked one way everywhere.
- **The fiş follows the width, the tiles never move.** The trays only add; both baskets' lines are
  always read together in the fiş. A phone shows one tray at a time behind a switch with the fiş under
  it, and folds the settlement into a bar at the bottom; from `lg` both trays are on screen and the
  fiş — both baskets' lines, the settlement, the button — is a column pinned beside them, one window
  tall. Lines never go above a tray: each new one would push the tiles down under a thumb mid-tap. For
  the same reason a changed line is scrolled into view only inside that column
  (`BasketLines.reveal`), never by scrolling the page; a phone confirms it above its bar instead
  (`lastEntered`).
- **One mark per basket** (`BASKET_TONE`) — an arrow for which way the goods move and a decorative
  `category` hue, the same on the tray, its section of the fiş and the phone's switch. Never red or
  green: on this screen those are "Kalan"'s, where they say who owes whom.
- **Gold is taken at any karat and given at 24 ayar only.** `GIVEN_VALUABLE_KINDS` is `VALUABLE_KINDS`
  less GoldJewelry, which goes on no fiş on either side; the giving tray's gold holds the one tile, gram
  altın (`purityOptionsFor(kind, handedOut)`, `GRAM_GOLD_KARAT`). A tenant takes the other karats in to melt
  them and hands them back only as finished pieces, which are barcoded stock — so the server refuses a
  giving line of any other karat (`Valuable.OnlyGramGoldIsHandedOut`, `SaleItemInputValidator`). Gold of
  another karat still leaves a drawer — to a refinery or another branch — as a `Withdrawal` or a
  `TransferOut`, so nothing is trapped. This is the one place the two baskets deliberately differ.
- **One name per substance** (`kindLabelKey`) — a drawer of hurda gümüş cannot be called one thing on
  one side of the counter and another on the other.
- **One shape per substance, one tone per metal** (`kindIcon` + `kindTone`, and the rails' own pair in
  `sale-draft.ts`) — metal by weight is an ingot, so the glyph answers "what is this" and the
  colour answers "which metal". Splitting the glyph instead would claim gold and silver bars are
  different objects; keeping them identical without the tone is what made "Gram Altın" and "Gram
  Gümüş" the same picture. Both are `text-*` classes, so a screen that wants its own colour — the
  movements list paints icons muted — takes the shape and leaves the tone.
- **One price board per side** (`GET /api/Valuations/board`, `injectPriceBoard`) — one unit of every
  valuable a tile can show, through the same `IValuationService` door as the single quote, read on the
  basket's rate lock as a tray of that side opens — once per lock, and never for a lock no tray is
  opened on (`VALUABLES-AND-VALUATION.md` § 3c). Nothing asks it again on a timer: on a lock the answer
  cannot change. A failed board is said in the tray with its retry, never toasted, and asked again
  when the tray is next opened. The line dialogs keep the single quote (`injectValuableQuote`) on the
  same terms: one request per question per lock, and a price that could not be read — its request
  failed, or the lock it would be asked on would not open — is said under the price box, "Fiyat
  alınamadı." with a retry that asks again for whichever it was; never as "Kur yok — fiyatı elle
  girin", which is kept for a server that answered that nothing quotes the valuable.

**A tap never adds a line at zero.** A tile the board has no price for (feed down, unquoted coin) opens
the line dialog already naming that valuable and count (`start`), for the seller to price. A tile
tapped again grows the first per-unit line of that valuable and **keeps the price it was agreed at**
(`SaleDraft.enterItem` / `enterTender`); a `Lot` line is passed over, and counter cash never lands on a
card or wire line. Prices are argued on the row — its pencil reopens the dialog.

**Nor does a scan.** A barcoded piece the basket's lock cannot price (the feed is silent, so the server
answers no price at all — `null`, never a 0 standing in for one) is not put in at ₺0,00, a line that could
be completed with no floor on the server under it. Every refusal of the scan path still comes first
(duplicate, state, store, fiş kind, the held lock); then `SaleDraft.enterPiece` answers `needsPrice` and
`ProductLineDialog` opens on an empty box, with no label and no suggestion. Saved, the piece goes in at
the typed price with `labelPrice: null`; closed, nothing was added. A product line with no label never
takes a price of zero — a labelled piece an owner gives away still may.

**That question takes its turn and keeps it.** The reader is silenced while a dialog is up, but only as a
code is accepted; one already queued or in flight arrives all the same. So a scanned piece is judged only
once no dialog of the till is open — a line dialog or the owner's loss question — against the basket as
it is by then, as if it had just been scanned; and the scan that asks a price does not settle until its
dialog has closed, saved or not, so the scanner's queue holds whatever was swept after it
(`PieceScanFlow`, `whenFalse`). A second piece swept behind an unpriced one used to take the
question's place — the first gone with nothing said — or land in the basket behind it. A basket that is
being sealed takes no piece either: while a fiş is on its way the reader is silent and a piece already on
its way waits exactly as it waits behind a dialog (`PosScreen.takesNoPiece`), to be judged against the
basket there is once the fiş has been answered — it used to land between the command being built and the
basket being reset, and was wiped with the lines that were sold, or sold under a loss question that never
listed it.

**A line carries one price and says which figure it is.** `PriceBasis` is `PerUnit` or `Lot`, and
`LinePricing.Of` derives the other two figures; the client sends the basis and the one number the
seller typed, never both. Sending a rate and a total together would hand the server a contradiction to
police — and no tolerance rule can do it, because under a gram the honest rounding runs the other way
(384,62 over 0,10 g is 3.846,20, not 3.846,15).

> **A `Lot` line's unit price is an explanation and does not multiply back.** 10.000 over 2,60 g is
> 3.846,1538…, printed as 3.846,15; recomputing the total from it is what the basis exists to stop. It
> put 9.999,99 on the fiş and moved the kuruş onto whichever line the basket filled next, so a cash
> line entered as a round 2.000 was written as 2.000,01.

The rule is stated twice — `Domain/Sales/LinePricing.cs` and `priceLine` in `sale-draft.ts` — because
the basket prints its answer a second before the fiş writes its own. Both are pinned against the same
figures, in `LinePricingTests` and `price-line.spec.ts`.

What genuinely differs between the sides: the sell side bounds a line by what the drawer holds, the
buy side carries instalments, whose commission it is, and which account a wire landed in. **Money in
the document's own currency shows no unit price at all** — a lira against a lira has no rate, the field
could only ever read 1,00, and being editable it could book 100 lira of cash as 105. It has no basis
either: there is nothing to choose between.

**The sell side is gated from one source.** `vaultStock(vault, basket)` answers "how much is left" for
the kind buttons, the tray's tiles and amount box, a row's "+", and the dialog's `exceedsVaultStock`
validator alike, so they cannot disagree about the same drawer. It subtracts **what the basket has
already promised** from the balance — three çeyrek in the drawer with two in the basket leaves one, and
checking the raw balance instead re-creates the refusal this exists to prevent.

None of it is the authority: two sellers on one drawer still race, and `InsufficientQuantity` settles
that. And **the buy side is never gated** — what a drawer receives is not bounded by what it holds, so
the taking tray and the tender dialog are given no stock at all.

---

## What a completed document writes

`CompleteSaleDocumentCommand`, steps 1–4 inside one `ExecuteInTransactionAsync`:

1. The document is saved first — its id is what every movement and ledger entry points back at.
2. Each **valuable** item → `VaultMovement` (`SaleItemOut`). Each **product** item → `Product.State =
   Sold` plus the `Sold*` fields.
3. **Every** tender → `VaultMovement` (`SaleTender`) into `SettlementVaultId ?? VaultId`, and its
   balance row, stamped with what it was worth in has — see `docs/pos/VAULT-CASH-SYSTEM.md`.
4. A non-zero residual → `CurrentAccountEntry` (`Sale` when positive, `Purchase` when negative) and its
   balance row, **in the register the seller chose** — see below.

**`Product.Sold*` is a copy, and no figure of sales reads it.** The sales report and its sold-items
list read the goods lines of completed fişler (`SoldLines`), the same documents every other report
here counts. The stamp is what the product screens print — sold, for how much, by whom — and what the
stock report's selling rate counts.

**The sale is reported after the commit, never beside step 2.** `ProductSoldRecorder` carries the
`ProductsSold` counter and the `PROD-SOLD` log line. It runs from `Handle`, outside the transaction, because `ExecuteInTransactionAsync` retries its action: incremented
inside, one sale is counted again for every deadlock retried.

**Fine gold is computed server-side, from `PureMetal.GoldOf`.** A client that could send it could tell
the tenant it received more metal than it did.

**The fiş number is `MERGE … WITH (HOLDLOCK)`**, keyed by tenant and year — the same statement
`ProductCodeCounter` uses. `MAX(DocumentNo) + 1` would hand two sellers the same number in the same
second, and their customer copies would agree with each other and with nothing else. The sequence is
burned whether or not the transaction commits: a gap in fiş numbers is a question a jeweler can answer,
a duplicate is not.

---

## Cancelling reverses, never deletes

`CancelSaleDocumentCommand` writes an opposite for every movement the document produced, and deletes
nothing. A deleted document leaves the drawer holding metal that nothing explains.

**The reversals come from the drawer's own history, not from the document's lines.** A line says what
was agreed; a movement says what actually moved, and only the second has to come back out.

`VaultMovementType.Reversal` is the second type with no natural sign — neither direction is a safe
guess, so the caller says. It is its own type rather than the opposite of the original: reversing a
tender by writing a `SaleItemOut` would put a sale's worth of metal on the day's outgoing total that no
customer ever took. Ledger reversals use `CurrentAccountEntryType.Adjustment`, which is what a
statement should read, with `SourceId` naming the fiş.

**A cancellation can fail with `InsufficientQuantity` (409).** The drawer has already spent what the
fiş put into it. That is not a bug — the tenant settles it with its own movement, because the alternative
is a balance claiming metal that is not there. It is judged on the drawer's net: the reversals go
through `VaultPosting.ApplyAllAsync`, every arrival before any departure.

**It can also fail with `CurrentAccount.Reversal.AccountClosed` (409)** when the fiş posted to a card
that has since been deleted. A card goes only at a zero balance and takes its account with it (closed,
not removed); a reversal posted there would be a debt on a card no screen opens. The ledger's
reversals go through `LedgerPosting.ReverseAsync`, which refuses it, and the whole cancellation rolls
back. An entry the ledger once stored as 0,00 is skipped there rather than failing: there is nothing
in it to undo.

Products go back to `Active` and their `Sold*` fields clear — the mirror of step 2 above. Left out, the
ring stays marked sold on a fiş that no longer exists.

**Cancelling is the only way a fiş's piece returns to the shelf.** "Müsait Yap"
(`MarkAsAvailableCommand`) would otherwise take it back, writing the product row and nothing else — the
ring shelved while the drawer went on holding the money. It refuses a product a completed document
carries and names it
(`Product.SaleCustody.HeldBySaleDocument`, coded for the rule rather than for one of the screens).
The question and the refusal are asked in one place, `ProductSaleLookup.CustodyRefusalAsync`, after
whatever check decides the caller may touch the piece at all — and a cancelled document holds nothing.

---

## What a fiş earned

**One rule: `İşlem kârı = Σ has(giren) − Σ has(çıkan)`** — the has value of everything that arrived
less the has value of everything that left.

**The agreed price is not a term in that difference, but it is not absent from it either.** It reaches
the profit through the legs it produces: raise a ring's price and the customer either hands over more
money — a leg valued in has — or owes more, and a receivable is a leg too. Both raise the profit. What
the rule refuses is the *other* arithmetic, sale price less a carried cost; there is no cost ladder here.
A metal fiş is a barter with prices written on it, so the labels can move together and leave the profit
untouched: a ring at 12.000 against 10.000 of hurda, or at 9.000 against 7.000, is the same chain and
the same banknote crossing the counter either way. Move one label alone and the profit moves with it —
which is exactly what a jeweler means by winning the haggle.

**A fiş is exactly one kind**, decided once over every leg — items, tenders, and the residual if one
is left — and stored on the document (`SaleDocument.Kind`), never re-derived on read:

| Kind | Earns | Settles in |
| --- | --- | --- |
| `Gold` | has altın | cash, card, veresiye — all convert at the has altın rate |
| `Silver` | has gümüş | same, at the has gümüş rate |
| `FixedCost` (watch, accessory) | money, one row per currency its pieces were bought in | money only — no metal tender, no veresiye in grams |

`SaleKinds.Of` refuses a basket that disagrees with itself — gold mixed with silver, a metal mixed with
a fixed-cost piece, a residual left in the wrong register — with `SaleErrors.MixedKinds`, before the
document is written. **A fiş of nothing but banknotes is a gold fiş**: changing money over the counter
is a gold dealer's trade and its margin is has altın.

**Per-leg has value** (`FineValuation`, pure — no rate fetched, no tenant read; every leg of one
document is measured against one `ValuationBoard`, built by `Valuer.DocumentBoardAsync` from the basket's
rate lock — see `VALUABLES-AND-VALUATION.md` § 3c):

| Leg | Has value |
| --- | --- |
| Barcoded product | `(İşçilik + Milyem) × NetGram` — no rate in the expression, gold or silver alike |
| Sarrafiye | Count × the tenant's çarpan for that coin, or the catalog default |
| Gold (hurda, gram altın) | Grams × the tenant's çarpan for that ayar, or the ayar's own milyemi |
| Silver bar (gümüş külçe) | Grams × the tenant's çarpan for 999, or the hallmark itself |
| Cash | Amount ÷ the fiş's own metal rate on the basket's rate lock — has altın (`HAS_ALTIN`/`HAS_USD`/`HAS_EUR`) on a gold fiş and has gümüş (`GUMUS_TL`/`XAG_USD`/`XAG_EUR`) on a silver one. Never the tenant's own has fiyatı, which counts holdings only |
| Card / havale | The same, on the **net** that actually lands (`SettledQuantity`) — the bank's cut lowers the fiş's profit by itself, with nobody folding it in by hand |
| Veresiye residual | Whichever side of the difference the ledger already put it on — a receivable arrives, a payable leaves |

**Every countable leg above is one multiplication: quantity × the tenant's hasa dönüşüm çarpanı for that
valuable.** One name, one table (`ValuationBoard.FineConversions`), and every fallback — the hallmark, the
catalog figure — spent while the board is built. Three families used to reach their multiplier three
different ways here, and the bar reached none at all: it read its hallmark out of `PureMetal` and there
was nowhere for a tenant to say otherwise. A stamped gram altın trades above its metal content, so that
silently handed the premium away on every bar the tenant sold.

**Unvalued is `null`, never zero, and it is contagious.** Sterling, a coin the catalog no longer
carries, or any currency during a feed outage leaves the **whole fiş** uncomputed
(`SaleDocument.IsProfitUncomputed`) rather than reported short by one line — a partial figure printed
as a total is the one number a jeweler would act on and should not. The sale still completes: a price
two people agreed on does not depend on a feed being up.

**A fixed-cost fiş earns money, never has.** `SaleProfitMath.FixedCostProfits` folds each barcoded
line's `Profit` — the sale converted into the piece's own cost currency, less its cost
(`FixedCostProfit.Of`) — by currency, so a basket holding a 100 € watch and a 50 ₺ accessory reports
both and neither converts into the other. Change handed back over the counter settles the sale; it is
not folded in as an expense.

**A cancelled fiş shows no profit on any screen.** The stored `Profits` are frozen at completion and
never rewritten, but the fiş detail, the fiş list and Kasa Hareketleri all check the cancellation first
and print nothing — matching the reports, which count completed fişler only.

**The sales report counts a sold line at the has its fiş sealed** — `SaleDocumentItem.FineValue`, in
the fiş's own register: a ring's `(milyem + işçilik) × net gram`, a çeyrek's has çarpanı.
`Product.SoldFineValue` holds the same figure for a barcoded piece — both come from one call
(`FineValuation.OfProduct` is `ProductCost.FineOf`) — and the report does not read it.

Never recomputed from the card, so an edit to that card cannot restate a closed sale. A line with no
seal is counted, never valued at nought: `SalesReportDto.UnvaluedSaleCount` covers a card nobody
finished — a missing ayar, gram or işçilik — and a coin the catalog no longer carries.

**Neither seal carries a register, so the register is frozen instead.** Both are bare figures and the
report reads `Product.MetalType` live to decide whether a sale counts as has altın or has gümüş, so
`SoldPieceValuationLock` refuses an edit that moves a sold piece's `MetalType` or `PricingMode`
(`Product.SaleCustody.SealedValuationBasis`, the second refusal a sold piece earns beside
`HeldBySaleDocument`). Left open, retyping a sold gold ring as silver printed a has altın sale in the
silver register, and switching it to `FixedCost` took the figure out of both registers while
`UnvaluedSaleCount` still counted the sale as valued — the one loss these reports promise to report. A
register typed wrong is corrected by putting the piece back in stock, which drops the stamp, the seal and
the register together, and selling it again. The store is sealed the same way: the inventory report's
sales rate and the product screens read the card's `StoreId`, so a sold piece cannot be moved to another
store through any door — the form and the bulk move answer `Product.SaleCustody.SealedStore`, a transfer
request and its approval `TransferRequest.Conflict.ProductsSold`.

**Profit is admin-only, and the boundary is a fiş's legs, not a fourth question.** `GetSaleByIdQuery`,
the list and Kasa Hareketleri each pass their built DTO through `EarningsConfidentiality.Redact`, which
withholds `Profits`, `IsProfitUncomputed` and every leg's `FineValue` in one place — a fiş's profit is
nothing but the difference of its legs' has, so leaving the legs standing would leave the profit one
subtraction away. The rates the fiş was sealed at stay for every role: a rate is public on the tenant's
rate bar, a metal leg's `RateUsed` is that same gram rate, and a seller who could not read it could not
date their own fiş. For most fişler that redaction is an honest UI rather than a real boundary — see
[ROLES-AND-VISIBILITY.md](../auth/ROLES-AND-VISIBILITY.md).
A product's cost and the figures it is rebuilt from go through `ProductConfidentiality` (see
PRICING-MODES.md), which is the boundary that is real.

> For what a drawer does with the metal that crosses it, see
> [VAULT-CASH-SYSTEM.md](VAULT-CASH-SYSTEM.md) — a movement carries only a quantity; nothing there is
> valued or costed.

---

## What a seller may agree to

`TenantSettings.SellerLatitudePercent` is one number, symmetric, zero by default: selling, the floor is
the label less it; buying, the ceiling is the tenant's standard plus it. `SalePolicy` judges every line.
A fiş stops at the **first refusal** — a seller fixing one price per attempt has a customer waiting —
but every losing line is gathered, because an owner agreeing to a loss must see all of it or the same
question returns on the next attempt.

**One number because a seller memorises it.** Per-category would have to be looked up, looking up means
printing it, and the screen it would print on is the one a customer can read.

**The floor is worked from the label as printed.** A piece's label is its cost plus the margin, rounded to
the kuruş (`ValuationMath.RoundMoney`) — the figure the product screen and the till print — and
`PriceLines.ForProduct` hands `SalePolicy` that same figure. `SalePolicy.FloorUnder` then rounds
`label × (1 − latitude)` down to the kuruş, exactly as `SellerLimits.floorUnder` does on the till, so the
floor a seller reads is the floor the server holds. Worked from the unrounded label the two came a kuruş
apart at any latitude above zero — 12.467,114 at 10% is ₺11.220,40 unrounded and ₺11.220,39 from the
printed ₺12.467,11 — and a seller who typed the floor on the screen was refused. At zero latitude the
floor is the printed label itself.

**An owner is not bound by it.** Under the latitude sits a red line — a piece below its cost, metal
above the fine content it carries — and there staff are refused while an owner is asked and may resend
with `AcceptLoss`. The software does not overrule the tenant's own commercial decisions, the same stance
`SaveValuationSettingsCommandValidator` and the transfer mode take; it only declines to make them
silently.

**Both red lines are compared in money.** The cost of a piece and the fine metal of a purchase are rounded to the
kuruş by `ValuationMath.RoundMoney` before a price is measured against them, so a price is under cost (or
over the metal) only by a kuruş or more. A zero-margin piece is labelled with its cost rounded to the
kuruş; compared with the cost at full precision, a label that rounded down read as a loss of ₺0,0024 —
an owner was asked to confirm it and staff were refused. Sold at its printed label, a piece is never "under
cost" by the fraction the label's own rounding dropped. `Crossed`, which the owner's dialog prints as
"Maliyet", is that same money figure.

**Selling a piece means sending a fiş.** The price guard lives inside `CompleteSaleDocumentCommand`, so
any new way of selling a piece sends that command rather than stamping the product. A control one path
enforces is not a control. The product form edits the card, never the sale: it can neither sell a piece
nor un-sell one (`Product.Form.SaleStateNotEditable`), and a sold card's state is locked there.

**The product screen's sell dialog is a one-line fiş.** "Nakit Sat" sends `CompleteSaleDocumentCommand`
with the piece and one cash tender in the tenant's currency, through a drawer in the piece's store, so
the fiş settles in full. Anything else — card, havale, trade-in, debt — goes to the till: "Satış
Ekranında Devam Et" opens `/pos?scan=<code>`, which the till reads through the same lookup a swept
barcode takes once its drawer list has loaded, so every refusal a scan gets applies, and then removes
from the URL with `replaceUrl`. Any screen handing a piece to the till uses that parameter rather than
adding a basket line itself.

**A piece can name the till's drawer** (`SaleDraft.drawerFor`). A piece sells only through a drawer in
its own store, so a till with no drawer chosen — an admin across two branches opens on none — takes
that store's default (`defaultDrawerId` over its drawers). A handed-over piece may also move an *empty*
till from another store's drawer, as the quick sale offers only the piece's store. A scanned piece never
moves a chosen drawer: the seller is at that counter, and a piece from elsewhere is `wrongStore`.

**The cost travels only on the question, never on a refusal.** `PriceRuling.Limit` carries the line
that bound — quotable, because the counter could compute it — and is null whenever that line was the
cost. `PriceRuling.Crossed` carries the cost itself and is written by one factory that both policies
reach under `isOwner` alone, which is the whole of why it is safe to send. It rides to the client in
`Error.Extensions` as a per-line list rather than inside the sentence, so the screen names each line
from its own basket row and formats the figures in the reader's locale.

**The price is judged last, so a request that passes it is a sale.** `CheckPrices` runs after every
other refusal the fiş can meet — the customer a credit needs, their account, the residual's register,
the drawer's own stock — and just before the commit; a refusal rolls the whole transaction back. Judged
first, as it was, a seller could send an unsellable fiş at a series of prices and read the answer: below
cost a latitude refusal, at or above it "a customer is needed for credit" — two answers that wrote
nothing, enough to binary-search a piece's cost, and so its işçilik, whenever the latitude floor sits
under the cost (latitude > margin ÷ (1 + margin)). **What remains is the rule itself, kept on purpose:**
staff are refused below cost, so a refusal still says "the cost is above this price". The cost can be
narrowed only from below, one refusal at a time, and pinned only by selling the piece at or above it, on
a fiş under the seller's name. See [ROLES-AND-VISIBILITY.md](../auth/ROLES-AND-VISIBILITY.md).

**A barcoded piece with no label never goes for ₺0,00** (`Sale.Price.UnlabelledPieceAtZero`). With no rate
to price it by, it has neither a label nor a cost, so the policy holds its price to nothing — and a zero
there is a box nobody typed in. Refused for every role; a labelled piece an owner gives away may still go
for nothing.

**Coins and currency have no ceiling on what they may be bought for.** A çeyrek is worth its quote, not
its melt, and capping it at melt refuses every coin the tenant buys.

> **Nothing on the product screen may state the limit.** That screen is customer-visible, and a floor
> tells the customer exactly how far to push — a worse leak than the cost it replaced. The figure
> belongs on the POS, which they do not see. For the same reason the owner's cost there is uncovered by
> holding the price and vanishes on release, with no button, icon or cursor change to announce it:
> `PressToReveal`. A seller's press mounts nothing at all — an empty block appearing is the same hint
> by another route.

---

## Money & metal invariants

| Quantity | Precision | Why |
| --- | --- | --- |
| Money (totals, line amounts, `StandardAmount`, `CostAmount`, `Profit`) | `(18,2)` | Lira to the kuruş |
| `UnitPrice` on items and tenders | `(18,4)` | A unit price can be a kur: a lira on a dollar fiş is $0,0243, and two decimals made it $0,02 |
| Scale readings (`GrossWeight`, `NetWeight`) | `(9,2)` | A jeweler's scale reads two decimals, never three |
| Fine gold/silver (`PureGold*`, `CurrentAccountFineValue`, every line and tender `FineValue`) | `(12,3)` | A product of weight × fineness, or of money ÷ a rate — nobody weighed it |
| `Profits.Amount` (the document's own earned-per-unit rows) | `(18,3)` | Money in a fixed-cost row, has grams in a metal one — one column has to hold both |
| `RateUsed`, `PureGoldRate`, `PureSilverRate`, `CurrentAccountRate` | `(18,4)` | A gram rate needs the figures, a currency rate needs the decimals |
| Commission | `(6,2)` | A percentage |

**Rounding happens once, at the unit price.** `LinePricing` rounds the price to four decimals
(`ValuationMath.RoundUnitPrice`) and derives the total from it, to the kuruş. A total typed independently would print a line whose own arithmetic
does not add up.

**A line total is never sent by the client.** What a jeweler negotiates is the unit price ("çeyreği
10.800'den"), so that is the editable field; the total follows.

**A `Product` row is one physical piece.** Its line quantity is fixed at 1 and the input's is ignored;
a second line for the same product is the same ring sold twice and is refused. Two tills selling it at
once are refused too: `Product.State` is a concurrency token, so the later save gets the retryable
409 and its retry says the piece is sold. The same token refuses a product-screen write that a sale
overtook — an edit, a move, a trash or a restore answers `Product.Conflict.StateChanged` (409), never
a 500.

**One fiş per basket.** The fiş stores the basket's `RateLockId` under a unique `(TenantId, RateLockId)`
index, and the client opens a new lock only after a fiş is written. A request sent again — a phone that
lost the response, a commit replayed by the execution strategy, two overlapping taps — is answered with
the fiş already written, never with a second one.

---

## Invoicing a fiş

A sale fiş gets one e-Arşiv / e-Fatura per invoicing mode, by a button — on the fiş, on its card in the
fiş list, on its entry in the customer's ledger — and by nothing else. Only what a fiş adds to the
engine is here; the modes, and a real invoice standing in all of them, are the engine's
([IKAS-INTEGRATION.md § Rules](../marketplace/IKAS-INTEGRATION.md#rules)).

- **One rule says what a plain sale is** (`SaleInvoiceRules`): completed, a customer on it, in TRY,
  nothing taken in goods, something sold. The issue and the badge on all three read paths ask that one
  rule, so no screen offers what the issue would refuse. **Purchases, exchanges and scrap are not
  invoiced, and no automatic run invoices fişler** — deliberately not built.
- **Why a sale gets no invoice is said in one place**: on the fiş's own screen, to whoever issues, of a
  sale that stands (`SaleInvoiceBadgeDto.Refusal` — no customer, goods taken in exchange, another
  currency). The lists say nothing of an invoice there will not be, and neither does a purchase or a
  cancelled fiş.
- **The fiş's kind picks how it is taxed** (`SaleInvoiceDraft.SchemeOf`): gold is special base 805,
  silver 808, a fixed-cost fiş a standard invoice with a line per item — each one piece, as a product row
  is; `StandardPlan` refuses any other quantity rather than send it as one unit. **Gram altın is invoiced like
  coin and jewellery, under 805** — the owner's decision — and named "Külçe Altın" there, the tax code's own
  word; the app says gram altın everywhere else. The scheme is not the issuer's to change; a gold
  piece priced at a fixed cost rings on a fixed-cost fiş and gets a standard invoice.
- **The share and the VAT rate are the issuer's, per invoice.** The tenant's share and 20% are where the
  dialog starts; the rate is one of `TaxSchemes.AllowedVatPercents`. The request carries those two
  numbers and nothing else — every figure is worked out on the server, by the rule that issues it.
- **The total is the goods'.** A cash line in the items basket — change, a currency handed back — is
  not invoiced, and neither is a card commission the customer bore.
- **The buyer is the fiş's customer, as their card reads at that moment** — when it is issued, and
  again when a demo PDF is drawn: the invoice keeps nobody. No TCKN is `11111111111`; a company's card
  needs a 10- or 11-digit tax number or the fiş is refused — at the issue only: an invoice already
  issued is drawn whatever its card has lost since. The card has no district; the invoice prints "-".
- **All five endpoints are the supervisor's, the reads included** (`CanManageStorePolicy`): the PDF
  carries the buyer's identity. Which fiş is the drawer's question (`VaultAccess`), as on the fiş
  screen. A seller is told only that a fiş was invoiced (`SaleInvoiceBadgeDto`) — and on the ledger,
  which lists every store's fişler, a fiş the reader could not open carries no badge at all.
- **A fiş paid in full leaves nothing on the customer's ledger**, so it is invoiced from the fiş or the
  list; only a veresiye fiş has an entry to carry the button.
- **Cancelling an invoiced fiş does not cancel its invoice.** The fiş is reversed like any other, the
  invoice stays, and the confirm says so. Cancelling or returning an invoice is not built: it is done at
  PayFlex.
- **Outside the demo, every fiş needs the PayFlex account's counter prefix**, whoever the buyer —
  refused by the preview and by the issue alike, before PayFlex is asked anything. Whoever is not
  registered for e-Fatura gets an e-Arşiv, and nobody is known to be until the issue asks.
- **The issue asks PayFlex about anyone with a number** — a company's VKN, a person's TCKN — and
  sends a registered one an e-Fatura (`PayFlexInvoiceComposer.MayTakeEInvoice`, the one answer the
  issue, the preview and the dialog's hint read). Nobody with no TCKN is asked; in PayFlex's test
  environment nobody a TCKN names is either (a stand-in goes instead). No answer from PayFlex is no
  invoice, never an e-Arşiv. What PayFlex's test service takes of a counter sale is in
  [PAYFLEX-EINVOICE-NOTES.md §9.0](../marketplace/PAYFLEX-EINVOICE-NOTES.md#90-settled-by-the-test-service).

For the accountant, before the first real one: gram altın under 805 rather than exempt (230); a flat share
standing in for the KDV 23 base, and the same share for silver; `11111111111` for a buyer with no TCKN.

---

## Things that will bite

- **A card total that appears in a drawer.** If `SettlesAtABank` ever returns false for `CreditCard` or
  `BankTransfer`, the money lands in the çekmece and every morning count from that day forward is short
  with nothing on screen to say why.
- **A fiş that gives money and takes it back.** `SaleLines.GivenAndTaken` refuses the same valuable on
  both sides, and counts **every** tender — a card is the same `CASH:TRY` as a banknote, so ₺5.000
  counted out against ₺5.000 arriving on a card leaves the tenant holding what it held, to the lira, and
  is the gross form of a trade nobody made. Two tenders never collide with each other: the intersection
  runs between what the document gives and what it takes, so a ring paid half in notes and half on a
  card is untouched.
- **Reversing by writing the opposite document type** instead of `Reversal`. It balances, and it
  doubles the day's outgoing metal.
- **`VaultPosting` consulting the database before `Local`.** One fiş can carry two lira tenders; a
  second lookup returns a fresh untracked row for a balance this unit of work already changed, and EF
  then inserts a duplicate against the unique index or applies only the last movement.
- **Reading a fiş's direction off its money totals.** `ItemsTotal` and `TendersTotal` are equal on
  every document that settled — and equal at ₺42.000 for a ring sold and at ₺60.000 for a hurda
  bought, because the cash the tenant hands over is an item like any other. Only
  `PureGoldIn − PureGoldOut` says which way the deal went, and it is a direction, never a verdict: a
  tenant that sells gold runs it negative on every good day.
- **`GroupBy` projected straight into a record constructor.** EF rewrites the aggregates as
  `AsQueryable()` calls and refuses to translate. Project to an anonymous type and map after
  materialisation — `GetSalesSummaryQuery` records the shape.
- **A day filter carried as an instant.** `From`/`To` on the fiş list, the export and the summary are
  `DateOnly`, anchored to midnight UTC in `SaleFilters` alone, and the client sends `yyyy-MM-dd`. A
  `Date` put through `toISOString()` reads correctly and moves the whole range a day back at UTC+3,
  because the instant behind local midnight is 21:00 the day before. All three select through the one
  `ISaleFilter`, so they cannot disagree about which fişler a day holds.
- **Loading an entity outside `ExecuteInTransactionAsync` and mutating it inside.** It clears the
  change tracker before each attempt, so that entity is detached when the action runs — and detachment
  is asymmetric: rows the action `Add`s still save, while every *mutation* writes nothing, silently.
  The shape it takes here is a ledger entry with no balance behind it, and a product marked sold that
  is still `Active`. Both were shipped and caught only by checking the database after a live sale.
  Load inside.
- **A seller reaching another branch's stock.** The tenant filter does not narrow to a store;
  `CompleteSaleDocumentCommand` checks `product.StoreId` against the drawer's store by hand.

---

## Where things live

| What | Where |
| --- | --- |
| Entities, totals, errors | `Domain/Sales/` |
| Bank accounts (a `Vault` of kind `Bank`) | `Domain/Vaults/`, `Application/BankAccounts/` |
| Card commission rates | `Domain/Banking/` |
| Handlers | `Application/Sales/`, `Application/BankAccounts/` |
| A fiş's invoice: the rule, the draft, the badge | `Application/Sales/Invoicing/` |
| Drawer posting, shared with manual movements | `Application/Vaults/Common/VaultPosting.cs` |
| Live price for a line; one unit of everything for the trays | `Application/Valuables/ValueValuable/`, `GetPriceBoard/` |
| Endpoints | `Api/Endpoints/Sales.cs`, `BankAccounts.cs`, `Valuations.cs` |
| POS screen, fiş list and detail | `src/angular/src/app/features/pos/` |
| The invoice chip and dialog, shared with the customer's ledger and the ikas drawer | `shared/invoicing/` |
| Basket state and its arithmetic | `features/pos/shared/sale-draft.ts` |
| Live price and the par rule, shared by both dialogs | `features/pos/shared/valuable-quote.ts` |
| Quantity + price fields, shared by both dialogs | `features/pos/shared/valuable-line-fields/` |
| A basket's buttons, tray and price board | `features/pos/shared/counter-tray/`, `price-board.ts` |
| Kind buttons, tiles and the amount box — shared with the drawer dialogs | `shared/valuables/kind-buttons/`, `valuable-palette/`, `valuable-quick-add/` |
| What the drawer can still give out, and which kinds it still covers | `features/pos/shared/vault-stock.ts` |
| "Kasada ne var" — the header trigger and the panel it opens | `features/pos/shared/vault-contents-drawer/` |

**Cache:** the documents are never cached — a seller refreshes the list while working. Completing or
cancelling invalidates `CacheTags.SalesReport`, because a fiş starts or stops being a sale and the sales
report reads completed fişler; `CacheTags.TenantReport`, because step 2 above moves a piece on or off the
shelf; and `CacheTags.ProfitReport`, which reads `SaleDocuments` and its lines directly. See
[CACHE-SYSTEM.md](../platform/CACHE-SYSTEM.md). `CacheTags.BankAccounts` covers the one lookup that is
cached.
