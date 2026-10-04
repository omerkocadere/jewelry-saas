import { computed, signal } from '@angular/core';
import {
  LineNotRepriced,
  readShopPrices,
  renewalOf,
  type Renewal,
  type ShopPriceReader,
} from './rate-renewal';
import type { Baskets, DraftItem, DraftTender, SaleDraft } from './sale-draft';

/**
 * What a renewal has to tell the seller, as events rather than words: the screen owns the toast and
 * the translation, the flow owns when one is due — and each is said once.
 */
export interface RenewalReports {
  /** A line's shop price could not be read on the new lock, so the renewal did not happen. */
  lineNotRepriced(line: DraftItem | DraftTender): void;
  /**
   * The basket was no longer the one the renewal was read for — a line added, dropped or corrected,
   * or the lock gone — so nothing was written and the rate has to be renewed again. Not raised when
   * what is left is an empty basket: there is nothing to renew.
   */
  interrupted(): void;
}

/** The two figures a question carries, in the fiş's own money. */
export interface RenewalOffer {
  /**
   * What the lines at their label come to on the new lock — "Yeni fiyat". Under zero when the money
   * now runs the other way from {@link kept}: see `Renewal.movedTotal`.
   */
  readonly moved: number;
  /** What they come to as they stand — "Eski fiyat kalsın". */
  readonly kept: number;
}

/** A renewal's two outcomes, waiting for the seller to pick one. */
interface Question {
  readonly renewal: Renewal;
  /** The lock its prices were read on. */
  readonly rateLockId: string;
  /** The basket they were read for — both arrays exactly as they stood. */
  readonly readFor: Baskets;
}

/**
 * Renewing a basket's rate, from the tap to the seller's answer.
 *
 * <p><b>On a tap, never on a clock.</b> A lock lapsing turns the screen and asks the server
 * nothing; {@link renew} is the only thing that does, and somebody pressed it. Two controls ask
 * for it, and never both at once: the bar's "Kur eskidi · Kuru yenile", wherever
 * {@link mustRenew} holds, and the rate read-out's own "Kuru yenile", over a held lock wherever
 * it does not — a live one, or a lapsed one over an empty basket, where this opens a new lock
 * and installs nothing.</p>
 *
 * <p><b>The question is put before anything is written.</b> A renewal opens a new lock and reads
 * every line's shop price on it. Where the lines at their label come to the same money as before
 * there is nothing to ask, and they are moved. Where the total changed, the seller told the
 * customer a figure and whether it stands is theirs to say — so the basket is left exactly as it
 * was, old labels and old prices, until they do. Renewing the labels first and asking after left
 * every line off its label; a question that then went unanswered could never be asked again, and
 * the old prices were sealed at a newer rate without anybody having chosen that.</p>
 *
 * <p><b>A question is about one basket on one lock.</b> Written since, or no longer on that lock
 * live, the basket is not the one the figures were worked out for: the question is void, its two
 * buttons go, and the screen is back at "Kur eskidi". The next renewal asks again — and can,
 * because the lines still stand where they stood.</p>
 *
 * <p><b>All or nothing.</b> A line that could not be read, or a basket that changed while its
 * prices were on their way, gives the new lock up again and says so once. Whether an outcome may
 * still be installed is the basket's own to say — `SaleDraft.reprice` — so no step here writes on
 * its own judgement.</p>
 *
 * <p><b>A plain class, not a service</b>, on `RateLockHolder`'s reasoning: it belongs to one
 * basket, and a spec builds it from a basket, a reader and two callbacks. It knows nothing of
 * toasts or translations.</p>
 */
export class RateRenewalFlow {
  readonly #renewing = signal(false);
  readonly #question = signal<Question | null>(null);

  constructor(
    private readonly draft: SaleDraft,
    private readonly reader: ShopPriceReader,
    private readonly reports: RenewalReports,
  ) {}

  /** A renewal is in flight: its action spins, and no fiş leaves until it has landed. */
  readonly renewing = this.#renewing.asReadonly();

  /** The question, for as long as it can still be answered. */
  readonly #standing = computed(() => {
    const question = this.#question();

