import { HttpErrorResponse } from '@angular/common/http';
import type { Signal } from '@angular/core';
import type { ProductDto, ProductState, SaleKind, VaultSummaryDto } from '@core/api/models';
import { recordLapse } from '@shared/pricing/rate-lock';
import type { PieceArrival, SaleDraft, ScannedPiece } from './sale-draft';
import { kindOfProduct } from './sale-kind';

/**
 * Reads the piece a code names, priced on a named rate lock.
 *
 * <p>An interface, so the rule in this file is tested without a server: the screen answers it from
 * `scanProduct`, a spec from a function. It rejects as the request does — with a 404 for a code
 * nothing answers to, and with `RateLock.Expired` for a lock the server no longer knows.</p>
 */
export interface PieceReader {
  scan(code: string, rateLockId: string): Promise<ProductDto>;
}

/** What a scanned piece settles besides its line, once it is in the basket. */
export interface PieceLanding {
  /** The drawer the piece is sold through — see `SaleDraft.drawerFor`. */
  readonly drawerId: number;
  /** Typed rather than swept: its code is still in the box, to be cleared once it is answered. */
  readonly typed: boolean;
}

/**
 * A scanned piece nothing could price, held while the seller is asked for its price: the piece, and
 * what its scan had already settled for the moment it goes in.
 */
export interface UnpricedArrival extends PieceLanding {
  readonly piece: ScannedPiece;
}

/**
 * Why a piece that was found may not go on the fiş: it is already on it, it is in a state that
 * does not sell — named by the state itself — no drawer can be named for it, or the drawer the
 * till is on belongs to another store.
 *
 * <p>A reason, not a sentence: the screen owns the words, and keys them by this.</p>
 */
export type PieceRefusal =
  'duplicate' | Exclude<ProductState, 'Active'> | 'noDrawer' | 'wrongStore';

/**
 * What the till's screen is to a scan: the lock it prices on, the two things a piece waits for,
 * and the two things a scan does to the screen.
 */
export interface ScanTill {
  /**
   * The lock a pricing action runs on, or null when it may not run — said to the seller by the
   * till, in the words a tray and a line dialog are refused in. One rule for all three, and it is
   * the till's.
   */
  pricingLock(): Promise<string | null>;

  /**
   * True while the basket takes no scanned piece: a dialog of the till is up, or a fiş is on its
   * way. What a piece already on its way waits on.
   */
  readonly takesNoPiece: Signal<boolean>;

  /** True while any of the till's dialogs is up — what the scan that asked a price waits on. */
  readonly anyDialogOpen: Signal<boolean>;

  /**
   * Asks the seller the price of a piece nothing could price: the piece's own dialog opens on an
   * empty box. Saved, the till puts the piece in at the figure typed and tells {@link
   * PieceScanFlow.landed}; closed, nothing was added and nothing is said.
   */
  askPrice(arrival: UnpricedArrival): void;

  /** A typed code has been answered — its piece is in the basket — and its box is cleared. */
  codeAnswered(): void;
}

/**
 * The two waits a scan sleeps on, bound to the screen it runs on — the till's `whileOnScreen` and
 * `whenFalse`. Handed in rather than called, so this file knows nothing of the screen's injector
 * and a spec decides when a wait is over.
 */
export interface ScanWaits {
  /** `answer`, handed on for as long as the till is still on screen — and never once it has gone. */
  whileOnScreen<T>(answer: Promise<T>): Promise<T>;

  /**
   * A promise for the moment `condition` no longer holds. It says the condition did not hold when
   * it looked — not that it still does not: whoever waits reads the signal again before acting.
   */
  whenFalse(condition: Signal<boolean>): Promise<void>;
}

/**
 * What a scan has to tell the seller, as events rather than words: the screen owns the toast and
 * the translation, the flow owns when one is due — and each is said once.
 */
export interface ScanReports {
  /**
   * The server no longer knows the basket's lock — it restarted, or its ten minutes ran out before
   * ours did. Not a failed scan: the code stays in the box and the rate is what needs doing.
   */
  renewFirst(): void;

  /** Nothing answers to this code. Only ever said of a 404. */
  notFound(code: string): void;

  /**
   * The piece could not be read — a dropped tunnel, a 500, or a basket that left its lock twice
   * while the price was on its way — and the seller sweeps again.
   */
  failed(code: string): void;

  /** The piece was found and may not go on this fiş. Named: its code, and the store it is in. */
  refused(why: PieceRefusal, piece: Pick<ProductDto, 'code' | 'storeName'>): void;

  /** The piece belongs on a fiş of another kind: a watch on a gold fiş, a silver bracelet on one. */
  wrongKind(kind: SaleKind | null): void;
}

