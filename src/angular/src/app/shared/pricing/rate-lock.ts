import { computed, signal } from '@angular/core';
import type { RateLockDto } from '@core/api/models';
import { apiProblem } from '@core/interceptors/error/http-utils';
import type { MonoTypeOperatorFunction } from 'rxjs';
import { tap } from 'rxjs/operators';

/**
 * The code a priced call is refused with — 409 — when the lock it names is unknown to the server or
 * past its time there. `RateLockErrors.Expired`.
 *
 * <p>Unknown and lapsed are one answer on purpose: the locks live in the server's memory, so a
 * restart forgets every open one, and to a basket that is the same thing as running out of time —
 * renew, and carry on.</p>
 */
export const RATE_LOCK_EXPIRED = 'RateLock.Expired';

/**
 * How much sooner than the server this side calls a lock lapsed.
 *
 * <p>The deadline is counted from the moment the open was <i>sent</i> — see {@link heldLockOf} —
 * so this side's count already ends no later than the server's. The margin is for the journey the
 * other way: a fiş sent in the lock's last second still has to reach a server whose own count is
 * about to run out, and five seconds is that journey with room to spare.</p>
 */
export const RATE_LOCK_MARGIN_MS = 5_000;

/** A lock as this device holds it: the id it sends, and the moment it stops sending it. */
export interface HeldRateLock {
  readonly id: string;
  /** Milliseconds on this device's own clock — `Date.now()` — never the server's. */
  readonly deadline: number;
}

/**
 * Turns the server's answer into a lock held here.
 *
 * <p><b>`lifetimeSeconds`, never `expiresAt`.</b> A phone's clock is wrong by minutes more often
 * than anyone checks, and comparing the server's timestamp against it would end a lock early on one
 * counter and never on the next. A duration measured on one clock needs no agreement between
 * two.</p>
 *
 * <p><b>Counted from `sentAt`, the moment the open left this device.</b> The server starts its own
 * count somewhere between the request leaving and its answer arriving, and this side cannot know
 * where. Counted from the arrival, the time the answer spent on its way back came out of the
 * margin: on a slow line the lock was still being sent after the server had dropped it. Counted
 * from the send, the error can only run the other way — a lock given up a moment early.</p>
 */
export function heldLockOf(lock: RateLockDto, sentAt: number): HeldRateLock {
  return {
    id: lock.id,
    deadline: sentAt + lock.lifetimeSeconds * 1_000 - RATE_LOCK_MARGIN_MS,
  };
}

/**
 * Raised here, without asking the server, when a held lock is past its deadline.
 *
 * <p>An error rather than a null, so that both ways a lock ends — this side's clock and the server's
 * refusal — land in one `catch` and are recognised by one predicate, {@link isRateLockExpired}.</p>
 */
export class RateLockLapsed extends Error {
  constructor() {
    super('The rate lock has lapsed');
    this.name = 'RateLockLapsed';
  }
}

/** Whether this failure is a rate lock running out — on this device's clock or on the server's. */
export function isRateLockExpired(error: unknown): boolean {
  return error instanceof RateLockLapsed || apiProblem(error)?.code === RATE_LOCK_EXPIRED;
}

/**
 * A promise that never settles: what a holder whose screen is gone hands whoever still asks it.
 *
 * <p><b>A new one each time, never one kept.</b> Whatever awaits a promise is held by it, so one
 * kept for the life of the tab would keep every path that ever waited on it — and the screen
 * behind each.</p>
 */
function unanswered(): Promise<never> {
  return new Promise<never>(() => undefined);
}