    return question !== null && this.isAbout(question) ? question : null;
  });

  /** The figures on the two buttons, or null while there is no question to answer. */
  readonly offer = computed<RenewalOffer | null>(() => {
    const question = this.#standing();

    return question === null
      ? null
      : { moved: question.renewal.movedTotal, kept: question.renewal.keptTotal };
  });

  /**
   * A question nobody can answer any more, over lines it was asked about.
   *
   * <p>It binds for as long as the basket is still on the question's lock — live or lapsed — with
   * lines in it: those lines carry prices from the lock before, and nothing has moved them. A
   * basket that has taken another lock since was emptied first (only an empty basket takes one by
   * itself), so what it holds now was priced on the lock it holds.</p>
   */
  readonly #void = computed(() => {
    const question = this.#question();

    return (
      question !== null &&
      this.#standing() === null &&
      this.draft.rateLock.id() === question.rateLockId &&
      !this.draft.isEmpty()
    );
  });

  /**
   * Whether the screen says "Kur eskidi" where "Tamamla" was: the basket's lock has lapsed under
   * its lines, or a question was put and can no longer be answered. Either way the rate has to be
   * renewed before anything is sealed.
   *
   * <p>The one signal for "the bar is offering the renewal": the bar draws its row from it, and the
   * rate read-out is told by it to leave the renewal to that row. Told by `rateStale` alone, the
   * read-out went on drawing its own control over a question gone void on a live lock.</p>
   */
  readonly mustRenew = computed(() => this.draft.rateStale() || this.#void());

  /**
   * Whether the rate lets a fiş be sealed: no renewal in flight and no question, answerable or
   * void. One half of "Tamamla"; the basket and the screen own the rest.
   */
  readonly readyToSeal = computed(
    () => !this.#renewing() && this.offer() === null && !this.mustRenew(),
  );

  /**
   * Opens a new lock, reads every line's shop price on it, and either moves the lines or puts the
   * question — see the class note.
   *
   * <p>Never rejects: a lock that would not open has been reported by the interceptor and leaves
   * everything as it was; every other failure is reported here, once.</p>
   */
  async renew(): Promise<void> {
    if (this.#renewing()) return;

    this.#renewing.set(true);

    // Known once the new lock is in hand: a failure after that gives the lock up again.
    let rateLockId: string | null = null;

    try {
      rateLockId = await this.draft.rateLock.renew();

      // The basket has left the lock the last question was asked on. Whatever becomes of this
      // renewal, that question is not coming back.
      this.#question.set(null);

      const readFor: Baskets = { items: this.draft.items(), tenders: this.draft.tenders() };
      const renewal = renewalOf(
        readFor,
        await readShopPrices(readFor, this.draft.currency(), rateLockId, this.reader),
      );

      if (!renewal.changed) {
        // Nothing to ask: what the customer pays is the same. The basket still decides whether
        // these prices are its own to take.
        if (!this.draft.reprice(renewal.moved, readFor, rateLockId)) this.interrupt(rateLockId);
        return;
      }

      const question: Question = { renewal, rateLockId, readFor };

      // Nothing is written, so nothing has asked the basket yet: a line changed while the prices
      // were on their way makes this a question about another basket before it is ever put.
      if (!this.isAbout(question)) {
        this.interrupt(rateLockId);
        return;
      }

      this.#question.set(question);
    } catch (error) {
      if (rateLockId !== null) this.draft.rateLock.refuse(rateLockId);

      // The reads were suppressed, so this is their one report. A lock that would not open was
      // reported by the interceptor, and the basket is where it was.
      if (error instanceof LineNotRepriced) this.reports.lineNotRepriced(error.line);
    } finally {
      this.#renewing.set(false);
    }
  }

  /** "Yeni fiyat": the lines that stood at their label move to the new one. */
  acceptNewPrices(): void {
    this.answer((renewal) => renewal.moved);
  }

  /**
   * "Eski fiyat kalsın": every price stays and every label is renewed, so a seller's floor and the
   * next renewal are measured against the new one. From here the server's own price rules decide:
   * a loss is asked of the owner, the floor refuses staff.
   */
  keepOldPrices(): void {
    this.answer((renewal) => renewal.kept);
  }

  /**
   * Installs the outcome the seller picked, if the basket still takes it.
   *
   * <p>A refusal is a question that stopped being about this basket between the screen drawing
   * its buttons and the tap landing. Nothing is written, the lock is given up so the screen says
   * "Kur eskidi", and the seller is told why the tap did not take.</p>
   */
  private answer(outcomeOf: (renewal: Renewal) => Baskets): void {
    const question = this.#question();
    if (question === null || this.#renewing()) return;

    if (this.draft.reprice(outcomeOf(question.renewal), question.readFor, question.rateLockId)) {
      this.#question.set(null);
      return;
    }

    this.interrupt(question.rateLockId);
  }

  /**
   * Whether a question is still about the basket as it is: the very arrays its prices were read
   * for — every write to the basket sets a new one — on the lock they were read on, held live.
   * What `SaleDraft.reprice` will ask again before it writes.
   */
  private isAbout(question: Question): boolean {
    return (
      this.draft.items() === question.readFor.items &&
      this.draft.tenders() === question.readFor.tenders &&
      this.draft.pricedOnHeldLock(question.rateLockId)
    );
  }

  /**
   * Gives a lock up and says the renewal on it did not go through.
   *
   * <p><b>Said only over a basket that still holds something.</b> The report is an instruction —
   * renew the rate again — and the commonest way a renewal is interrupted with nothing left is the
   * seller taking the only line off while its price was being read. There is nothing there to renew:
   * an empty basket is never stale, and its next pricing action takes a new lock by itself. The lock
   * is given up either way, since nothing was priced on it.</p>
   */
  private interrupt(rateLockId: string): void {
    this.draft.rateLock.refuse(rateLockId);

    if (!this.draft.isEmpty()) this.reports.interrupted();
  }
}