/**
 * A code swept, typed or handed over, from the lock it is priced on to the line it becomes — or
 * the one sentence that says why it did not.
 *
 * <p>No confirmation dialog: a jeweler scans, and a step between the reader and the basket is two
 * taps per piece with a customer waiting. The price arrives from the product's own pricing and is
 * corrected on the line.</p>
 *
 * <p><b>The lock comes first.</b> The price that comes back is read on the basket's rate lock, so a
 * piece is priced on the same snapshot as everything already in the basket and as the fiş that
 * will seal it. On an empty basket that is a new lock; see `SaleDraft.lockForPricing`.</p>
 *
 * <p><b>The piece can name the drawer.</b> A till with none chosen takes the piece's own store's,
 * and a handed-over piece may move an empty till there — written only once the piece is in, so a
 * refused one leaves the drawer as it was. The rule is `SaleDraft.drawerFor`'s.</p>
 *
 * <p><b>A piece nothing can price is asked for, never added at zero.</b> With the feed silent the
 * lock holds no rate for what the piece is made of, and the server answers no price at all —
 * `null`, which is read as it is and never as a figure. Every refusal still comes first; then the
 * basket says what the piece needs (`SaleDraft.enterPiece`), and for one with no price the till is
 * asked to ask ({@link ScanTill.askPrice}).</p>
 *
 * <p><b>One dialog at a time, and no line behind one.</b> The reader is silenced while a dialog is
 * up, but only as a code is accepted: one already on its way — queued behind another, or in
 * flight when the seller opened a dialog — arrives all the same. So a piece is judged only once
 * no dialog is open, against the basket as it is by then, exactly as if it had just been scanned.
 * And the scan that asks a price does not settle until its question has closed, saved or not:
 * the scanner's queue holds whatever was swept after it. Settling as the dialog opened let the
 * next piece in the queue take the question's place — the first piece gone with nothing said —
 * or land in the basket behind it.</p>
 *
 * <p><b>And no line into a basket that is being sealed.</b> A piece whose answer arrives while a
 * fiş is on its way waits the same way ({@link ScanTill.takesNoPiece}), and is judged against the
 * basket there is once the fiş has been answered. Every piece comes through here — the reader's,
 * the typed box's, and the one handed over by another screen, which never sees the scanner's
 * gate — so the wait is here rather than at any one of their doors.</p>
 *
 * <p><b>And nothing at all once the till has been left.</b> The basket and its lock go with the
 * screen. A scan whose answer landed afterwards found the lock released, took that for a basket
 * that had moved on, opened a lock from a screen that was gone and read the piece again on it —
 * and could toast a refusal over whatever screen was open by then. So each of its own requests,
 * the lock and the lookup, is awaited through {@link ScanWaits.whileOnScreen}: an answer that
 * lands after the till was left never resumes this — the re-read, which comes back through here,
 * included — exactly as its waits on {@link ScanWaits.whenFalse} never do. And the lock is ended
 * there, not released (`RateLockHolder.end`): a re-read whose turn comes in the very moment the
 * till is left still asks for its lock — the ask is made before the wait looks — and is asked of
 * a holder that opens nothing and never answers.</p>
 *
 * <p><b>A plain class, not a service</b>, on `RateRenewalFlow`'s reasoning: it belongs to one
 * basket on one screen, and a spec builds it from a basket, a reader and a handful of callbacks.
 * It knows nothing of toasts, translations or injectors.</p>
 */
export class PieceScanFlow {
  constructor(
    private readonly draft: SaleDraft,
    private readonly reader: PieceReader,
    private readonly till: ScanTill,
    private readonly waits: ScanWaits,
    private readonly reports: ScanReports,
  ) {}

  /**
   * Looks a code up and drops the piece straight in the basket, or says why it cannot.
   *
   * <p>Awaited by the scanner, so a second piece swept a moment later queues behind this one
   * rather than being dropped. Never rejects: every failure is one of {@link ScanReports}.</p>
   */
  add(code: string, source: PieceArrival): Promise<void> {
    return this.read(code, source, false);
  }

  /**
   * What a scanned piece settles once it is in the basket, whichever way it was priced — at its
   * label as it was read, or a dialog later at the figure the seller typed.
   *
   * <p>On an ordinary scan the drawer written back is the one already chosen; it changes only when
   * the piece named one. Not remembered — the memory is for a drawer picked by hand.</p>
   *
   * <p>The typed box is cleared here and nowhere else: the piece is in the basket, so the code has
   * been answered.</p>
   */
  landed({ drawerId, typed }: PieceLanding): void {
    this.draft.vaultId.set(drawerId);

    if (typed) this.till.codeAnswered();
  }

