# POS & Sales Documents

**Last Updated**: August 30, 2026

The counter document — fiş — that records what a customer took away, what they handed over, and what
was left between the two.

> For the drawers it moves, see [VAULT-CASH-SYSTEM.md](VAULT-CASH-SYSTEM.md).
> For the ledger it posts to, see [CUSTOMER-CURRENT-ACCOUNT.md](CUSTOMER-CURRENT-ACCOUNT.md).
> For `ValuableRef` and the fineness arithmetic, see
> [VALUABLES-AND-VALUATION.md](VALUABLES-AND-VALUATION.md).

---

## Table of Contents

1. [One shape for sale, purchase and both](#one-shape-for-sale-purchase-and-both)
2. [The balance invariant](#the-balance-invariant)
3. [Two axes on a tender](#two-axes-on-a-tender)
4. [Both baskets ask the same question the same way](#both-baskets-ask-the-same-question-the-same-way)
5. [What a completed document writes](#what-a-completed-document-writes)
6. [Cancelling reverses, never deletes](#cancelling-reverses-never-deletes)
7. [What a fiş earned](#what-a-fiş-earned)
8. [Money & metal invariants](#money--metal-invariants)
8. [Things that will bite](#things-that-will-bite)
9. [Where things live](#where-things-live)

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
because that is where the number goes. A flipped sign does not fail — it reverses a debt, the shop
chases someone it owes money to, and nothing downstream can catch it, because a reversed balance is a
perfectly valid number.

Two refusals follow from it:

- **`CurrentAccountAmount ≠ 0` requires a customer.** Veresiye with nobody's name on it is a debt the
  shop cannot collect. `SaleErrors.CustomerRequiredForCredit` (400); `SaleDocument.Complete` throws if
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

**The account is a `Vault`, so that money is a holding like any other** — same seal, same balance, same
tenant-wide carrying cost as the till's lira. It reached no ledger at all until it was, which meant a
shop taking half its turnover on card priced every payout against the average of the çekmece alone. The
per-instrument totals still come off the documents rather than off those balances: a balance answers
what is held, and the takings question is what came in today, per fiş — which is why `SaleDocuments`
carries an index on `(VaultId, OccurredAt)`.

**The quantity posted is `SettledQuantity`, not `Quantity`.** A money tender's quantity is the goods
figure the seller typed; on a store-borne card the bank deposits less than that by its cut. Posting the
typed figure grows the balance by money that never arrived *and* books those lira at the cost of the
smaller sum, quietly improving the average every payout is measured against.

**Two queries produce them, and both fold through `TenderBreakdown`.** `GetSalesSummaryQuery` answers
for a period and one drawer; `GetVaultRailTakingsQuery` answers today for every drawer at once, so the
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
the morning count finds the money, every caller was asking whether it touches a holding the shop
measures, and the two agreed only while an account had no balance.

**There is no `CurrentAccount` tender.** What the customer still owes is the residual, computed. A line
for it would let one document state the same debt twice and still balance.

**A card settles the fiş at what the seller typed, whoever bears the fee.**
`SaleDocumentTender.SettleCard`:

```
Net        = Charged × (1 − rate)   — whoever bears it, no exceptions
LineAmount = Net                    — a fiş is settled by money the shop has
```

**The seller types the goods price either way; the bearer decides what the terminal is given.**
Customer bears: the terminal is given more, the deposit lands on the goods price, the fiş closes. Shop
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
leaves the shop short by the commission on the commission — 62 kuruş on 1.000 TL at 2,5%, in the one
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
no total carries. What the shop bore is `Amount − Net`, because the customer-borne rows contribute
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
what the shop was told it was quoted. A rate-feed failure is swallowed to `null`: the price was
negotiated, and a feed being down must not stop a sale.

---

## Both baskets ask the same question the same way

The two baskets are the same list of substances read in two directions, so they share their
vocabulary, their buttons and their pricing:

- **One grid** (`KindButtons`) — the giving side offers `GIVEN_VALUABLE_KINDS`, the taking side every
  `ValuableKind` plus the two payment rails (Kart, Havale) **after** them rather than sorted in among
  them, so the substances the two sides share keep the same relative order.
- **Hurda is taken, never given.** `GIVEN_VALUABLE_KINDS` is `VALUABLE_KINDS` less ScrapGold and
  ScrapSilver: a shop takes scrap in to melt it and does not hand it back over the counter, so those
  two buttons could only ever open a dialog nobody wanted. It still leaves a drawer — to a refinery or
  another branch — as a `Withdrawal` or a `TransferOut`, so nothing is trapped by the shorter list.
  This is the one place the two grids deliberately differ.
- **One name per substance** (`kindLabelKey`) — a drawer of hurda gümüş cannot be called one thing on
  one side of the counter and another on the other.
- **One shape per substance, one tone per metal** (`kindIcon` + `kindTone`, and the rails' own pair in
  `sale-draft.ts`) — a bar is a bar and hurda is hurda, so the glyph answers "what is this" and the
  colour answers "which metal". Splitting the glyph instead would claim gold and silver bars are
  different objects; keeping them identical without the tone is what made "Gram Altın" and "Gram
  Gümüş" the same picture. Both are `text-*` classes, so a screen that wants its own colour — the
  movements list paints icons muted — takes the shape and leaves the tone.
- **One quote** (`injectValuableQuote`) — the request, the fifteen-second refresh, the par-money rule
  and the fill-while-untouched effect. It was written twice and the copies had drifted: only the sell
  dialog refreshed, so a tender left open was booked at the rate it opened on.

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

What genuinely differs stays in the dialogs: the sell side bounds a line by what the drawer holds, the
buy side carries instalments, whose commission it is, and which account a wire landed in. **Money in
the document's own currency shows no unit price at all** — a lira against a lira has no rate, the field
could only ever read 1,00, and being editable it could book 100 lira of cash as 105. It has no basis
either: there is nothing to choose between.

**The sell side is gated three times, from one source.** `vaultStock(vault, basket)` answers "how much
is left" for the kind buttons, the picker's coin and karat options and the `exceedsVaultStock`
validator alike, so the three cannot disagree about the same drawer. It subtracts **what the basket has
already promised** from the balance — three çeyrek in the drawer with two in the basket leaves one, and
checking the raw balance instead re-creates the refusal this exists to prevent.

None of it is the authority: two sellers on one drawer still race, and `InsufficientQuantity` settles
that. And **the buy side is never gated** — what a drawer receives is not bounded by what it holds,
which is why `ValuablePicker`'s `stock` is optional and the tender dialog passes none.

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

**`Product.Sold*` is deliberately duplicated.** Every sales report, the pulse panel and the sales
calendar read `Products WHERE SoldAt IS NOT NULL` off a covering index. Writing both is what lets all
of them keep working unchanged; moving reporting onto `SaleDocument` is its own job, and doing it
halfway would leave two half-right answers.

**The sale is reported after the commit, never beside step 2.** `ProductSoldRecorder` carries the
`ProductsSold` counter and the `PROD-SOLD` log line, and `MarkAsSoldCommand` calls the same one — a
piece sold at the till and a piece sold from the product screen leave one trail, not two. It runs from
`Handle`, outside the transaction, because `ExecuteInTransactionAsync` retries its action: incremented
inside, one sale is counted again for every deadlock retried.

**Fine gold is computed server-side, from `PureMetal.GoldOf`.** A client that could send it could tell
the shop it received more metal than it did.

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
fiş put into it. That is not a bug — the shop settles it with its own movement, because the alternative
is a balance claiming metal that is not there.

Products go back to `Active` and their `Sold*` fields clear — the mirror of step 2 above. Left out, the
ring stays marked sold on a fiş that no longer exists.

**Cancelling is the only way a fiş's piece returns to the shelf.** `MarkAsAvailableCommand` — the
product screen's "Müsait Yap" — refuses a product carried by a completed document and names it
(`Product.MarkAsAvailable.HeldBySaleDocument`); it writes the product row and nothing else, so
reverting there would shelve the ring while the drawer went on holding the money. Which document holds
a piece is asked in one place, `ProductSaleLookup`, and a cancelled one holds nothing.

---

## What a fiş earned

**One has gram rate is sealed on the document** (`SaleDocument.PureGoldRate`), and every profit figure
on the fiş and on its lines is computed against it. Two rates would let the item side and the tender
side be priced off different instants, and the document would stop adding up against itself.

**A missing rate is not fatal here**, unlike in `ResolveResidualAsync`: the profit columns go null and
the screen says so. A residual has to be sized in something; a profit figure can be absent.

Every line is measured against what it should have been worth:

| Line | Basis | Realised | Profit |
| --- | --- | --- | --- |
| Barcoded product | the piece's own cost, `(İşçilik + Milyem) × NetGram` | `LineTotal ÷ rate` | realised − basis |
| Valuable out of the drawer | what the drawer paid — its carrying value × quantity | `LineTotal ÷ rate` | realised − basis |
| Tender — hurda, coin, foreign cash | the shop's standard **buying** value ÷ rate | `LineAmount ÷ rate` | basis − realised |
| Money **taken in**, in the document's own currency | face value | face value | **0,000** |

The last row is the invariant: **how a sale was paid for never moves what the sale earned.** Metal
taken in earns its own figure beside the sale's, never inside it.

**Money paid *out* is row two, not row four.** Its face has no rate against itself, but the drawer's
lira are held in has, and spending them books whatever the rate did meanwhile. Measuring a payout
against its face reported every one as earning exactly nothing while the position screen showed the
gain — the two figures a jeweler found and could not reconcile.

**A drawer line's cost is asked of `VaultPosting`, not of a reader.** The writer that is about to
relieve that metal answers, and caches its answer for the unit of work, so the figure the line is
measured against and the figure the movement is relieved at are one read. A fiş is one moment: its
lines share one sealed rate and one carrying average.

**A tender's profit is only half of what metal taken in will earn**, and the fiş books exactly that
half: the discount negotiated against the shop's own standard. What is left — the gap between that
standard and the metal's actual fine content — is the drawer's, and is earned when the metal leaves.

**Exactly one carrying value makes the two halves add up**, and it is the standard the fiş measured
against. The algebra is one line — `(standard − paid) + (fetched − basis) == fetched − paid` holds
only when `basis == standard` — and both other answers are ones a reader reaches for on purpose:

| Drawer carries the metal at | What the sale then books | Lifetime total |
| --- | --- | --- |
| **`StandardAmount`** | `fetched − standard` | correct |
| what was **paid** — stock is held at cost | `fetched − paid` | the fiş's half, counted twice |
| the metal's **fine content** | ~nothing | the shop's own margin, never earned |

Neither wrong answer fails a build, moves a screen, or looks unreasonable in the database, which is
why `Tests/Vaults/MetalRoundTripTests` pins the identity and both of its failure modes by name.

**The fiş does not print that gap.** It shows the two rungs the subtraction is made of — the standard
and what was paid — and the metal's fine content stays on the row above as a fact about stock. Shown
as a ladder rung it invited a subtraction the fiş does not make, under a sentence claiming the gap sat
"in the drawer as metal", which named a thing that does not exist: the drawer holds ten grams of
hurda, not ten grams plus a share. The gap is unrealised gain and is already reported as such by
`VaultPositionRowDto.UnrealizedPureGold` (`MarketPureGold − PureGoldCost`), beside the cost it is
measured against.

> **That gap can be negative, and then every sentence above inverts.** Nothing constrains a buying
> milyem to sit under its hallmark — `SaveValuationSettingsCommandValidator` allows it deliberately,
> since a shop may buy over the mark to win a customer. Above it, the book value exceeds the metal
> that arrived, so a tender's `basis − realised` reports a gain on a trade that lost metal, and the
> drawer is short by the difference. The arithmetic is doing what it was told; only the screens say
> so — this is the one case the fiş still prints a sentence for, and the settings sheet flags the
> hallmarks it applies to while the figure is still being typed.

> For what the drawer does with it, see VAULT-CASH-SYSTEM.md § What the drawers cost.

**`UncostedLineCount` rides on the document** so a line nothing quoted is reported rather than
silently dropped — silence must never read as zero.

**Cost is a stored column; `TotalProfit` is not.** `Realized − ItemProfit` equals cost only while every
line is costed, and an uncosted line lands in the first term and neither of the others.

**Target and profit both cover the labelled lines only.** A drawer line was never labelled, so it
planned nothing to fall short of: `Target − Cost` already excludes it — the fold reads its cost in
place of its absent target — and `DrawerProfitPureGold` is what keeps its *gain* out of the other
term. Left in, a fiş that discounted a ring while earning on a payout read as ahead of a price list
it had missed.

**Profit is admin-only.** `GetSaleByIdQuery` withholds it; a product's cost and the figures it is
rebuilt from go through `ProductConfidentiality` (see PRICING-MODES.md).

---

## What a seller may agree to

`TenantSettings.SellerLatitudePercent` is one number, symmetric, zero by default: selling, the floor is
the label less it; buying, the ceiling is the shop's standard plus it. `SalePolicy` judges every line.
A fiş stops at the **first refusal** — a seller fixing one price per attempt has a customer waiting —
but every losing line is gathered, because an owner agreeing to a loss must see all of it or the same
question returns on the next attempt.

**One number because a seller memorises it.** Per-category would have to be looked up, looking up means
printing it, and the screen it would print on is the one a customer can read.

**An owner is not bound by it.** Under the latitude sits a red line — a piece below its cost, metal
above the fine content it carries — and there staff are refused while an owner is asked and may resend
with `AcceptLoss`. The software does not overrule the shop's own commercial decisions, the same stance
`SaveValuationSettingsCommandValidator` and the transfer mode take; it only declines to make them
silently.

**A piece leaves the shelf by two doors and both must ask.** The till and the product screen's quick
sale (`MarkAsSoldCommand`) go through `ProductPriceGuard`. The quick sale asked nothing at all for a
long time, and its endpoint is `AnyTenantRole`: a seller refused a lira under their floor at the
counter could sell the same piece there for a lira. A control one door enforces is not a control, so a
third way of selling a piece asks the guard or the setting is decorative again.

**The cost travels only on the question, never on a refusal.** `PriceRuling.Limit` carries the line
that bound — quotable, because the counter could compute it — and is null whenever that line was the
cost. `PriceRuling.Crossed` carries the cost itself and is written by one factory that both policies
reach under `isOwner` alone, which is the whole of why it is safe to send. It rides to the client in
`Error.Extensions` as a per-line list rather than inside the sentence, so the screen names each line
from its own basket row and formats the figures in the reader's locale.

**Coins and currency have no ceiling on what they may be bought for.** A çeyrek is worth its quote, not
its melt, and capping it at melt refuses every coin the shop buys.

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
| Money (totals, prices, line amounts, `StandardAmount`) | `(18,2)` | Lira to the kuruş |
| Scale readings (`GrossWeight`, `NetWeight`) | `(9,2)` | A jeweler's scale reads two decimals, never three |
| Fine gold (`PureGold*`, every cost/target/realised/profit column) | `(12,3)` | A product of weight × fineness, or of money ÷ a rate — nobody weighed it |
| `RateUsed`, `PureGoldRate` | `(18,4)` | A gram rate needs the figures, a currency rate needs the decimals |
| Commission | `(6,2)` | A percentage |

**Rounding happens once, at the unit price.** `SaleDocumentItem` and `SaleDocumentTender` round the
price and derive the total from it. A total typed independently would print a line whose own arithmetic
does not add up.

**A line total is never sent by the client.** What a jeweler negotiates is the unit price ("çeyreği
10.800'den"), so that is the editable field; the total follows.

**A `Product` row is one physical piece.** Its line quantity is fixed at 1 and the input's is ignored;
a second line for the same product is the same ring sold twice and is refused.

---

## Things that will bite

- **A card total that appears in a drawer.** If `SettlesAtABank` ever returns false for `CreditCard` or
  `BankTransfer`, the money lands in the çekmece and every morning count from that day forward is short
  with nothing on screen to say why.
- **A fiş that gives money and takes it back.** `SaleLines.GivenAndTaken` refuses the same valuable on
  both sides, and counts **every** tender — a card is the same `CASH:TRY` as a banknote and shares one
  carrying cost with it, so cash out against a card in leaves the shop holding what it held and books
  earnings for it. Two tenders never collide with each other: the intersection runs between what the
  document gives and what it takes, so a ring paid half in notes and half on a card is untouched.
- **Reversing by writing the opposite document type** instead of `Reversal`. It balances, and it
  doubles the day's outgoing metal.
- **`VaultPosting` consulting the database before `Local`.** One fiş can carry two lira tenders; a
  second lookup returns a fresh untracked row for a balance this unit of work already changed, and EF
  then inserts a duplicate against the unique index or applies only the last movement.
- **Reading a fiş's direction off its money totals.** `ItemsTotal` and `TendersTotal` are equal on
  every document that settled — and equal at ₺42.000 for a ring sold and at ₺60.000 for a hurda
  bought, because the cash the shop hands over is an item like any other. Only
  `PureGoldIn − PureGoldOut` says which way the deal went, and it is a direction, never a verdict: a
  shop that sells gold runs it negative on every good day.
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
| Drawer posting, shared with manual movements | `Application/Vaults/Common/VaultPosting.cs` |
| Live price for a line | `Application/Valuables/ValueValuable/` |
| Endpoints | `Api/Endpoints/Sales.cs`, `BankAccounts.cs`, `Valuations.cs` |
| POS screen, fiş list and detail | `src/angular/src/app/features/pos/` |
| Basket state and its arithmetic | `features/pos/shared/sale-draft.ts` |
| Live price, refresh and the par rule, shared by both dialogs | `features/pos/shared/valuable-quote.ts` |
| Quantity + price fields, shared by both dialogs | `features/pos/shared/valuable-line-fields/` |
| The kind buttons both baskets open from | `features/pos/shared/kind-buttons/` |
| What the drawer can still give out, and which kinds it still covers | `features/pos/shared/vault-stock.ts` |
| "Kasada ne var" — the header trigger and the panel it opens | `features/pos/shared/vault-contents-drawer/` |

**Cache:** the documents are never cached — a seller refreshes the list while working. Completing or
cancelling invalidates `CacheTags.SalesReport` and `CacheTags.TenantReport`, because step 2 above moves
`Product.Sold*`. `CacheTags.BankAccounts` covers the one lookup that is cached.
