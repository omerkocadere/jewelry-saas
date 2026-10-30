import {
  computed,
  linkedSignal,
  signal,
  untracked,
  type Signal,
  type WritableSignal,
} from '@angular/core';
import type {
  CommissionBearer,
  CounterpartyOptionDto,
  DisplayCurrency,
  PriceBasis,
  RateLockDto,
  SaleItemInput,
  SaleKind,
  SaleTenderInput,
  SettlementUnit,
  TenderKind,
  ValuableKind,
  VaultSummaryDto,
} from '@core/api/models';
import type { ScanSource } from '@core/scanning';
import { fineUnitOf } from '@shared/legs/leg-rows';
import { roundAwayFromZero, UNIT_PRICE_DECIMALS } from '@shared/money';
import { RateLockHolder, RateLockLapsed } from '@shared/pricing/rate-lock';
import { defaultDrawerId } from '@shared/valuables/default-drawer';
import {
  enteredQuantity,
  isPricedAtPar,
  isSameValuable,
  kindIcon,
  kindTone,
  steppedQuantity,
  tallyOf,
  type ValuableEntry,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { fitsKind, kindOfValuable } from './sale-kind';

/**
 * One line in the basket, plus the label the screen prints for it.
 *
 * The label is carried rather than derived on every render: naming a coin needs the catalog, and a
 * list that resolved it per row would flip from "unknown" to the real name as the catalog lands.
 */
export interface DraftItem extends SaleItemInput {
  readonly label: string;

  /**
   * What the tenant itself asks for one unit of this, on the basket's rate lock: a piece's label, a
   * çeyrek's price on the board, a gram's.
   *
   * <p>Kept beside `price` rather than read back off it: `price` becomes whatever the counter
   * settled on the moment it is edited. Two things are measured against this figure instead. A
   * seller's floor is the label less the tenant's latitude. And when the rate is renewed, a line still
   * standing at its label ({@link isAtLabel}) may move to the new one, while a price somebody argued
   * is never touched.</p>
   *
   * <p>Null where there is no such figure: money in the fiş's own currency, whose price is its face,
   * and a line nothing quoted when it was added.</p>
   *
   * <p>Display and guardrail only. The fiş is written from `price`, and `toItemInput` in
   * `pos-screen` leaves this behind, the same way `label` is.</p>
   */
  readonly labelPrice: number | null;

  /**
   * What a barcoded piece requires of the fiş — read off its pricing mode and metal when it was
   * scanned, since the basket has no other way to know a watch from a ring. Null on a valuable line,
   * whose `kind` already says it, and on a piece whose card names no metal.
   *
   * <p>Guardrail only, like {@link labelPrice}: the server reads the product again and classifies the
   * fiş itself.</p>
   */
  readonly productKind: SaleKind | null;
}

export interface DraftTender extends SaleTenderInput {
  readonly label: string;

  /**
   * What the tenant itself pays for one unit of this, on the basket's rate lock — its standard buying
   * price. {@link DraftItem.labelPrice} from the other side of the counter, on the same terms: null
   * for money in the fiş's own currency, and never on the wire (`toTenderInput`).
   */
  readonly labelPrice: number | null;

  /**
   * What to call the account this line settles into — "Garanti TL". Null on anything the drawer
   * takes physically.
   *
   * <p>Carried for the same reason {@link DraftItem.label} is: the basket would otherwise have to
   * resolve an id against a list it does not own, on every render, and print nothing until that list
   * arrived. Display only — the fiş is written from `settlementVaultId`, and `toTenderInput` in
   * `pos-screen` leaves this behind before the command is posted.</p>
   */
  readonly bankAccountLabel: string | null;
}

/**
 * How a piece reached the till: swept by the reader or typed there — the scanner's own
 * {@link ScanSource} — or handed over by product detail.
 */
export type PieceArrival = ScanSource | 'handedOver';

/**
 * A barcoded piece as the scanner hands it over: everything its basket line holds but the money.
 * The price is the basket's to decide — see {@link SaleDraft.enterPiece}.
 */
export type ScannedPiece = Omit<DraftItem, 'price' | 'labelPrice'>;

/**
 * A scanned piece nothing could price, as the line it becomes once the seller has typed its price.
 *
 * <p><b>No label.</b> The figure is the counter's own, not the tenant's: there is nothing for a
 * seller's floor to be measured from, and a rate renewal — which moves only a line still at its
 * label — reads the piece again and leaves this price where it was put.</p>
 */
export function pricedByHand(piece: ScannedPiece, price: number): DraftItem {
  return { ...piece, price, labelPrice: null };
}

/**
 * The basket, while the seller is still filling it.
 *
 * <p>Lives on the phone, not on the server — that is why there is no draft document. Nothing is
 * written until "fişi tamamla", so a closed tab loses a basket rather than leaving a drawer movement
 * nobody can explain.</p>
 *
 * <p><b>The arithmetic mirrors the backend's `SaleTotals` exactly, including its sign.</b> Positive
 * means the customer owes. This is the number under the seller's thumb all the way through the sale,
 * so it has to be the same number the server will compute — a screen that disagreed with the fiş it
 * produced would be worse than one that showed nothing.</p>
 */
export class SaleDraft {
  /**
   * The drawer this fiş is sold out of.
   *
   * <p>A `linkedSignal` on the vault list, not a plain signal an effect fills in: a seller should
   * never have to pick the store's kasa, and one who works another drawer too gets the kasa as a
   * starting point they can change ({@link defaultDrawerId}). That is exactly the "default from a
   * source, stay writable" shape `linkedSignal` exists for, rather than a signal an effect reaches
   * into from outside.</p>
   *
   * <p>The `previous` branch is what an effect-based fill could not give: a vault picked once stays
   * picked even while the list reloads (a rename, a balance change), and only snaps back to the
   * default if the one that was chosen is no longer in the list at all — closed, or the seller lost
   * access to it mid-sale.</p>
   */
  readonly vaultId: WritableSignal<number | null>;

  /**
   * Whose fiş this is — the whole option, not an id beside a name.
   *
   * <p>It was `counterpartyId` and `counterpartyName` side by side, and every writer had to remember
   * both: the picker set two, `reset` cleared two, and the screen that displayed the name kept
   * its own copy of the balances that arrived with it. One object cannot half-agree with
   * itself. `CompleteSaleDocumentCommand` takes the id off it at the last moment.</p>
   */
  readonly customer = signal<CounterpartyOptionDto | null>(null);

  /**
   * Whether the seller asked for the residual to be carried in has rather than in money.
   *
   * <p>A jeweler says which out loud — "kalan 20 gram olsun" — because metal moves and the choice
   * decides which side of the counter that exposure lands on. It cannot be inferred from the basket,
   * so it is asked. <b>Which</b> has is not asked: it is the fiş's own metal, see
   * {@link residualMetal}.</p>
   */
  readonly residualInMetal = signal(false);
  readonly notes = signal('');

  /**
   * The money this fiş is written in — the tenant's, supplied by the screen.
   *
   * <p>This used to be `signal<DisplayCurrency>('TRY')` with no writer anywhere in the app, so a tenant
   * whose preferred currency was USD or EUR had every document written to the ledger as lira, while
   * the summary screen printed those same figures with a dollar sign. The value has to come from
   * {@link LookupData.preferredCurrency}, which is the one place that knows it.</p>
   *
   * <p>Read-only rather than writable: nothing at the counter changes a document's currency halfway
   * through a basket, and every price already typed would mean something else if it could. If a
   * per-fiş picker is ever wanted, it belongs on a `linkedSignal` over this source — not on a default
   * that silently stands in for the answer.</p>
   */
  readonly currency: Signal<DisplayCurrency>;

  /**
   * The rate snapshot this basket is priced on, and the one its fiş will be sealed on.
   *
   * <p><b>The basket's, not the screen's.</b> Every price in a basket has to come off one snapshot,
   * or the fiş's own rate stops reproducing its prices: a ring priced when it was scanned and sealed
   * when "Tamamla" was tapped differed by a few seconds of market, and a 0%-margin sale reported
   * that as a loss. So the lock lives where the lines live, and is forgotten when they are
   * ({@link reset}).</p>
   *
   * <p>Only its id is ever sent. The figures are the server's own copy.</p>
   */
  readonly rateLock: RateLockHolder;

  /**
   * @param openRateLock Asks the server for a new rate lock. Handed in rather than injected: the
   *   basket is a plain object the screen builds, and a spec hands it a server of its own.
   * @param remembered The drawer this person last sold from on this device — the start for an admin
   *   whose list has no single kasa. See {@link defaultDrawerId}.
   */
  constructor(
    currency: Signal<DisplayCurrency>,
    private readonly vaults: () => readonly VaultSummaryDto[],
    openRateLock: () => Promise<RateLockDto>,
    private readonly remembered: () => number | null = () => null,
  ) {
    this.currency = currency;
    this.rateLock = new RateLockHolder(openRateLock);

    this.vaultId = linkedSignal<readonly VaultSummaryDto[], number | null>({
      source: vaults,
      computation: (list, previous) =>
        previous?.value != null && list.some((v) => v.id === previous.value)
          ? previous.value
          : defaultDrawerId(list, remembered()),
    });
  }

  /**
   * The drawer a piece from `storeId` would be sold through, or null when none can be named. Asks
   * only — the caller writes {@link vaultId} once the piece is actually in the basket.
   *
   * <p><b>A till with no drawer takes the piece's store.</b> A piece sells only through a drawer in
   * its own store — the server refuses the rest — so that store is not a guess, it is the only answer
   * there is; {@link defaultDrawerId} over that store's drawers alone picks within it. This is the
   * admin across two branches, whose till opens on no drawer: every piece they scanned used to come
   * back "bu kasanın mağazasında değil", naming the very store it was about to be sold from.</p>
   *
   * <p><b>A chosen drawer stays for a scanned piece.</b> The seller is standing at that counter, and
   * a piece recorded in another store is the refusal, not a cue to ring the sale up somewhere
   * else.</p>
   *
   * <p><b>A handed-over piece may move an empty till.</b> Product detail's "satış ekranında devam et"
   * names the piece, not the counter — the quick sale it continues offers only the piece's own store's
   * drawers. Only while the basket is empty: anything already on it was agreed against the drawer on
   * screen.</p>
   */
  drawerFor(storeId: number, arrival: PieceArrival): VaultSummaryDto | null {
    const list = this.vaults();
    const chosen = list.find((v) => v.id === this.vaultId()) ?? null;

    if (
      chosen !== null &&
      (chosen.storeId === storeId || arrival !== 'handedOver' || !this.isEmpty())
    ) {
      return chosen;
    }

    const inStore = list.filter((v) => v.storeId === storeId);
    const id = defaultDrawerId(inStore, this.remembered());

    return inStore.find((v) => v.id === id) ?? chosen;
  }

  readonly items = signal<DraftItem[]>([]);
  readonly tenders = signal<DraftTender[]>([]);

  /**
   * How much of each valuable the basket is handing over, across every row of it — the badge on each
   * tile of the giving tray. A lot row counts: it is still that many çeyrek leaving the drawer.
   */
  readonly itemTally = computed(() => tallyOf(this.items(), itemAsset));

  /**
   * As {@link itemTally}, for what the customer hands over across the counter. A card slip or a wire
   * is money at a bank, not in the tray the tile stands for, so it is left out.
   */
  readonly tenderTally = computed(() => tallyOf(this.tenders(), counterAsset));

  /**
   * What the row a typed weight or amount would replace holds, per valuable — the plain row
   * {@link enterItem} lands on, or nothing.
   *
   * <p><b>Not the tally.</b> The badge counts every row of a valuable, but a typed amount replaces
   * one: next to a lot of 12,30 g agreed at ₺20.000, a weight typed on the tile opens a new row. The
   * amount box opens on, and is capped from, the row it will actually change — measured against the
   * tally it opened on the lot's grams and let a new row claim what the lot already took.</p>
   */
  readonly itemEntryLines = computed(() => entryLines(this.items(), itemAsset));

  readonly tenderEntryLines = computed(() => entryLines(this.tenders(), counterAsset));

  readonly itemsTotal = computed(() => sum(this.items().map(lineTotal)));
  // A tender settles the fiş at the figure the seller typed, on a card as much as on cash — the
  // commission decides what the terminal is charged and what the bank deposits, never this. Mirrors
  // `SaleDocumentTender.LineAmount`, or the screen would argue with the document it produced.
  readonly tendersTotal = computed(() => sum(this.tenders().map(tenderSettles)));

  /** Positive: the customer owes. Negative: the tenant owes. Mirrors `SaleTotals`. */
  readonly currentAccountAmount = computed(() => round(this.itemsTotal() - this.tendersTotal()));

  readonly isSettled = computed(() => this.currentAccountAmount() === 0);

  readonly isEmpty = computed(() => this.items().length === 0 && this.tenders().length === 0);

  /**
   * The basket has lines and no lock at all, with none on its way: the one it began on would not
   * open. See {@link rateStale}.
   */
  private readonly holdsNoLock = computed(
    () => this.rateLock.id() === null && !this.rateLock.opening(),
  );

  /**
   * The basket's rate has to be renewed: nothing more is priced and no fiş is sealed until the
   * seller does.
   *
   * <p><b>Its lock has lapsed under lines priced on it</b> — the ordinary reason. <b>Or it has lines
   * and holds no lock at all</b>: the lock a basket takes as it begins ({@link addTender}) would not
   * open. That is one state, not two: a basket with a line in it holds a lock of its own, and one
   * that does not is neither priced nor sealed on whatever "Tamamla" would open — a lock the seller
   * was never shown the rate of. The renewal is the way through for both.</p>
   *
   * <p>False while that lock is still on its way: the basket has only just begun, and nothing about
   * it is stale.</p>
   *
   * <p>False on an empty basket whatever its lock says — there is nothing there to be stale, and its
   * next pricing action takes a new lock anyway ({@link lockForPricing}).</p>
   *
   * <p><b>Also who offers the renewal.</b> While this holds the screen says "Kur eskidi · Kuru
   * yenile" where "Tamamla" was, and the rate read-out is told so and leaves the tap to it. While
   * it does not — a live lock, or a lapsed one over an empty basket — the read-out offers the tap
   * itself. Either way the read-out is handed the lock the basket holds, lapsed or not: nothing
   * re-keys it when a lock runs out or the last line leaves, so neither sends a request.</p>
   */
  readonly rateStale = computed(
    () => !this.isEmpty() && (this.rateLock.expired() || this.holdsNoLock()),
  );

  /**
   * The kind of fiş the basket already is — gold, silver or fixed cost — or null while nothing on it
   * says: an empty basket, or one of nothing but money.
   *
   * <p><b>The first line that says anything decides, and that is the whole fold.</b> Every line
   * reaches the basket through {@link addItem} or {@link addTender}, which refuse one of another kind,
   * and an edit cannot change a line's kind — the dialog that corrects it was opened on that kind. So
   * the first constraint is every constraint. The server folds the same lines again and its answer
   * stands; see `sale-kind.ts`.</p>
   */
  readonly kind = computed<SaleKind | null>(
    () =>
      [...this.items().map(kindOfItem), ...this.tenders().map(kindOfTender)].find(
        (kind) => kind !== null,
      ) ?? null,
  );

  /** Whether a line forcing `kind` may join this basket — see {@link fitsKind}. */
  admits(kind: SaleKind | null): boolean {
    return fitsKind(this.kind(), kind);
  }

  /**
   * The has a residual would be carried in: the fiş's own metal, or null on a fixed-cost fiş, whose
   * debt can only be money.
   *
   * <p>A basket with no kind yet is a gold fiş in waiting — the server calls a fiş of nothing but
   * money a gold one — so it offers has altın. A silver fiş offers has gümüş and never has altın:
   * a gold debt on a silver fiş is a profit in two units, and the server refuses it.</p>
   */
  readonly residualMetal = computed(() => fineUnitOf(this.kind() ?? 'Gold'));

  /**
   * The register the residual is written in — the document's money (null), or its metal in has.
   *
   * <p><b>Null on a fiş that settles</b>, whatever the toggle last said: a paid-up fiş carries no debt,
   * and sending the choice left over from the previous customer would state a register for nothing.
   * Null, too, on a fixed-cost fiş, which has no metal to carry a debt in.</p>
   */
  readonly currentAccountUnit = computed<SettlementUnit | null>(() =>
    this.isSettled() || !this.residualInMetal() ? null : this.residualMetal(),
  );

  /**
   * Whether the basket may be completed.
   *
   * Mirrors two of the refusals the backend would give, so the seller is stopped by a disabled button
   * rather than by a red toast after the tap: a document needs a drawer and something on it, and one
   * that does not settle needs a customer.
   *
   * <p><b>Not the third one.</b> `PosScreen.canComplete` wraps this with a further check — the
   * has-gram rate must be present — because that refusal belongs to the screen, not the draft: the
   * rate is a `PosScreen`-owned signal (`pureGoldRate`), not a fact about the basket itself. Read
   * `draft.canComplete()` directly and the rate check is silently skipped; `PosScreen` is the one
   * that must be asked.</p>
   */
  readonly canComplete = computed(
    () =>
      this.vaultId() !== null &&
      !this.isEmpty() &&
      (this.isSettled() || this.customer() !== null) &&
      this.givenAndTaken().length === 0,
  );

  /**
   * The valuables this basket both gives and takes — empty for every fiş there is.
   *
   * <p><b>A trade gives one thing and takes another.</b> A counter that owes the customer 5.000
   * hands over 5.000; it never counts out 70.000 and takes 65.000 back. Written both ways the fiş
   * describes two trades rather than one: the drawer's history shows the valuable leaving and the
   * same valuable arriving, the fiş lists it on both sides, and every reader of either is left to work
   * out that nothing was exchanged.</p>
   *
   * <p><b>Refused rather than folded, and this is the one place that decision shows.</b>
   * {@link coalesce} already folds a repeated row into one figure, and folding across the two sides
   * is the same thought — but only for money, where a lira is a lira. Ten grams given at 4.000 and
   * five taken at 4.100 have no fold that does not invent a unit price the seller never typed, which
   * is the rule that function states about itself. One answer for every substance beats a fold that
   * works for cash and refuses metal.</p>
   *
   * <p><b>Every tender counts, wherever it settles.</b> Card and transfer rows were left out once, on
   * the grounds that they never reach a drawer — true of the çekmece, and never the reason. What
   * washes is the <i>tenant's</i> holding: money at the tenant's bank is the same `CASH:TRY` as money in
   * the till, so 5.000 counted out against 5.000 arriving on a card leaves the tenant holding exactly
   * what it held.</p>
   *
   * <p><b>Two tenders never collide with each other</b>, because the comparison runs between what the
   * basket gives and what it takes — a ring paid half in notes and half on a card has nothing on the
   * given side to pair with. The server holds the same rule — see `SaleLines.GivenAndTaken` — and this
   * one only spares the seller a refusal at the very end.</p>
   */
  readonly givenAndTaken = computed<ValuableRef[]>(() => {
    const given = this.items()
      .map(itemAsset)
      .filter((asset) => asset !== null);

    if (given.length === 0) return [];

    const clashing: ValuableRef[] = [];

    for (const tender of this.tenders()) {
      const taken = tenderAsset(tender);
      const isClash = given.some((asset) => isSameValuable(asset, taken));

      if (isClash && !clashing.some((seen) => isSameValuable(seen, taken))) clashing.push(taken);
    }

    return clashing;
  });

  /**
   * Whether {@link netGivenAndTaken} can settle every collision exactly.
   *
   * <p>False wherever netting would have to invent a figure the seller never typed, which is the bar
   * {@link coalesce} already holds itself to. Four things fail it, each for its own reason. A
   * <b>payment rail</b> on the takings side: a slip has a counterpart the tenant does not own — a line
   * on the bank's own statement — and only the person at the counter knows whether one was run, so a
   * button must never make it disappear. <b>The same valuable on two rows of one side</b>: nothing
   * says which of them the netting comes off. A <b>lot price on the row that would survive</b>: a lot
   * price is the line's total rather than a rate, so it does not shrink when its quantity does.
   * <b>Two different rates</b>: a çeyrek sold at 11.250 against one bought back at 10.900 is the
   * tenant's spread, and folding them onto the survivor's price would hand that ₺350 to the customer
   * with nothing said — see {@link netsAtTheSameMoney}.</p>
   *
   * <p>The refusal stands in all four, and the seller writes the difference themselves.</p>
   */
  readonly canNet = computed(() => this.netPairs() !== null);

  /**
   * The one row on each side behind every collision, by index — or null while any of them cannot be
   * netted exactly.
   *
   * <p>Computed rather than worked out inside {@link netGivenAndTaken}, so what enables the button and
   * what the button does are one decision read twice. A screen that offers a fold and then declines to
   * perform it is the shape this avoids.</p>
   */
  private readonly netPairs = computed<readonly NetPair[] | null>(() => {
    const clashing = this.givenAndTaken();

    if (clashing.length === 0) return null;

    const items = this.items();
    const tenders = this.tenders();
    const pairs: NetPair[] = [];

    for (const asset of clashing) {
      const given = indicesOf(items, (line) => {
        const carried = itemAsset(line);

        return carried !== null && isSameValuable(carried, asset);
      });
      const taken = indicesOf(tenders, (line) => isSameValuable(tenderAsset(line), asset));

      if (given.length !== 1 || taken.length !== 1) return null;

      const item = items[given[0]];
      const tender = tenders[taken[0]];

      if (!foldableTender(tender)) return null;

      // Only the row that survives has to price per unit. The one that goes away entirely takes its
      // own basis with it, so a lot there costs nothing.
      const survivor =
        item.quantity > tender.quantity ? item : tender.quantity > item.quantity ? tender : null;

      if (survivor !== null && survivor.basis !== 'PerUnit') return null;

      if (!netsAtTheSameMoney(item, tender)) return null;

      pairs.push({ item: given[0], tender: taken[0] });
    }

    return pairs;
  });

  /**
   * Rewrites each collision as the one line the counter actually handed over.
   *
   * <p>₺1.500 counted out against ₺1.000 taken back is a payment of ₺500: the smaller row goes, the
   * larger keeps the difference, and an equal pair leaves nothing behind because nothing moved. Only
   * the quantity changes, and it is the figure both rows are already denominated in — the money on a
   * par line, the substance on any other — so nothing here is converted.</p>
   *
   * <p>Does nothing while {@link canNet} is false. Both baskets are rewritten in one pass rather than
   * through {@link removeItem} and {@link updateTender}: every index in the plan is an index into the
   * basket as it stands, and removing one row would move the rest out from under the others.</p>
   */
  netGivenAndTaken(): void {
    const pairs = this.netPairs();

    if (pairs === null) return;

    const items = [...this.items()];
    const tenders = [...this.tenders()];
    const droppedItems = new Set<number>();
    const droppedTenders = new Set<number>();

    for (const pair of pairs) {
      const item = items[pair.item];
      const tender = tenders[pair.tender];
      const net = round(item.quantity - tender.quantity);

      if (net > 0) {
        items[pair.item] = { ...item, quantity: net };
        droppedTenders.add(pair.tender);
      } else if (net < 0) {
        tenders[pair.tender] = { ...tender, quantity: -net };
        droppedItems.add(pair.item);
      } else {
        droppedItems.add(pair.item);
        droppedTenders.add(pair.tender);
      }
    }

    this.items.set(coalesce(items.filter((_, index) => !droppedItems.has(index))));
    this.tenders.set(
      coalesce(
        tenders.filter((_, index) => !droppedTenders.has(index)),
        foldableTender,
      ),
    );
  }

  /**
   * Puts a line a dialog built in the basket, or refuses one of another kind and says so by
   * returning false — the screen owns the words, the basket owns the rule.
   *
   * <p>A line that begins the basket may leave it needing a lock of its own: {@link beginWith}.</p>
   */
  addItem(item: DraftItem): boolean {
    return this.landItem(item, this.tookNoLock(itemAsset(item)));
  }

  /** As {@link addItem}, for what the customer hands over. */
  addTender(tender: DraftTender): boolean {
    return this.landTender(tender, this.tookNoLock(tenderAsset(tender)));
  }

  private landItem(item: DraftItem, fromASurfaceWithNoLock: boolean): boolean {
    if (!this.admits(kindOfItem(item))) return false;

    this.beginWith(item, fromASurfaceWithNoLock);
    this.items.update((lines) => coalesce([...lines, item]));
    return true;
  }

  private landTender(tender: DraftTender, fromASurfaceWithNoLock: boolean): boolean {
    if (!this.admits(kindOfTender(tender))) return false;

    this.beginWith(tender, fromASurfaceWithNoLock);
    this.tenders.update((lines) => coalesce([...lines, tender], foldableTender));
    return true;
  }

  /**
   * Whether a line a dialog built came from one that took no lock: money in the fiş's own currency.
   * The dialog shows no price for it and its opening is not a pricing action — {@link opensOnAQuote},
   * read off the line that came out rather than off what the dialog opened on.
   */
  private tookNoLock(asset: ValuableRef | null): boolean {
    return asset !== null && isPricedAtPar(asset.kind, asset.currency, this.currency());
  }

  /**
   * Takes the basket's own lock as its first line lands, when that line did not bring one.
   *
   * <p><b>A basket with a line in it holds a lock that was taken for this basket.</b> Everything
   * else leans on that: the rate read out beside the residual is the lock's, "Kur eskidi" means a
   * rate in the basket has run out, and the fiş is sealed on the lock the seller was shown. A wire
   * in lira saved as the first line used to leave the basket on whatever the holder happened to
   * hold — nothing, so "Tamamla" opened a lock and sealed at a rate nobody had read out; a lapsed
   * lock from a tray opened and shut, so the basket was stale the moment it began; or that lock
   * still live, minutes old, to run out mid-sale.</p>
   *
   * <p><b>The line itself says whether it brought a lock.</b></p>
   * <ul>
   *   <li><b>It carries a label</b>: that figure was read on the basket's lock — a tray's tile, a
   *       quote, a scanned piece — and nothing is done. This holds for a price argued by hand in a
   *       dialog whose quote had answered: the label is the lock's answer, whatever is in the box.
   *       And if that lock has lapsed since, stale is the truth; a new one taken quietly would seal
   *       the figure on a snapshot it was not read from.</li>
   *   <li><b>No label, from a dialog on money at par</b> (`fromASurfaceWithNoLock`): the dialog
   *       took no lock, so whatever is held is not this basket's. A new one, always.</li>
   *   <li><b>No label otherwise</b> — a tile at par, a price typed by hand where nothing quoted —
   *       came from a surface that did ask for the basket's lock: a tray as it opened, a quoting
   *       dialog, a scan. A live lock is that one, and stays — a dialog is shown no lock of an
   *       empty basket's that it did not ask for itself ({@link lineLock}). Only with none live —
   *       it would not open, or it ran out with the dialog still up — does the basket take a new
   *       one; nothing in the line was read on the old.</li>
   * </ul>
   *
   * <p><b>The line lands at once and the lock follows.</b> Nobody waits on it here. Until it is
   * here the basket prices nothing (`liveId` is null), is not stale, and "Tamamla" is greyed — and
   * stays so until the rate on screen has been read on it ({@link sealsAtRateReadOn}). If it will
   * not open, the interceptor says so and the basket is left needing its rate renewed —
   * {@link rateStale}.</p>
   */
  private beginWith(line: { labelPrice: number | null }, fromASurfaceWithNoLock: boolean): void {
    if (!this.isEmpty() || line.labelPrice !== null) return;
    if (!fromASurfaceWithNoLock && this.rateLock.liveId() !== null) return;

    void this.rateLock.begin().catch(() => undefined);
  }

  removeItem(index: number): void {
    this.items.update((lines) => lines.filter((_, i) => i !== index));
  }

  removeTender(index: number): void {
    this.tenders.update((lines) => lines.filter((_, i) => i !== index));
  }

  /**
   * Replaces one row in place, keeping its position in the basket.
   *
   * <p>By index rather than by identity, and the whole line rather than a patch: a row is what the
   * dialog that built it emitted, so re-editing it emits the same shape again. Splicing at the same
   * index is what keeps the basket in the order the seller filled it — appending the edited row
   * would shuffle the list under their thumb every time they corrected a price.</p>
   */
  updateItem(index: number, item: DraftItem): void {
    this.items.update((lines) => coalesce(lines.map((line, i) => (i === index ? item : line))));
  }

  updateTender(index: number, tender: DraftTender): void {
    this.tenders.update((lines) =>
      coalesce(
        lines.map((line, i) => (i === index ? tender : line)),
        foldableTender,
      ),
    );
  }

  /**
   * A valuable the counter is handing over, entered from the palette.
   *
   * <p><b>A valuable already on the fiş grows its own line</b> — the first one priced per unit — and
   * keeps the price it was agreed at: two taps are two çeyrek on one row, not two rows of one, and the
   * board may have moved between the taps. A lot is passed over, because its price is the whole line
   * and one more piece on it would change nothing the customer pays.</p>
   *
   * <p><b>A new line opens at `price`</b>, the board's figure for one unit. With none — the feed is
   * down, or nothing quotes this valuable — nothing is added at zero: the answer is `needsPrice`, and
   * the screen asks the seller for one.</p>
   *
   * <p>The fiş kind is asked first, so a silver bar on a gold fiş is refused before anyone is asked to
   * price it.</p>
   */
  enterItem(entry: ValuableEntry, price: number | null, label: string): EntryOutcome {
    const index = plainLineOf(this.items(), itemAsset, entry.ref);

    if (index !== -1) {
      this.updateItem(index, grown(this.items()[index], entry));
      return 'entered';
    }

    if (!this.admits(kindOfValuable(entry.ref.kind))) return 'wrongKind';
    if (price === null) return 'needsPrice';

    // A tile: its tray asked for the basket's lock as it opened — see `beginWith`.
    this.landItem(
      {
        productId: null,
        ...entry.ref,
        quantity: entry.quantity,
        basis: 'PerUnit',
        price,
        labelPrice: this.labelOf(entry.ref, price),
        productKind: null,
        description: null,
        label,
      },
      false,
    );

    return 'entered';
  }

  /**
   * As {@link enterItem}, for what the customer hands over — booked under the tender of its own
   * substance, and never onto a card slip or a wire: those are money too, but each has a line on the
   * bank's statement that counter cash must not be added to.
   */
  enterTender(entry: ValuableEntry, price: number | null, label: string): EntryOutcome {
    const index = plainLineOf(this.tenders(), counterAsset, entry.ref);

    if (index !== -1) {
      this.updateTender(index, grown(this.tenders()[index], entry));
      return 'entered';
    }

    // A substance is taken under the tender spelled like it. One substance has no tender at all —
    // unbarcoded jewellery goes on no fiş — and the taking tray offers tenders only, so the null is
    // the type saying so rather than a tap that can happen.
    const tenderKind = tenderOfSubstance(entry.ref.kind);

    if (tenderKind === null || !this.admits(kindOfValuable(entry.ref.kind))) return 'wrongKind';
    if (price === null) return 'needsPrice';

    this.landTender(
      {
        tenderKind,
        ...entry.ref,
        quantity: entry.quantity,
        basis: 'PerUnit',
        price,
        labelPrice: this.labelOf(entry.ref, price),
        card: null,
        settlementVaultId: null,
        bankAccountLabel: null,
        description: null,
        label,
      },
      false,
    );

    return 'entered';
  }

  /**
   * A barcoded piece the scanner read, entered at its label — the price the server answered for it
   * on the basket's lock.
   *
   * <p><b>{@link enterItem}'s rule, for a piece.</b> With no label — nothing prices the piece on
   * this lock, which is a feed outage, and the server answers no price for it — nothing is added
   * at zero. A piece used to go in at ₺0,00 there: a line that could be completed, with no floor
   * on the server to stop it. The answer is `needsPrice`, and the screen asks the seller for one
   * ({@link pricedByHand}).</p>
   *
   * <p>The fiş kind is asked first, as it is for a valuable: a silver bracelet on a gold fiş is
   * refused before anyone is asked to price it.</p>
   */
  enterPiece(piece: ScannedPiece, label: number | null): EntryOutcome {
    if (!this.admits(piece.productKind)) return 'wrongKind';
    if (label === null) return 'needsPrice';

    this.landItem({ ...piece, price: label, labelPrice: label }, false);

    return 'entered';
  }

  /**
   * The label a line entered from the palette carries: the board's price for one unit, which is the
   * tenant's own — and none for money in the fiş's own currency, whose price is its face and never
   * moves with a rate.
   */
  private labelOf(ref: ValuableRef, price: number): number | null {
    return isPricedAtPar(ref.kind, ref.currency, this.currency()) ? null : price;
  }

  /** One piece more or less on a counted row — never below one; taking it away is removing it. */
  stepItem(index: number, delta: 1 | -1): void {
    const line = this.items()[index];
    if (line) this.updateItem(index, stepped(line, delta));
  }

  stepTender(index: number, delta: 1 | -1): void {
    const line = this.tenders()[index];
    if (line) this.updateTender(index, stepped(line, delta));
  }

  /** True when this exact product is already in the basket — one row is one physical piece. */
  hasProduct(productId: number): boolean {
    return this.items().some((line) => line.productId === productId);
  }

  /**
   * The lock a pricing action runs on — a code scanned, a tray of priced tiles opening, or a line
   * dialog that quotes: as it opens ({@link lockForLine}), or as its selection turns to something
   * that needs a price and it has been shown no lock to ask it on ({@link lockForOpenLine}).
   *
   * <p><b>Only what needs a price is a pricing action.</b> A dialog on money in the fiş's own
   * currency shows none and takes no lock as it opens. The basket takes its own as that dialog's
   * line lands in it — `beginWith` — so a basket with a line in it always has a lock of its own, or
   * one on its way.</p>
   *
   * <p><b>An empty basket takes a new one, every time.</b> Nothing was priced on the one it may
   * still be holding — a dialog opened and closed again, a piece that was refused — so there is no
   * reason to price the next customer at a rate from minutes ago. Two actions that overlap share one
   * open: see `RateLockHolder.renew`.</p>
   *
   * <p><b>And if that new one will not open, it holds none</b> (`RateLockHolder.fresh`). The one
   * left behind used to stay, live, and the tray or the dialog that had just asked for a new lock
   * priced its first line on it. The interceptor has reported the open; with no lock a tray's
   * tiles carry no price and a dialog's price line says the price could not be read, with its
   * retry (`ValuableQuote.failed`); the rate read-out goes back to the rate of the moment, as on a
   * till that has priced nothing; and the next pricing action — that retry, a tray opened, a piece
   * scanned, a dialog that quotes — asks again.</p>
   *
   * <p><b>A basket with a line in it keeps its own.</b> That is the point of the lock. When that one
   * has lapsed this rejects with `RateLockLapsed` rather than quietly opening another: the lines
   * already here were priced on the old one, and only a renewal — which reads them again — may move
   * the basket to a new rate. The same answer for a basket whose own lock would not open
   * ({@link rateStale}): one way through, the renewal, whichever of the two it is. One still on its
   * way is waited for.</p>
   */
  lockForPricing(): Promise<string> {
    if (this.isEmpty()) return this.rateLock.fresh();

    return this.ownLock();
  }

  /**
   * Whether the line dialog that is open has asked for the basket's lock: as it opened on
   * something that needs a price ({@link lockForLine}), or since, when its selection turned to
   * something that does ({@link lockForOpenLine}).
   *
   * <p><b>True only while that dialog is open, and the basket sees to it itself</b>: it is
   * forgotten as the dialog closes ({@link lineClosed}) and as the basket is {@link reset}. It
   * used to be forgotten only by the next opening starting over, so the rule rested on every
   * opener calling {@link lockForLine} first — and one that did not was shown whatever the
   * holder was left holding, with nothing to say so.</p>
   */
  private readonly lineAsked = signal(false);

  /**
   * Whether an open line dialog is shown what the holder holds: always under lines, where that is
   * the basket's own lock, and over an empty basket only once the dialog has asked for a lock
   * itself — see {@link lineLock}.
   */
  private readonly lineSeesLock = computed(() => !this.isEmpty() || this.lineAsked());

  /**
   * The basket's rate lock as an open line dialog is shown it — what its quote is asked on, waits
   * for, and reads as run out.
   *
   * <p><b>Over an empty basket a dialog is shown only a lock it asked for.</b> What the holder
   * holds there was left by a pricing action nothing came of. Handed it, "Havale" opened on lira
   * and turned to dollars found a tray's lock from minutes ago live, asked for none, and its line
   * began the basket on that one — the first price told at a rate up to ten minutes old, by the
   * one door {@link beginWith} cannot see: the line arrives labelled. So a dialog that has not
   * asked is shown nothing at all: no id, and nothing of an open another action has in flight or
   * of a lock that has run out, either of which would have it wait on, or call lapsed, a lock it
   * is never going to be shown. The moment its quote wants a price it finds none, asks
   * ({@link lockForOpenLine}), and from then on is shown what it asked for.</p>
   *
   * <p><b>Under lines it is the basket's own lock, asked for or not</b> — every price that enters
   * a basket is read on the lock that basket holds.</p>
   *
   * <p><b>`expired` is "the rate has to be renewed first"</b>: the lock shown has run out, or —
   * under lines — the basket holds none because its own would not open ({@link rateStale}). The
   * bar says "Kur eskidi · Kuru yenile" for both, and so does a dialog still up at that moment:
   * no lock it could ask for would be given ({@link lockForPricing}).</p>
   *
   * <p><b>Handed to the dialog as it is — signals, not three values read off it.</b> A dialog's
   * quote asks for its lock from an effect, and what it is shown has to be true for the pass that
   * draws next. Values bound in a template are a pass behind; read through this object, the
   * answer to the ask is seen the moment it is given. See `ItemDialog.lock`.</p>
   *
   * <p><b>And what the dialog's quote has to tell the basket, it tells this same object</b>: that
   * it wants a price and has no lock to ask it on ({@link LineLock.need}), and that the server no
   * longer knows the lock it asked on ({@link LineLock.refuse}). Each used to leave the dialog as
   * an output for the screen to carry here, word for word, once per dialog — two relays for two
   * sentences the basket was always the one to hear.</p>
   */
  readonly lineLock: LineLock = {
    id: computed(() => (this.lineSeesLock() ? this.rateLock.liveId() : null)),
    opening: computed(() => this.lineSeesLock() && this.rateLock.opening()),
    expired: computed(() => this.lineSeesLock() && (this.rateLock.expired() || this.rateStale())),
    need: () => void this.lockForOpenLine().catch(() => undefined),
    refuse: (rateLockId) => this.rateLock.refuse(rateLockId),
  };

  /**
   * A line dialog opens on `named` — the row it corrects, else the tile it was opened from, else
   * nothing — and takes the lock its opening needs: {@link lockForPricing} when what it opens on
   * needs a price ({@link opensOnAQuote}), and none when it does not. Resolves with the lock, or
   * with null where none was taken.
   *
   * <p><b>An opening starts over.</b> Whether the dialog before this one asked for a lock says
   * nothing about this one: opened on the fiş's own money it has asked for none, and is shown none
   * of an empty basket's ({@link lineLock}). That does not rest on this being called — the dialog
   * before took what it asked for with it as it closed ({@link lineClosed}).</p>
   *
   * <p>Rejects as {@link lockForPricing} does. A basket whose rate has to be renewed is the
   * screen's to refuse before it gets here.</p>
   */
  lockForLine(
    kind: ValuableKind,
    named: Pick<ValuableRef, 'currency'> | null,
  ): Promise<string | null> {
    const needsPrice = opensOnAQuote(kind, named, this.currency());

    this.lineAsked.set(needsPrice);

    return needsPrice ? this.lockForPricing() : Promise.resolve(null);
  }

  /**
   * The open line dialog's quote wants a price and was shown no lock to ask it on — a line opened
   * on the fiş's own money and turned to something that has a rate, or one whose lock would not
   * open, asked for again from the retry beside its price. A pricing action like any other, a
   * moment after the opening: {@link lockForPricing}, so a new lock over an empty basket, whatever
   * is held, and the basket's own under lines.
   *
   * <p>From here the dialog is shown the lock it asked for ({@link lineLock}), and every later
   * price in that opening finds it live and asks for nothing.</p>
   */
  lockForOpenLine(): Promise<string> {
    this.lineAsked.set(true);

    return this.lockForPricing();
  }

  /**
   * The line dialog has closed — saved, cancelled, or dismissed any other way.
   *
   * <p>What it asked for was its own for as long as it was open. Over an empty basket the lock it
   * took is nobody's from here: the next dialog is shown none of it until it asks for one itself
   * ({@link lineLock}), whether or not anything told the basket that it opened. Under lines there
   * is nothing to forget — a dialog there is shown the basket's own lock, asked for or not.</p>
   *
   * <p>The lock itself is left as it is. Nothing was priced on it, and the next pricing action
   * of an empty basket takes a new one anyway ({@link lockForPricing}).</p>
   */
  lineClosed(): void {
    this.lineAsked.set(false);
  }

  /**
   * The lock a fiş of this basket is sealed on: the basket's own — the one its prices were read on,
   * and the one whose rate the seller was shown.
   *
   * <p><b>Never opened here.</b> A basket takes its lock as it begins, so by "Tamamla" it holds one
   * or has one on its way; that one is waited for, never doubled. A lock opened as the fiş was sent
   * would seal it at a rate nobody had read out — the gram figure beside the residual came from
   * another reading. For the same reason the till does not offer "Tamamla" at all while that lock
   * is on its way, nor before the rate on screen is its own: {@link sealsAtRateReadOn}.</p>
   *
   * <p>Rejects with `RateLockLapsed` when the basket's own has run out — a fresh one would seal the
   * old prices at a new rate without the seller ever being asked, which is the question a renewal
   * exists to put — and when the basket holds none because its own would not open
   * ({@link rateStale}).</p>
   */
  lockForSealing(): Promise<string> {
    return this.ownLock();
  }

  /**
   * Whether a rate read on `readOn` — a lock's id, null for one read on no lock, or `undefined`
   * while the read-out has read nothing yet — is the rate a fiş of this basket would be sealed at:
   * the basket's lock is here, and it is the one that reading came from.
   *
   * <p><b>Nothing read yet is never that rate</b>, whatever the basket holds: `undefined` is no
   * lock's id, and it is not "read on no lock" either — a basket holding none does not match it.
   * A rate may be in force all the same, typed after an earlier read failed, and the lock being
   * asked may hold another (`PureGoldRate.rateReadOn`).</p>
   *
   * <p><b>What "Tamamla" waits on, beside the rest.</b> A basket takes its lock a moment after its
   * first line ({@link beginWith}), and a renewal moves it to another; the rate read-out then
   * reads its figure on the new lock, one round trip more. Until it has, the rate on screen — and
   * the gram figure worked out from it — is the reading before, and a tap inside those two trips
   * sealed a has figure other than the one shown. So not while a lock is on its way: what is held
   * then is in sight only to be replaced, and the read-out's figure may well be its. And not until
   * the read-out's figure is the held lock's own (`PureGoldRate.rateReadOnChange`).</p>
   *
   * <p><b>It cannot stick.</b> A lock that would not open leaves the basket holding none, which
   * is {@link rateStale} and the bar's renewal; a read-out's ask in flight ends as an answer or
   * as a failure; and one whose ask failed reports the lock it was handed, with its box to type
   * the rate in.</p>
   */
  sealsAtRateReadOn(readOn: string | null | undefined): boolean {
    return !this.rateLock.opening() && this.rateLock.id() === readOn;
  }

  /**
   * The lock of a basket with lines in it: the one it holds live, or the one on its way. Rejects
   * as a lapsed lock does while the rate has to be renewed first — {@link rateStale}.
   */
  private ownLock(): Promise<string> {
    return this.rateStale() ? Promise.reject(new RateLockLapsed()) : this.rateLock.ensure();
  }

  /**
   * Whether a price read on `rateLockId` may enter the basket: only while that is the lock the
   * basket holds, live.
   *
   * <p>A price belongs to the lock it was read on. The basket can leave a lock while a price is in
   * flight — the sale before it completed and the basket was reset, or an empty basket took a new
   * lock for another pricing action — and a line priced on a lock the basket does not hold would be
   * sealed at a rate it was never quoted at.</p>
   */
  pricedOnHeldLock(rateLockId: string): boolean {
    return this.rateLock.liveId() === rateLockId;
  }

  /**
   * Whether prices read for a basket, on a lock, are still an answer about this one: the lock is
   * still held live, and nothing has been written to the baskets since the read.
   *
   * <p><b>The basket owns this rule, so no caller can forget it</b> — and so the screen that draws
   * a renewal's two buttons and {@link reprice}, which installs the one that is tapped, ask the
   * same question in the same words. A renewal is read across an await, and the basket moves
   * meanwhile. Two things make it an answer about something else: the basket left the lock the
   * prices were read on ({@link pricedOnHeldLock} — reset, renewed, or a new lock opening), or a
   * line was added, dropped or corrected since the read.</p>
   *
   * <p><b>Identity is the right comparison.</b> Every write to the baskets — {@link addItem},
   * {@link removeItem}, {@link updateItem}, the tender twins, a plan applied, {@link reset} — sets a
   * new array and none edits one in place, so "the same array" is exactly "nothing was written".
   * No field-by-field comparison could be as cheap, or as sure to notice a correction.</p>
   */
  isReadFor(readFor: Baskets, rateLockId: string): boolean {
    return (
      this.pricedOnHeldLock(rateLockId) &&
      this.items() === readFor.items &&
      this.tenders() === readFor.tenders
    );
  }

  /**
   * Installs a rate renewal's outcome, but only into the basket it was worked out for.
   *
   * <p>`outcome` is what to install — a renewal's `kept` or `moved`. `readFor` is the basket the tenant
   * prices were read for: the very two arrays that went into `readTenantPrices` and `renewalOf`.
   * `rateLockId` is the lock those prices were read on. Returns whether it was installed; a refusal
   * leaves the basket exactly as it was.</p>
   *
   * <p><b>Only while {@link isReadFor} holds.</b> The renewal pairs its prices to lines by index, so
   * installed into a basket that has moved it would put back what was dropped and drop what was
   * added.</p>
   *
   * <p>Lines only. The customer, the drawer and how the residual is carried are not the rate's to
   * touch. Folded like every other write to the baskets, so the rule that no two rows differ only in
   * quantity holds here too.</p>
   */
  reprice(outcome: Baskets, readFor: Baskets, rateLockId: string): boolean {
    if (!this.isReadFor(readFor, rateLockId)) return false;

    this.items.set(coalesce(outcome.items));
    this.tenders.set(coalesce(outcome.tenders, foldableTender));

    return true;
  }

  /**
   * Clears everything but the drawer, which the seller keeps working out of.
   *
   * <p>What a line dialog asked of the basket that is gone goes with it ({@link lineClosed}): the
   * next basket's lock is shown to no dialog that has not asked for it.</p>
   */
  reset(): void {
    this.customer.set(null);
    this.residualInMetal.set(false);
    this.notes.set('');
    this.items.set([]);
    this.tenders.set([]);
    this.rateLock.release();
    this.lineClosed();
  }
}

/**
 * The basket's rate lock as an open line dialog is shown it, and the two things that dialog's quote
 * tells the basket about it — see {@link SaleDraft.lineLock}.
 */
export interface LineLock {
  /** The lock the dialog's quote may be asked on right now, or null. */
  readonly id: Signal<string | null>;
  /** That lock is on its way: a wait, not an outage. */
  readonly opening: Signal<boolean>;
  /** The rate has to be renewed before anything more is priced. */
  readonly expired: Signal<boolean>;

  /**
   * The dialog's quote wants a price and has been shown no lock to ask it on, with none on its
   * way: a line opened on the fiş's own money and turned to something that has a rate — or its
   * lock would not open, and the seller has pressed the retry beside its price. A pricing action
   * like any other, a moment after the opening ({@link SaleDraft.lockForOpenLine}).
   *
   * <p><b>Nothing is said from here, and nothing comes back.</b> Which lock, and whether one may
   * be taken at all, is the basket's rule. A lock that would not open has been reported by the
   * interceptor; one that has lapsed under lines is said by the dialog itself, where its price
   * would be — "Kur eskidi" — and a toast over an open dialog would say it twice. Whatever comes
   * of the ask is read off {@link id}, {@link opening} and {@link expired}.</p>
   */
  need(): void;

  /**
   * The server no longer knows the lock a quote was asked on. By id, for the reason
   * `RateLockHolder.refuse` gives: an answer can arrive late, and a refusal of a lock the basket
   * has already left must not end the one it has taken since.
   */
  refuse(rateLockId: string): void;
}

/** Both baskets, as one value — what a rate renewal reads and what it hands back. */
export interface Baskets {
  readonly items: readonly DraftItem[];
  readonly tenders: readonly DraftTender[];
}

/** One collision, as the single row on each side that carries it. */
interface NetPair {
  readonly item: number;
  readonly tender: number;
}

/**
 * Whether folding a colliding pair onto its survivor leaves the fiş's money exactly where it was —
 * the one test that makes {@link SaleDraft.netGivenAndTaken} "only the quantity changes".
 *
 * <p>Asked of the money, not of the two prices. Equal prices are not enough — a lot row that goes
 * away carries a total, not a rate, so the same figure on both rows can still be two rates — and
 * unequal ones are not always a refusal: ₺1.000 paid out as a lot against ₺1.500 taken at par nets
 * to ₺500 exactly. What must not happen is the money moving: before the fold the pair comes to the
 * item's amount less the tender's, after it to what the survivor alone comes to, and the button is
 * offered only where those are the same figure.</p>
 *
 * <p>Only foldable tenders reach here, so a tender's money is its own line total: no card
 * commission stands between the two.</p>
 */
function netsAtTheSameMoney(item: DraftItem, tender: DraftTender): boolean {
  const before = round(lineTotal(item) - lineTotal(tender));
  const net = round(item.quantity - tender.quantity);
  const after =
    net > 0
      ? lineTotal({ ...item, quantity: net })
      : net < 0
        ? -lineTotal({ ...tender, quantity: -net })
        : 0;

  return after === before;
}

/** Every index whose row answers the predicate. */
function indicesOf<T>(lines: readonly T[], matches: (line: T) => boolean): number[] {
  return lines.flatMap((line, index) => (matches(line) ? [index] : []));
}

/**
 * What an entry — a palette tile, or a scanned piece — did to the basket: it went in, it needs a price
 * nothing could give, or it belongs on a fiş of another kind. The basket owns the rule; the screen owns
 * the words.
 */
export type EntryOutcome = 'entered' | 'needsPrice' | 'wrongKind';

/** The row a palette entry lands on — the first of this valuable priced per unit — or -1. */
function plainLineOf<T extends { basis: PriceBasis }>(
  lines: readonly T[],
  assetOf: (line: T) => ValuableRef | null,
  ref: ValuableRef,
): number {
  return lines.findIndex((line) => {
    const asset = assetOf(line);

    return asset !== null && line.basis === 'PerUnit' && isSameValuable(asset, ref);
  });
}

/** The quantity of the row a palette entry lands on, per valuable — zero where there is none. */
function entryLines<T extends { quantity: number; basis: PriceBasis }>(
  lines: readonly T[],
  assetOf: (line: T) => ValuableRef | null,
): ValuableStock {
  return {
    quantityOf: (ref) => {
      const index = plainLineOf(lines, assetOf, ref);

      return index === -1 ? 0 : lines[index].quantity;
    },
  };
}

/** What a takings row holds over the counter, or null for a rail — its money is at a bank. */
function counterAsset(line: DraftTender): ValuableRef | null {
  return settlesAtABank(line.tenderKind) ? null : tenderAsset(line);
}

/** A tap adds to the line; a typed weight or amount is the line — the drawer dialogs' rule too. */
function grown<T extends { quantity: number }>(line: T, entry: ValuableEntry): T {
  return { ...line, quantity: enteredQuantity(line.quantity, entry) };
}

function stepped<T extends { quantity: number }>(line: T, delta: 1 | -1): T {
  return { ...line, quantity: steppedQuantity(line.quantity, delta) };
}

/**
 * The substance a button opens a tray of, or null for a payment rail — a card or a wire is money at
 * a bank, asked in its own dialog.
 *
 * <p>Takes either side's buttons: the taking side offers tenders, which open the tray of what they
 * are made of, and the giving side offers substances, each its own tray.</p>
 */
export function trayKindOf(kind: ValuableKind | TenderKind): ValuableKind | null {
  if (!isTenderKind(kind)) return kind;

  return settlesAtABank(kind) ? null : tenderValuableKind(kind);
}

/**
 * Folds rows that differ in nothing but quantity into the first of them.
 *
 * <p>A seller takes 772 lira, then a moment later the last lira of change: that is one payment of 773
 * and the basket said so twice. Both baskets run through this, because they are mirror images and a
 * rule that tidied only one of them would be the reason they stopped looking alike.</p>
 *
 * <p><b>Only quantity may differ — every other field is compared.</b> Not a hand-written key of the
 * fields that seemed to matter: this file already carries the scar from that shape (see
 * {@link TENDER_SUBSTANCE}), and the next field added to `SaleTenderInput` would simply be left out
 * of the comparison, silently swallowing a three-instalment card line into a six-instalment one.
 * Written this way a new field narrows the fold on its own.</p>
 *
 * <p>That is also why prices are never blended. Ten grams of hurda at 4.000 and five at 4.100 stay two
 * rows: folding them would have to invent an average unit price the seller never typed and cannot
 * recognise. Two rows the seller can read beat one row they have to trust.</p>
 *
 * <p><b>Barcoded pieces never fold</b>, because `productId` is one of the fields compared — and one
 * piece cannot be in the basket twice anyway ({@link SaleDraft.hasProduct}). It matters that both are
 * true: {@link lineTotal} ignores a product row's quantity, so a fold there would double the count and
 * leave the money where it was.</p>
 *
 * <p>The survivor keeps the earlier row's position, on {@link SaleDraft.updateItem}'s reasoning — the
 * basket stays in the order the seller filled it.</p>
 */
function coalesce<T extends { quantity: number }>(
  lines: readonly T[],
  mayFold: (line: T) => boolean = () => true,
): T[] {
  const folded: T[] = [];

  for (const line of lines) {
    const twin = mayFold(line)
      ? folded.findIndex((kept) => mayFold(kept) && differsOnlyInQuantity(kept, line))
      : -1;

    if (twin === -1) folded.push(line);
    else folded[twin] = { ...folded[twin], quantity: round(folded[twin].quantity + line.quantity) };
  }

  return folded;
}

/**
 * Whether a takings row may be folded into an identical one.
 *
 * <p><b>Only what the drawer takes physically.</b> A card slip and a wire each have a counterpart
 * outside the fiş — a line on the bank's own statement — and two identical ones are two of those. A
 * customer paying 50.000 in two 25.000 swipes because the card will not take it in one go is an
 * ordinary afternoon here, and folding them makes the per-bank breakdown report a single transaction
 * where the bank reports two. That breakdown exists to be checked against the statement, so a fold
 * defeats the one thing it is for; the instalment note compounds it by printing a monthly figure for
 * a run nobody was ever charged.</p>
 *
 * <p>Cash and metal have no such counterpart — 772 lira and then the last lira of change really is
 * one payment of 773 — which is what folding was added for and still does.</p>
 */
function foldableTender(line: DraftTender): boolean {
  return !settlesAtABank(line.tenderKind);
}

/**
 * Structural equality over every field but `quantity`, taking the union of both rows' keys so a field
 * present on one and absent on the other counts as a difference rather than as a match.
 */
function differsOnlyInQuantity<T>(kept: T, incoming: T): boolean {
  const a = kept as Record<string, unknown>;
  const b = incoming as Record<string, unknown>;
  const fields = new Set([...Object.keys(a), ...Object.keys(b)]);

  fields.delete('quantity');

  for (const field of fields) {
    if (a[field] !== b[field]) return false;
  }

  return true;
}

/**
 * The valuable a sell-side row is made of, or null for barcoded stock.
 *
 * <p>Null is not a missing answer here: a scanned product is one physical piece out of the case, not
 * a quantity of a substance, which is exactly why {@link lineTotal} ignores its quantity. Callers
 * that name a row have to say what they print for it, and this makes them.</p>
 */
export function itemAsset(line: DraftItem): ValuableRef | null {
  return line.kind === null
    ? null
    : {
        kind: line.kind,
        currency: line.currency,
        purity: line.purity,
        goldCoinId: line.goldCoinId,
      };
}

/** The kind of fiş a sell-side line forces, or null when it fits any. */
export function kindOfItem(line: DraftItem): SaleKind | null {
  if (line.productId !== null) return line.productKind;

  return line.kind === null ? null : kindOfValuable(line.kind);
}

/** The kind of fiş a tender forces — read off what it is made of, not the button that was pressed. */
export function kindOfTender(line: Pick<DraftTender, 'tenderKind'>): SaleKind | null {
  return kindOfValuable(tenderValuableKind(line.tenderKind));
}

/**
 * Whether a line still stands at the tenant's own price, on either side of the counter.
 *
 * <p>What a rate renewal asks of every line: one at its label may move to the new label, and one
 * somebody argued is left exactly where the counter put it.</p>
 *
 * <p><b>Never a lot.</b> Under `Lot` the price is the whole line's money, a figure somebody agreed,
 * and it could only equal a unit price by accident. A barcoded piece is always `PerUnit`.</p>
 *
 * <p>Compared exactly, with no tolerance: both figures are the same number from the same answer, or
 * the seller typed one of them.</p>
 */
export function isAtLabel(line: {
  basis: PriceBasis;
  price: number;
  labelPrice: number | null;
}): boolean {
  return line.labelPrice !== null && line.basis === 'PerUnit' && line.price === line.labelPrice;
}

/**
 * The substance a tender row is made of — a card slip and a wire are both money, which is what
 * {@link tenderValuableKind} is for.
 */
export function tenderAsset(line: DraftTender): ValuableRef {
  return {
    kind: tenderValuableKind(line.tenderKind),
    currency: line.currency,
    purity: line.purity,
    goldCoinId: line.goldCoinId,
  };
}

/** A line's money, fully resolved. The mirror of the domain's `LinePricing`. */
export interface LinePricing {
  readonly quantity: number;
  readonly unitPrice: number;
  readonly amount: number;
}

/**
 * Resolves the two figures the counter did not say from the one it did.
 *
 * <p>Mirrors `LinePricing.Of` — same branch, same rounding, one statement of the rule on each side of
 * the wire. It has to be a mirror rather than a guess: the basket prints this figure a second before
 * the fiş writes its own, and a seller who watches "kalan 0,01" refuse a sale that is paid in full
 * never trusts the till again.</p>
 *
 * <p><b>Under `Lot` the entered price is the answer</b>, and the unit price beside it is an
 * explanation that need not multiply back. That is the whole reason the basis travels: deriving a
 * lot price through a rounded unit price loses a kuruş, and the basket then hands that kuruş to
 * whichever line the seller fills next.</p>
 */
export function priceLine(basis: PriceBasis, quantity: number, price: number): LinePricing {
  if (basis === 'Lot') {
    const amount = round(price);

    return { quantity, unitPrice: roundUnitPrice(amount / quantity), amount };
  }

  const unitPrice = roundUnitPrice(price);

  return { quantity, unitPrice, amount: round(unitPrice * quantity) };
}

/** A line's money as the fiş will write it. A product row is one piece, whatever its quantity says. */
export function pricingOf(line: {
  productId?: number | null;
  quantity: number;
  basis: PriceBasis;
  price: number;
}): LinePricing {
  return line.productId != null
    ? priceLine('PerUnit', 1, line.price)
    : priceLine(line.basis, line.quantity, line.price);
}

/**
 * What a tender actually settles — for a card, the money the bank will deposit.
 *
 * <p><b>A fiş is closed by money the tenant has, not by money it was promised.</b> Summed at the charge,
 * ₺500 counted across the counter against a ₺500 card slip read as square while the drawer was nine
 * lira short, and on a fiş that hands over cash rather than a ring there is no margin for the
 * difference to hide inside.</p>
 *
 * <p>Customer-borne, the terminal was given more to cover the cut, so the deposit is the typed figure
 * and nothing changes. Store-borne, the deposit is short by the cut and the fiş stands open by it —
 * which the counter settles in cash, the way the trade does, because adding a commission to what the
 * cardholder is charged is what 5464/17 forbids.</p>
 *
 * <p>Every other instrument arrives whole, so the fall-through is the line itself.</p>
 */
export function tenderSettles(line: DraftTender): number {
  const amount = lineTotal(line);

  return (
    cardSettlement(amount, line.card?.commissionRate ?? null, line.card?.bearer ?? null)
      ?.netToStore ?? amount
  );
}

/**
 * What the line comes to. Exported because the counter screen prints it per row and once had its own
 * copy — the same rounding written twice, both claiming to mirror the backend.
 */
export function lineTotal(line: {
  productId?: number | null;
  quantity: number;
  basis: PriceBasis;
  price: number;
}): number {
  return pricingOf(line).amount;
}

/**
 * What a line comes to while it is still being typed — zero until both halves are there.
 *
 * Shares {@link round} with the basket totals on purpose: a dialog that rounded differently would
 * show one number and add another, and the two are read within a second of each other.
 */
export function lineTotalOf(
  basis: PriceBasis,
  quantity: number | null,
  price: number | null,
): number {
  return quantity !== null && price !== null && quantity > 0
    ? priceLine(basis, quantity, price).amount
    : 0;
}

/**
 * The outstanding amount, but only where it is the number the quantity box is actually asking for.
 *
 * <p>A money line's quantity <i>is</i> an amount of money and its unit price is the rate, so the
 * residual belongs in the quantity box — and only while the line is denominated in the document's own
 * money. On a dollar line against a lira fiş the same figure is a fortyfold error; on a gram of scrap
 * it is a weight.</p>
 *
 * <p><b><code>suggested</code> is taken as a getter and read {@link untracked}, and that is
 * load-bearing.</b> A `linkedSignal`'s computation subscribes to whatever it reads, so a tracked read
 * of the residual would re-seed the dialog — clearing the karat and the price the seller had already
 * chosen — every time a line landed in either basket. The suggestion is what was outstanding when the
 * dialog opened, which is the moment it means anything. Passing the value instead of the getter would
 * put that read back at the call site, which is where it was tracked before and where both dialogs
 * had their own copy of this paragraph to keep in step.</p>
 *
 * <p>The other arguments are read by the caller on purpose: the kind and the document currency
 * <i>should</i> re-seed the box when they change, and they are what the dialog's own `source` already
 * watches.</p>
 */
export function seededQuantity(
  kind: ValuableKind,
  lineCurrency: SettlementUnit,
  documentCurrency: DisplayCurrency,
  suggested: () => number | null,
): number | null {
  if (!isPricedAtPar(kind, lineCurrency, documentCurrency)) return null;

  const outstanding = untracked(suggested);

  return outstanding !== null && outstanding > 0 ? outstanding : null;
}

/**
 * Whether what a line dialog opens on needs a price asked for it — the one thing that makes its
 * opening a pricing action, and so the one reason it takes the basket's lock.
 *
 * <p><b>Everything does but money in the fiş's own currency.</b> A lira against a lira has no rate:
 * a wire, a card slip, lira counted in or handed back as change. The dialog shows no price for any
 * of them and its quote asks nothing (`ValuableQuote.pricedAtPar`). A lock taken for one priced
 * nothing — and on an empty basket it was a new lock every time, with the price boards and the
 * rate read-out read again on it: four requests for each press on "Havale".</p>
 *
 * <p>`named` is what the dialog opens on, in the order the dialogs seed their own forms: the row
 * being corrected, else the tile it was opened from, else null — a new line nothing names, which
 * opens in the fiş's own money. Metal names no currency and is never money.</p>
 *
 * <p><b>The opening only.</b> A dialog opened on lira can be turned to dollars; its quote then asks
 * for the lock itself — {@link LineLock.need}. And a line saved from a dialog that took none begins
 * its basket on a lock of its own: {@link SaleDraft.addTender}.</p>
 */
export function opensOnAQuote(
  kind: ValuableKind,
  named: Pick<ValuableRef, 'currency'> | null,
  quoteIn: DisplayCurrency,
): boolean {
  return !isPricedAtPar(kind, named === null ? quoteIn : named.currency, quoteIn);
}

function sum(values: number[]): number {
  return round(values.reduce((total, value) => total + value, 0));
}

/**
 * Two decimals, away from zero — the same rule the backend rounds by.
 *
 * Without it a basket of three lines drifts by a kuruş against the fiş it produces, and the seller
 * watches "kalan 0,01" refuse to close a sale that is paid in full.
 *
 * <p>This used to be `Math.round((value + Number.EPSILON) * 100) / 100`, which mirrored the backend
 * on neither half of its claim. `Number.EPSILON` is 2.2e-16 — below the gap between adjacent doubles
 * for any value above about 1 — so adding it to a price changes nothing at all, and the multiply it
 * was meant to protect still lost the boundary. And `Math.round` rounds negatives the wrong way
 * outright. A purchase fiş residual of −2,345 read −2,34 under the seller's thumb and was written as
 * −2,35 by the fiş.</p>
 *
 * Exported for the line dialogs, which print a line's figures a second before the basket adds them
 * and have to round them the same way.
 */
export function round(value: number): number {
  return roundAwayFromZero(value, 2);
}

/**
 * A unit price, to {@link UNIT_PRICE_DECIMALS} places, away from zero — `ValuationMath.RoundUnitPrice`.
 *
 * <p>Its own rule rather than {@link round}, because a unit price can be a kur: a lira on a dollar fiş
 * is $0,0243, and the kuruş rule made it $0,02. The line's amount is still {@link round}.</p>
 */
export function roundUnitPrice(value: number): number {
  return roundAwayFromZero(value, UNIT_PRICE_DECIMALS);
}

/**
 * Money converted to grams of fine metal, rounded the way the ledger stores it.
 *
 * <p>Mirrors `ValuationMath.FineGramsOf` — three decimals, away from zero. This is the number the
 * seller says out loud before tapping "fişi tamamla" ("kalan 4,58 gram"), and the backend writes its
 * own figure from the same money and the same rate. A raw division here rounds differently at the
 * third decimal, so the preview and the fiş disagree about a debt the customer just agreed to.</p>
 *
 * <p>Signed, exactly as `FineGramsOf` is: a residual the tenant owes stays negative through the
 * conversion. That is the direction {@link round} used to get wrong — see its note.</p>
 *
 * <p>Beside {@link round} because it is the same kind of rule: mirror the backend's arithmetic
 * exactly, in the one place that is allowed to know it.</p>
 */
export function fineGramsOf(money: number, gramRate: number): number {
  return roundAwayFromZero(money / gramRate, 3);
}

/**
 * The two figures a card line has that its amount does not state: what the terminal must be charged,
 * and what the tenant is left with once the bank has taken its cut.
 *
 * <p>The line amount is neither of them, and which one it happens to equal depends on who bears the
 * commission — the whole reason both are computed here rather than left to a reader doing percentages
 * in their head at the counter.</p>
 *
 * <table>
 *   <tr><th>Bearer</th><th>Charged</th><th>Tenant keeps</th></tr>
 *   <tr><td>Store</td><td>the line</td><td>line × (1 − rate)</td></tr>
 *   <tr><td>Customer</td><td>line ÷ (1 − rate)</td><td>the line</td></tr>
 * </table>
 *
 * <p>The grossing-up is {@link grossUp}, which is where the reason it divides is written down.</p>
 *
 * <p>Null when there is nothing to say: no rate, a zero rate, or no bearer named.</p>
 *
 * <p><b>Null at 100% and over as well, whoever bears it</b> — {@link shareLeftAfter}. Customer-borne
 * it has no answer: no charge is large enough, and the alternative is an `Infinity` printed at a
 * counter. Store-borne it is no card anybody can save — the form refuses the rate — and yet the
 * figure stays in the box as typed, and the block drawn from that box read "Mağazaya kalan
 * −₺500,00", with a commission of ₺1.500, under a refused 150.</p>
 */
export function cardSettlement(
  lineAmount: number,
  commissionRate: number | null,
  bearer: CommissionBearer | null,
): CardSettlement | null {
  if (commissionRate === null || commissionRate <= 0 || bearer === null) return null;

  const shareLeft = shareLeftAfter(commissionRate);
  if (shareLeft === null) return null;

  if (bearer === 'Store') {
    const netToStore = round(lineAmount * shareLeft);

    return { charged: lineAmount, netToStore, commission: round(lineAmount - netToStore) };
  }

  const charged = grossUp(lineAmount, shareLeft);

  return { charged, netToStore: lineAmount, commission: round(charged - lineAmount) };
}

/**
 * The share of a charge the bank leaves the tenant at `commissionRate` — 0,975 at 2,5% — or null at
 * 100% and over, where it leaves nothing, or less than nothing.
 *
 * <p>The ceiling is exclusive, as `SaleTenderCardTerms.CommissionRateCeiling` is on the server, and
 * it is asked here once for both bearers: a rate that reaches it has no settlement at all. The
 * server's own arithmetic is kept total over a store-borne one, behind two validators that refuse
 * the rate before it gets there; this side has a box that can hold it, so it draws nothing.</p>
 */
function shareLeftAfter(commissionRate: number): number | null {
  const shareLeft = 1 - commissionRate / 100;

  return shareLeft > 0 ? shareLeft : null;
}

/**
 * What has to be charged so that `amount` is what is left of it, the bank leaving `shareLeft` of
 * every charge — see {@link shareLeftAfter}.
 *
 * <p><b>Grossing up divides; it does not multiply.</b> The bank takes its percentage of what was
 * actually charged, so `amount × (1 + rate)` leaves the tenant short by the commission on the commission
 * — 62 kuruş on a 1.000 TL sale at 2,5%, every time. Division is the exact inverse of
 * the server's `CardSettlement`, which is the arithmetic the fiş will be written with, and only it
 * makes "müşteri öder" true.</p>
 *
 * <p>A function of its own so that the sentence is written down once, beside the division it is
 * about: this is not arithmetic anyone re-derives correctly under a customer's gaze.</p>
 *
 * <p>Never asked at 100% and above, where no charge is large enough: there is no share left to
 * divide by, and {@link cardSettlement} has already said nothing.</p>
 */
function grossUp(amount: number, shareLeft: number): number {
  return round(amount / shareLeft);
}

export interface CardSettlement {
  /** What to key into the terminal. */
  readonly charged: number;
  /** What the tenant ends up with. Mirrors `SaleDocumentTender.NetAmount` exactly. */
  readonly netToStore: number;
  /**
   * What the bank keeps — `charged − netToStore`.
   *
   * <p><b>Named rather than left to be subtracted.</b> The two figures above are what the counter
   * reads out; the one the tenant argues about is the gap between them, and a seller looking at
   * ₺12.467 charged against ₺12.242,59 banked asked why they were not the same. That is exactly the
   * question the bearer answers, and answering it took an arithmetic nobody performs with a customer
   * waiting.</p>
   *
   * <p>Larger on a customer-borne card, and not by a rounding error: the bank takes its percentage
   * of the grossed-up charge, so its cut is a slice of a bigger number.</p>
   */
  readonly commission: number;
}

/** The buttons the tender basket offers, in the order the jeweler listed them on the call. */
export const TENDER_ORDER: readonly TenderKind[] = [
  'Gold',
  'GoldCoin',
  'CreditCard',
  'BankTransfer',
  'Cash',
  'SilverBar',
] as const;

/**
 * The glyph for a tender that is not a substance: money arriving down a wire rather than over the
 * counter. Everything else falls through to the icon its own metal already has, so the same drawer
 * of gold cannot show one icon on one basket and another on the other.
 *
 * <p><b>Icons only, never the rule.</b> "Does this settle at a bank" is {@link settlesAtABank}.
 * Asking it a second time as `kind in` this map is how the two came to be derived separately — and
 * a third rail tender added to the rule but given no icon would silently change what
 * {@link foldableTender} folds, merging two card slips the statement has to be checked against.</p>
 */
const RAIL_ICONS: Partial<Record<TenderKind, string>> = {
  CreditCard: 'pi-credit-card',
  BankTransfer: 'pi-building-columns',
};

export function tenderIcon(kind: TenderKind): string {
  return RAIL_ICONS[kind] ?? kindIcon(tenderValuableKind(kind));
}

/**
 * The tones the payment rails get, on the same reasoning as {@link RAIL_ICONS} above.
 *
 * <p>Falling through to `Cash`'s green — which is what {@link tenderValuableKind} would have made
 * them do — would have painted the three money buttons one colour, and they sit next to each other.
 * A rail is money, but it is not the till.</p>
 */
const PAYMENT_RAIL_TONES: Partial<Record<TenderKind, string>> = {
  CreditCard: 'text-tender-card',
  BankTransfer: 'text-tender-transfer',
};

/**
 * The tone that goes with {@link tenderIcon} — see {@link kindTone}.
 *
 * <p>Substances fall through to the tone their own metal already has, exactly as their icon does, so
 * one drawer of gold cannot read gold on one basket and something else on the other.</p>
 */
export function tenderTone(kind: TenderKind): string {
  return PAYMENT_RAIL_TONES[kind] ?? kindTone(tenderValuableKind(kind));
}

/**
 * The substance a tender is made of. Mirrors `TenderKindExtensions.ToValuableKind`.
 *
 * <p><b>A total record, deliberately not a switch with a default.</b> It was one, and adding
 * `SilverBar` to the enum silently mapped it to cash — the tender dialog would have asked which
 * currency a silver ingot was in and booked the line as banknotes. Nothing failed to compile and
 * nothing failed at runtime; the money would simply have landed in the wrong drawer. Written this
 * way, the next kind added to `TenderKind` cannot build until someone says what it is made of.</p>
 */
const TENDER_SUBSTANCE: Record<TenderKind, ValuableKind> = {
  Gold: 'Gold',
  GoldCoin: 'GoldCoin',
  SilverBar: 'SilverBar',
  Cash: 'Cash',
  CreditCard: 'Cash',
  BankTransfer: 'Cash',
};

export function tenderValuableKind(kind: TenderKind): ValuableKind {
  return TENDER_SUBSTANCE[kind];
}

/**
 * Whether a kind names a tender. Every tender is spelled like a substance or is a rail; one
 * substance — unbarcoded jewellery — is spelled like no tender, because no fiş takes it.
 */
function isTenderKind(kind: ValuableKind | TenderKind): kind is TenderKind {
  return kind in TENDER_SUBSTANCE;
}

/**
 * The tender a substance is taken under — the one spelled like it — or null for a substance no
 * tender is made of.
 */
export function tenderOfSubstance(kind: ValuableKind): TenderKind | null {
  return isTenderKind(kind) ? kind : null;
}

/** True for the one tender that is split over months. */
export function allowsInstalments(kind: TenderKind): boolean {
  return kind === 'CreditCard';
}

/**
 * True for a tender whose money reaches one of the tenant's accounts rather than the drawer.
 *
 * <p>Card as well as havale, mirroring `TenderKindExtensions.SettlesAtABank`. A card slip is
 * settled by the acquirer into an account, and without naming it the tenant cannot tie a day's POS
 * takings to the statement that pays for them — nor can the counter know which terminal's
 * commission sheet to read.</p>
 *
 * <p>The exact complement of "moves the drawer" today, and not by accident: money either arrives
 * over the counter or it arrives at a bank.</p>
 */
export function settlesAtABank(kind: TenderKind): boolean {
  return kind === 'CreditCard' || kind === 'BankTransfer';
}

/**
 * What each month costs on a run of instalments — the figure the customer asks for out loud.
 *
 * <p>Off the <b>charged</b> amount, never the line: on a customer-borne card the terminal was given
 * more than the goods came to, and it is the charge that gets divided into months. Null on a single
 * charge, where "1 × ₺1.000" is the total said twice.</p>
 *
 * <p>Deliberately not folded into {@link cardSettlement}: a 0% run over six months still has a
 * monthly figure worth printing, and that function answers null as soon as there is no commission.</p>
 */
export function monthlyInstalmentOf(charged: number, instalments: number | null): number | null {
  return instalments !== null && instalments > 1 ? round(charged / instalments) : null;
}