  private async read(code: string, source: PieceArrival, reread: boolean): Promise<void> {
    const rateLockId = await this.waits.whileOnScreen(this.till.pricingLock());
    if (rateLockId === null) return;

    try {
      const product = await this.waits.whileOnScreen(this.reader.scan(code, rateLockId));

      // Read again after every wait, and nothing awaited from here to the line going in or the
      // question going up: two pieces can be let through by the same closing dialog, and the
      // second has to find the first one's question open.
      while (this.till.takesNoPiece()) await this.waits.whenFalse(this.till.takesNoPiece);

      // The basket left this lock while the price was in flight — see `SaleDraft.pricedOnHeldLock`.
      // Read once more, on the lock it holds now; a second miss is a failed scan, and the seller
      // sweeps again.
      if (!this.draft.pricedOnHeldLock(rateLockId)) {
        if (!reread) return await this.read(code, source, true);

        this.reports.failed(code);
        return;
      }

      const drawer = this.draft.drawerFor(product.storeId, source);
      const refusal = this.refusalOf(product, drawer);
      if (refusal !== null) {
        // Named, not a bare refusal: with a reader in hand you are looking at the tray, not the
        // screen, and a line rewritten in place says nothing about which piece bounced. The branch
        // is named too, because "not this store" leaves the seller with a question and "Avcılar"
        // leaves them with a phone call or a transfer request.
        this.reports.refused(refusal, product);
        return;
      }

      const piece = pieceOf(product);
      // Non-null: `refusalOf` refuses a piece no drawer can take.
      const landing: PieceLanding = { drawerId: drawer!.id, typed: source === 'typed' };

      switch (this.draft.enterPiece(piece, product.price ?? null)) {
        case 'entered':
          this.landed(landing);
          break;
        // A watch on a gold fiş, a silver bracelet on a gold one: refused at the tray, with the code
        // left in the box, rather than by the server once the customer has been told the total.
        case 'wrongKind':
          this.reports.wrongKind(piece.productKind);
          break;
        // Nothing prices the piece on this lock. The seller is asked; the piece is not in yet —
        // and this scan is not over until they have answered, so the queue behind it waits.
        case 'needsPrice':
          this.till.askPrice({ piece, ...landing });
          await this.waits.whenFalse(this.till.anyDialogOpen);
          break;
      }
    } catch (error) {
      // The server no longer knows the basket's lock. A lock it refused is marked lapsed here, so
      // it is not sent again.
      if (recordLapse(this.draft.rateLock, rateLockId, error)) {
        this.reports.renewFirst();
        return;
      }

      // "Bulunamadı" is only true of a 404. Saying it about a dropped tunnel or a 500 sends the
      // seller to the tray to hunt for a barcode that is fine, when the answer is to sweep again.
      if (error instanceof HttpErrorResponse && error.status === 404) this.reports.notFound(code);
      else this.reports.failed(code);
    }
  }

  /**
   * Why this piece cannot go on the fiş, or null.
   *
   * <p>The same refusals `CompleteSaleDocumentCommand.LoadProductsAsync` gives, asked here so they
   * land on the piece being scanned rather than on the whole basket ten lines later. The backend
   * stays the authority — another seller can sell the ring between the scan and the tap — but the
   * seller who never had a chance is stopped at the tray.</p>
   *
   * <p><b>Every refusal names itself.</b> Draft, archived and binned used to share one bucket
   * defined by what it was not — "neither Active nor Sold" — and a bucket defined by exclusion can
   * never say what it is. The seller was told "satışa uygun değil" and left holding a piece with
   * nothing to act on, while each of those states has a different one-step answer. So a state that
   * does not sell is the refusal, as it is.</p>
   *
   * <p><b>"Wrong store" only when there is a store to be wrong about.</b> It used to compare the
   * piece against the till's own store, which is undefined on a till with no drawer chosen — an
   * admin's till across two branches opens that way — so every piece was "bu kasanın mağazasında
   * değil", naming the very store it belonged to. No drawer the piece can name is its own refusal,
   * and it says what to do.</p>
   */
  private refusalOf(product: ProductDto, drawer: VaultSummaryDto | null): PieceRefusal | null {
    // By product id, not by code: the same piece is reachable through three different codes.
    if (this.draft.hasProduct(product.id)) return 'duplicate';
    if (product.state !== 'Active') return product.state;
    if (drawer === null) return 'noDrawer';
    // The tenant filter does not narrow to a store, so a seller could otherwise basket stock from
    // a branch they have never set foot in.
    if (product.storeId !== drawer.storeId) return 'wrongStore';

    return null;
  }
}

/**
 * A scanned product as the basket line it becomes, before the fiş has a price for it — the price is
 * the basket's to decide, see `SaleDraft.enterPiece`.
 */
function pieceOf(product: ProductDto): ScannedPiece {
  return {
    productId: product.id,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    // A barcoded piece is one piece: its own price is the line, so there is no lot to price.
    basis: 'PerUnit',
    productKind: kindOfProduct(product.pricingMode, product.metalType),
    description: null,
    label: product.productName ? `${product.code} · ${product.productName}` : product.code,
  };
}