/**
 * One rate lock, held for as long as what was priced on it is still on screen.
 *
 * <p><b>Why a lock at all.</b> A price is worked out from the gold rate of one moment and a fiş is
 * sealed at the rate of another; a few seconds of market between the two is a profit or a loss
 * nobody made. The server keeps the snapshot a price was read from under an id for ten minutes, and
 * everything priced or sealed with that id reads the same snapshot. This side never holds a rate —
 * only the id, and how long it is good for.</p>
 *
 * <p><b>A plain class, not a service.</b> A lock belongs to one basket: the till's `SaleDraft` owns
 * one, the product screen's quick sale another. Whoever owns it calls {@link fresh} for a pricing
 * action on a basket with nothing in it, {@link begin} for a basket whose first line no lock
 * priced, {@link release} when the basket goes, and {@link end} when the screen itself does.</p>
 *
 * <p><b>Nothing here asks the server on a clock.</b> The timer flips {@link expired} and that is
 * all. A lapsed lock is renewed when somebody taps — a tab left open overnight asks for nothing.</p>
 */
export class RateLockHolder {
  readonly #held = signal<HeldRateLock | null>(null);
  readonly #lapsed = signal(false);
  readonly #opening = signal(false);

  /** The open in flight, shared by everyone who asks while it is. */
  #pending: Promise<string> | null = null;
  #timer: ReturnType<typeof setTimeout> | undefined;
  /**
   * Moved by {@link release}: an answer that lands after it belongs to a basket that is gone, is
   * not held, and is never handed out — its waiters are given the current basket's lock instead.
   */
  #epoch = 0;
  /** Set by {@link end} and never unset: the screen this holder was on is gone. */
  #ended = false;

  /** @param open Asks the server for a new lock — `ValuationsService.openRateLock`, awaited. */
  constructor(private readonly open: () => Promise<RateLockDto>) {}

  /**
   * The lock held, live or lapsed, or null while there is none.
   *
   * <p>What a read-out of the basket's own rate is asked on. It does not change when the lock
   * lapses: the basket was still priced on it, and swapping the figure at that instant would be a
   * request made by a clock. That holds over an empty basket as well, where nothing was priced on
   * it — the read-out is handed the lock that is held, lapsed or not, and a lapsed one stays the
   * one held until a tap renews it.</p>
   */
  readonly id = computed(() => this.#held()?.id ?? null);

  /** When the held lock stops being sent, on this device's clock — what a countdown counts to. */
  readonly deadline = computed(() => this.#held()?.deadline ?? null);

  /** A lock is held and its time is up — by this device's count, or because the server said so. */
  readonly expired = computed(() => this.#held() !== null && this.#lapsed());

  /**
   * The id a pricing request may carry right now, or null: none held, the held one lapsed, or a new
   * one on its way.
   *
   * <p><b>Null while a new one is opening, even over a lock that is still good.</b> A price read on
   * the old one in that moment could enter a basket that is about to be on the new one, which is the
   * mismatch the lock exists to end.</p>
   */
  readonly liveId = computed(() => (this.#opening() || this.#lapsed() ? null : this.id()));

  /** An open is in flight: no lock to price on yet, and one is coming — a wait, not an outage. */
  readonly opening = this.#opening.asReadonly();

  /**
   * The held lock while it is live, or a new one when none is held.
   *
   * <p>Rejects with {@link RateLockLapsed} when the held one is past its time. It does not open
   * another by itself: whatever was priced on the old one has to be read again first, and that is
   * the owner's to do — see {@link renew}.</p>
   *
   * <p>Never answers once the holder has ended — see {@link end}.</p>
   */
  ensure(): Promise<string> {
    if (this.#ended) return unanswered();
    if (this.#pending !== null) return this.#pending;

    const held = this.#held();
    if (held === null) return this.renew();

    // The clock as well as the timer: a tab the browser put to sleep may not have run it yet.
    if (this.#lapsed() || Date.now() >= held.deadline) {
      this.#lapse();
      return Promise.reject(new RateLockLapsed());
    }

    return Promise.resolve(held.id);
  }

  /**
   * Opens a new lock in place of whatever is held.
   *
   * <p><b>One open at a time.</b> Whoever asks while one is in flight is handed that one — two
   * pricing actions a moment apart end up on one lock instead of each opening its own.</p>
   *
   * <p><b>What is held stays held until the new one is here.</b> If the open fails, a lapsed lock is
   * still a lapsed lock: dropped instead, the basket would look as if it had never been priced, and a
   * fiş could be sealed on a fresh lock without its prices ever being read again.</p>
   *
   * <p><b>Released mid-open.</b> A waiter whose open lands after {@link release} is not rejected and
   * is not handed that lock: it is given what {@link ensure} gives for the basket there is now, so
   * the id it resolves with is always one the holder actually holds.</p>
   *
   * <p><b>An opener that throws is an open that failed.</b> Thrown before it had a promise to
   * return, the failure used to escape with the holder already marked as opening and nothing in
   * flight to unmark it — no lock live, and none coming. It is turned into a rejection, and takes
   * the same way out as any other.</p>
   *
   * <p><b>Ended mid-open</b>, or asked after the end: nothing is opened, nothing held, and nobody
   * is answered — see {@link end}.</p>
   */
  renew(): Promise<string> {
    if (this.#ended) return unanswered();
    if (this.#pending !== null) return this.#pending;

    const epoch = this.#epoch;
    // Before the request leaves: the lock's time is counted from here — see `heldLockOf`.
    const sentAt = Date.now();
    this.#opening.set(true);

    const pending = this.#sendOpen()
      .then((lock) => {
        // Released while this was opening: the basket it was opened for is gone and nobody holds
        // this lock. Whoever is still waiting is handed the lock of the basket there is now — never
        // an id the holder does not hold, which the next pricing action would quietly replace,
        // leaving a line priced on one lock in a basket sealed on another. Ended while it was
        // opening, there is no such basket: `ensure` opens nothing then, and never answers.
        if (epoch !== this.#epoch) return this.ensure();

        this.#hold(heldLockOf(lock, sentAt));
        return lock.id;
      })
      .catch((error: unknown) => {
        // A failure that lands after the screen has gone is nobody's to hear either.
        if (this.#ended) return unanswered();

        throw error;
      })
      .finally(() => {
        if (this.#pending === pending) {
          this.#pending = null;
          this.#opening.set(false);
        }
      });

    this.#pending = pending;
    return pending;
  }

  /**
   * Opens a new lock in place of one nothing was priced on — the next pricing action of a basket
   * with nothing in it.
   *
   * <p>{@link renew} keeps what is held through an open that fails, because a basket was priced
   * on it. Nothing was priced on this one: it was left by a pricing action nothing came of — a
   * tray opened and shut, a piece that was refused — and is nobody's.</p>
   *
   * <p><b>Until the new one is here it stays in sight</b>, live or lapsed, as under {@link renew}:
   * a read-out goes on showing it rather than asking for the rate of the moment in between, and it
   * prices nothing meanwhile ({@link liveId}). An open already in flight is the new lock: it is
   * shared, never doubled.</p>
   *
   * <p><b>If the open fails, nothing is held.</b> Kept, a lock left behind was live again the
   * moment the open failed, and the tray or the dialog that had asked for a new one priced its
   * first line on that one instead — minutes old, and chosen by nobody. With nothing held there is
   * no price, and the next pricing action asks again.</p>
   *
   * <p><b>Only for the basket it was asked for.</b> Released mid-open, the failure can land after
   * the next basket has taken a lock of its own, and what is held then is that basket's: its lines
   * were priced on it. The failure is still the caller's to hear; it drops nothing.</p>
   *
   * <p>Once the holder has ended this answers nobody, as {@link renew} does not.</p>
   */
  fresh(): Promise<string> {
    const epoch = this.#epoch;

    return this.renew().catch((error: unknown) => {
      if (epoch === this.#epoch) this.#drop();

      throw error;
    });
  }

  /**
   * Opens the lock of a basket that is only now beginning: a new one, whatever is held.
   *
   * <p>{@link fresh}, as a first line lands: what is held was left by a pricing action nothing
   * came of, it is nobody's, and it does not outlive an open that fails — a live lock nobody chose
   * would otherwise become the basket's by default. Two things more, because there is now a line
   * for a lock to be read against.</p>
   *
   * <p><b>A lapsed one goes at once</b>, so a basket that has only just begun never reads as one
   * whose rate has run out. <b>A live one's count stops here</b>: with seconds left it would
   * otherwise run out during the open, over a basket one line old.</p>
   */
  begin(): Promise<string> {
    if (this.#lapsed()) this.#drop();
    else clearTimeout(this.#timer);

    return this.fresh();
  }

  /**
   * The server no longer knows this lock.
   *
   * <p>By id, because an answer can arrive late: a refusal of a lock the basket has already left
   * behind must not end the one it has taken since.</p>
   */
  refuse(id: string): void {
    if (this.#held()?.id === id) this.#lapse();
  }

  /**
   * Forgets the lock — the basket it belonged to is gone. The screen stays, and its next basket
   * takes a lock of its own; for a screen that goes, see {@link end}.
   */
  release(): void {
    this.#epoch++;
    this.#pending = null;
    this.#opening.set(false);
    this.#drop();
  }

  /**
   * The screen this holder was on is gone, and the holder with it — for good.
   *
   * <p><b>From here it opens nothing, holds nothing, runs no timer and tells nobody anything.</b>
   * {@link release} is not that: it is for a basket that goes on a screen that stays, so it hands
   * an open that lands late to the basket there is now, and opens another lock for it. With the
   * screen gone there is no such basket. Released there, a till left with its lock still on the way
   * opened a second one when the first landed — a request from a screen nobody was on, and a lock
   * held, with its timer running, by a holder nobody would ever release.</p>
   *
   * <p><b>{@link ensure} and {@link renew} never answer afterwards — and never reject.</b> The
   * same goes for whoever was waiting on an open in flight, whether it then lands or fails. A
   * rejection would arrive in the callers' `catch` blocks, which were written for a lock that would
   * not open or one that had lapsed, and some of them say so to the seller — over whatever screen
   * is open by then. A wait that never ends resumes nobody: nothing is written, and nothing said.
   * The till's own waits end the same way once it has been left (`whenFalse`, `whileOnScreen`),
   * for the same reason.</p>
   */
  end(): void {
    this.#ended = true;
    this.release();
  }

  /**
   * Asks for a lock. `async` for one reason: a throw on the way to the request becomes this
   * promise's rejection instead of escaping {@link renew} — see its note.
   */
  async #sendOpen(): Promise<RateLockDto> {
    return await this.open();
  }

  #hold(lock: HeldRateLock): void {
    clearTimeout(this.#timer);
    this.#held.set(lock);
    this.#lapsed.set(false);
    // Flips what the screen shows and nothing else — see the class note.
    this.#timer = setTimeout(() => this.#lapsed.set(true), Math.max(0, lock.deadline - Date.now()));
  }

  #lapse(): void {
    clearTimeout(this.#timer);
    this.#lapsed.set(true);
  }

  #drop(): void {
    clearTimeout(this.#timer);
    this.#held.set(null);
    this.#lapsed.set(false);
  }
}

/**
 * Tells `refuse` when a priced request fails because the server no longer knows the lock it was
 * asked on, and lets the failure through untouched.
 *
 * <p>For the requests a resource makes — a quote, the board, the rate read-out — whose failure
 * nobody is awaiting. `id` is the one the request carried, so a late answer names the right lock.</p>
 */
export function reportingRefusal<T>(
  refuse: (id: string) => void,
  id: string | null | undefined,
): MonoTypeOperatorFunction<T> {
  return tap({
    error: (error: unknown) => {
      if (id != null && isRateLockExpired(error)) refuse(id);
    },
  });
}

/**
 * Whether an awaited call failed because its rate lock ran out — and, when it was the server that
 * said so, marks `lock` lapsed.
 *
 * <p>`id` is the lock the call carried, or null when it never got as far as carrying one: the lapse
 * was found on this side, and the holder has already marked itself.</p>
 */
export function recordLapse(lock: RateLockHolder, id: string | null, error: unknown): boolean {
  if (!isRateLockExpired(error)) return false;

  if (id !== null) lock.refuse(id);
  return true;
}
