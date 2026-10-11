import { HttpErrorResponse } from '@angular/common/http';
import type { RateLockDto } from '@core/api/models';
import { throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  heldLockOf,
  isRateLockExpired,
  RATE_LOCK_EXPIRED,
  RateLockHolder,
  RateLockLapsed,
  recordLapse,
  reportingRefusal,
} from './rate-lock';

/** Ten minutes, as the server grants them. */
const LIFETIME_SECONDS = 600;

/** How long the holder itself counts: the lifetime, less the margin it keeps from the server. */
const HELD_FOR_MS = LIFETIME_SECONDS * 1_000 - 5_000;

const NOW = new Date('2026-10-03T09:00:00Z');

/** `expiresAt` an hour in the past on purpose: nothing on this side may read it. */
function lock(id: string): RateLockDto {
  return { id, expiresAt: '2026-10-03T08:00:00Z', lifetimeSeconds: LIFETIME_SECONDS };
}

/** A server that hands out lock-1, lock-2, … and counts how often it is asked. */
function server() {
  let opened = 0;

  return vi.fn(async (): Promise<RateLockDto> => lock(`lock-${++opened}`));
}

/** A server that answers each ask in turn — an answer, a failure, or one held back by the test. */
function scripted(...answers: (() => Promise<RateLockDto>)[]) {
  return vi.fn(() => answers.shift()!());
}

const refusal = (code: string, status = 409) => new HttpErrorResponse({ status, error: { code } });

describe('heldLockOf', () => {
  it('counts the lifetime on this device, five seconds short of the server', () => {
    const sent = NOW.getTime();

    expect(heldLockOf(lock('a'), sent)).toEqual({ id: 'a', deadline: sent + HELD_FOR_MS });
  });

  it('never reads the server clock: a phone an hour out still gets its ten minutes', () => {
    // `expiresAt` says the lock ended an hour before it was received.
    expect(heldLockOf(lock('a'), NOW.getTime()).deadline).toBeGreaterThan(NOW.getTime());
  });
});

describe('isRateLockExpired', () => {
  it('knows the server refusing a lock, and this side lapsing one', () => {
    expect(isRateLockExpired(refusal(RATE_LOCK_EXPIRED))).toBe(true);
    expect(isRateLockExpired(new RateLockLapsed())).toBe(true);
  });

  it('leaves every other failure alone', () => {
    // A 409 is also "kasada bu kadar yok" and "başka biri önce davrandı".
    expect(isRateLockExpired(refusal('Vault.InsufficientQuantity'))).toBe(false);
    expect(isRateLockExpired(refusal('Products.NotFound', 404))).toBe(false);
    expect(isRateLockExpired(new Error('offline'))).toBe(false);
    expect(isRateLockExpired(undefined)).toBe(false);
  });
});

describe('RateLockHolder', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(NOW);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('opens a lock when it holds none, and then keeps it', async () => {
    const open = server();
    const holder = new RateLockHolder(open);

    expect(await holder.ensure()).toBe('lock-1');
    expect(await holder.ensure()).toBe('lock-1');

    expect(open).toHaveBeenCalledTimes(1);
    expect(holder.liveId()).toBe('lock-1');
    expect(holder.deadline()).toBe(NOW.getTime() + HELD_FOR_MS);
  });

  it('shares one open between everyone who asks while it is in flight', async () => {
    let land!: (answer: RateLockDto) => void;
    const open = scripted(() => new Promise((resolve) => (land = resolve)));
    const holder = new RateLockHolder(open);

    // Two pricing actions a moment apart — a tray opening while a piece is being scanned.
    const first = holder.ensure();
    const second = holder.renew();
    land(lock('lock-1'));

    expect(await first).toBe('lock-1');
    expect(await second).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('takes a new lock on renew, and prices nothing on the old one meanwhile', async () => {
    let land!: (answer: RateLockDto) => void;
    const open = scripted(
      async () => lock('lock-1'),
      () => new Promise((resolve) => (land = resolve)),
    );
    const holder = new RateLockHolder(open);
    await holder.ensure();

    const renewing = holder.renew();

    // A price read on lock-1 now could enter a basket that is about to be on lock-2.
    expect(holder.liveId()).toBeNull();
    // The read-out goes on showing what the basket was priced at until the new one is here.
    expect(holder.id()).toBe('lock-1');

    land(lock('lock-2'));

    expect(await renewing).toBe('lock-2');
    expect(holder.liveId()).toBe('lock-2');
  });

  it('lapses at its own deadline, and asks the server nothing', async () => {
    const open = server();
    const holder = new RateLockHolder(open);
    await holder.ensure();

    vi.advanceTimersByTime(HELD_FOR_MS - 1);
    expect(holder.expired()).toBe(false);

    vi.advanceTimersByTime(1);

    expect(holder.expired()).toBe(true);
    expect(holder.liveId()).toBeNull();
    // Still held: the basket was priced on it, and its rate read-out stays on it.
    expect(holder.id()).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('refuses to hand out a lapsed lock, and does not quietly open another', async () => {
    const open = server();
    const holder = new RateLockHolder(open);
    await holder.ensure();
    vi.advanceTimersByTime(HELD_FOR_MS);

    await expect(holder.ensure()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('asks the clock as well as the timer', async () => {
    // A tab the browser put to sleep: the clock moved on and the timer never ran.
    const open = server();
    const holder = new RateLockHolder(open);
    await holder.ensure();

    vi.setSystemTime(NOW.getTime() + HELD_FOR_MS);

    await expect(holder.ensure()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(holder.expired()).toBe(true);
  });

  it('lapses the lock the server refused, and no other', async () => {
    const holder = new RateLockHolder(server());
    await holder.ensure();

    // A late answer about a lock this basket has already left behind.
    holder.refuse('lock-0');
    expect(holder.expired()).toBe(false);

    holder.refuse('lock-1');
    expect(holder.expired()).toBe(true);
  });

  it('is live again once a lapsed lock is renewed', async () => {
    const holder = new RateLockHolder(server());
    await holder.ensure();
    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(await holder.renew()).toBe('lock-2');

    expect(holder.expired()).toBe(false);
    expect(holder.liveId()).toBe('lock-2');
  });

  it('keeps what it held when a renewal fails — a lapsed lock stays lapsed', async () => {
    const open = scripted(
      async () => lock('lock-1'),
      () => Promise.reject(new Error('offline')),
    );
    const holder = new RateLockHolder(open);
    await holder.ensure();
    vi.advanceTimersByTime(HELD_FOR_MS);

    await expect(holder.renew()).rejects.toThrow('offline');

    // Dropped instead, the basket would look as if it had never been priced, and a fiş could be
    // sealed on a fresh lock without its prices ever being read again.
    expect(holder.id()).toBe('lock-1');
    expect(holder.expired()).toBe(true);
  });

  /**
   * A pricing action on a basket nothing is priced on — a tray opening, a piece scanned, a dialog
   * that quotes. Whatever the holder holds was left by an earlier one nothing came of: it is
   * nobody's, and must not become the lock prices are read on because a new one would not open.
   */
  describe('a fresh lock for a basket nothing is priced on', () => {
    it('keeps the one left behind in sight until the new one lands, and prices nothing on it meanwhile', async () => {
      let land!: (answer: RateLockDto) => void;
      const open = scripted(
        async () => lock('lock-1'),
        () => new Promise((resolve) => (land = resolve)),
      );
      const holder = new RateLockHolder(open);
      await holder.ensure();

      const taking = holder.fresh();

      expect(holder.id()).toBe('lock-1');
      expect(holder.liveId()).toBeNull();

      land(lock('lock-2'));

      expect(await taking).toBe('lock-2');
      expect(holder.liveId()).toBe('lock-2');
    });

    it('holds nothing when the new one will not open — the one left behind is not priced on by default', async () => {
      // Kept, as a renewal keeps a basket's own, it was live again the moment the open failed:
      // the next tile or quote was read on a lock minutes old that nobody had asked for.
      const open = scripted(
        async () => lock('lock-1'),
        () => Promise.reject(new Error('offline')),
        async () => lock('lock-2'),
      );
      const holder = new RateLockHolder(open);
      await holder.ensure();

      await expect(holder.fresh()).rejects.toThrow('offline');

      expect(holder.id()).toBeNull();
      expect(holder.liveId()).toBeNull();
      expect(holder.expired()).toBe(false);
      expect(holder.opening()).toBe(false);
      expect(vi.getTimerCount()).toBe(0);

      // The next pricing action tries again.
      expect(await holder.fresh()).toBe('lock-2');
    });

    it('keeps a lapsed one in sight through the open too, and lets it go with an open that fails', async () => {
      // Not dropped at once, as a basket beginning drops it: nothing here can read as stale, and a
      // read-out emptied for the length of the open would ask for the rate of the moment between.
      let fail!: (error: Error) => void;
      const open = scripted(
        async () => lock('lock-1'),
        () => new Promise((_, reject) => (fail = reject)),
      );
      const holder = new RateLockHolder(open);
      await holder.ensure();
      vi.advanceTimersByTime(HELD_FOR_MS);

      const taking = holder.fresh();

      expect(holder.id()).toBe('lock-1');
      expect(holder.liveId()).toBeNull();

      fail(new Error('offline'));

      await expect(taking).rejects.toThrow('offline');
      expect(holder.id()).toBeNull();
      expect(holder.expired()).toBe(false);
    });

    it('shares an open already in flight', async () => {
      let land!: (answer: RateLockDto) => void;
      const open = scripted(() => new Promise((resolve) => (land = resolve)));
      const holder = new RateLockHolder(open);

      // A tray opening while a piece is being scanned.
      const first = holder.fresh();
      const second = holder.fresh();
      land(lock('lock-1'));

      expect(await first).toBe('lock-1');
      expect(await second).toBe('lock-1');
      expect(open).toHaveBeenCalledTimes(1);
    });

    it('leaves the next basket’s lock alone when its open fails after a release', async () => {
      let fail!: (error: Error) => void;
      const open = scripted(
        () => new Promise((_, reject) => (fail = reject)),
        async () => lock('lock-2'),
      );
      const holder = new RateLockHolder(open);

      const taking = holder.fresh();
      holder.release();
      expect(await holder.ensure()).toBe('lock-2');

      fail(new Error('offline'));

      await expect(taking).rejects.toThrow('offline');
      expect(holder.liveId()).toBe('lock-2');
    });
  });

  /**
   * A basket that is only now beginning: its first line came from a dialog that asked no price and
   * took no lock. Whatever the holder holds was left by a pricing action nothing came of.
   */
  describe('a basket beginning', () => {
    it('drops a lapsed lock at once, so the basket that has just begun never reads as lapsed', async () => {
      let land!: (answer: RateLockDto) => void;
      const open = scripted(
        async () => lock('lock-1'),
        () => new Promise((resolve) => (land = resolve)),
      );
      const holder = new RateLockHolder(open);
      await holder.ensure();
      vi.advanceTimersByTime(HELD_FOR_MS);
      expect(holder.expired()).toBe(true);

      const beginning = holder.begin();

      expect(holder.expired()).toBe(false);
      expect(holder.id()).toBeNull();
      expect(holder.opening()).toBe(true);

      land(lock('lock-2'));

      expect(await beginning).toBe('lock-2');
      expect(holder.liveId()).toBe('lock-2');
    });

    it('keeps a live one in sight until the new one lands, and prices nothing on it meanwhile', async () => {
      // The read-out goes on showing it rather than asking for the rate of the moment in between.
      let land!: (answer: RateLockDto) => void;
      const open = scripted(
        async () => lock('lock-1'),
        () => new Promise((resolve) => (land = resolve)),
      );
      const holder = new RateLockHolder(open);
      await holder.ensure();

      const beginning = holder.begin();

      expect(holder.id()).toBe('lock-1');
      expect(holder.liveId()).toBeNull();

      land(lock('lock-2'));

      expect(await beginning).toBe('lock-2');
      expect(holder.id()).toBe('lock-2');
    });

    it('does not let the one in sight run out under the basket while the new one is on its way', async () => {
      // Seconds left on it as the basket begins. Its time is nobody's concern any more, and a
      // basket one line old must not read as lapsed for the length of an open.
      let land!: (answer: RateLockDto) => void;
      const open = scripted(
        async () => lock('lock-1'),
        () => new Promise((resolve) => (land = resolve)),
      );
      const holder = new RateLockHolder(open);
      await holder.ensure();
      vi.advanceTimersByTime(HELD_FOR_MS - 1_000);

      const beginning = holder.begin();
      vi.advanceTimersByTime(5_000);

      expect(holder.expired()).toBe(false);

      land(lock('lock-2'));

      expect(await beginning).toBe('lock-2');
      expect(holder.expired()).toBe(false);
      expect(holder.liveId()).toBe('lock-2');
    });

    it('holds nothing when the lock it began on will not open — a live lock nobody chose is not adopted', async () => {
      const open = scripted(
        async () => lock('lock-1'),
        () => Promise.reject(new Error('offline')),
      );
      const holder = new RateLockHolder(open);
      await holder.ensure();

      await expect(holder.begin()).rejects.toThrow('offline');

      expect(holder.id()).toBeNull();
      expect(holder.liveId()).toBeNull();
      expect(holder.expired()).toBe(false);
      expect(holder.opening()).toBe(false);
      expect(vi.getTimerCount()).toBe(0);
    });

    it('shares an open already in flight', async () => {
      let land!: (answer: RateLockDto) => void;
      const open = scripted(() => new Promise((resolve) => (land = resolve)));
      const holder = new RateLockHolder(open);

      // A tray opening on the empty basket, and its lira tile tapped before the lock is here.
      const pricing = holder.renew();
      const beginning = holder.begin();
      land(lock('lock-1'));

      expect(await pricing).toBe('lock-1');
      expect(await beginning).toBe('lock-1');
      expect(open).toHaveBeenCalledTimes(1);
    });

    it('leaves the next basket’s lock alone when the open it began on fails after a release', async () => {
      // Released while its lock was still on the way, and the till's next basket has taken a lock
      // of its own by the time that first open comes back as a failure. The failure is about a
      // basket that is gone: dropping on it dropped the lock the new basket was priced on.
      let fail!: (error: Error) => void;
      const open = scripted(
        () => new Promise((_, reject) => (fail = reject)),
        async () => lock('lock-2'),
      );
      const holder = new RateLockHolder(open);

      const beginning = holder.begin();
      holder.release();
      expect(await holder.ensure()).toBe('lock-2');

      fail(new Error('offline'));

      await expect(beginning).rejects.toThrow('offline');
      expect(holder.id()).toBe('lock-2');
      expect(holder.liveId()).toBe('lock-2');
      expect(vi.getTimerCount()).toBe(1);
    });
  });

  it('opens again after a first open that failed', async () => {
    const open = scripted(
      () => Promise.reject(new Error('offline')),
      async () => lock('lock-1'),
    );
    const holder = new RateLockHolder(open);

    await expect(holder.ensure()).rejects.toThrow('offline');

    expect(await holder.ensure()).toBe('lock-1');
  });

  it('treats an opener that throws as an open that failed', async () => {
    // Thrown before any promise exists — a client that could not build its request. Left to escape,
    // it took the holder with it: marked as opening with nothing in flight, so no lock was live and
    // none ever would be.
    const open = scripted(
      async () => lock('lock-1'),
      () => {
        throw new Error('no client');
      },
      async () => lock('lock-2'),
    );
    const holder = new RateLockHolder(open);
    await holder.ensure();

    await expect(holder.renew()).rejects.toThrow('no client');

    expect(holder.opening()).toBe(false);
    expect(holder.liveId()).toBe('lock-1');
    expect(await holder.renew()).toBe('lock-2');
  });

  it('counts a lock from the moment its open was sent, not from when the answer arrived', async () => {
    // Three seconds on the way back. The server began its own count before the answer left, so a
    // count begun on arrival ends after the server's by the length of the journey — out of the
    // margin. Begun as the request leaves, it can only end early.
    const ON_THE_WAY_MS = 3_000;
    const open = scripted(
      () => new Promise((resolve) => setTimeout(() => resolve(lock('lock-1')), ON_THE_WAY_MS)),
    );
    const holder = new RateLockHolder(open);

    const opening = holder.ensure();
    await vi.advanceTimersByTimeAsync(ON_THE_WAY_MS);
    await opening;

    expect(holder.deadline()).toBe(NOW.getTime() + HELD_FOR_MS);

    vi.advanceTimersByTime(HELD_FOR_MS - ON_THE_WAY_MS - 1);
    expect(holder.expired()).toBe(false);

    vi.advanceTimersByTime(1);
    expect(holder.expired()).toBe(true);
  });

  it('forgets everything on release, the timer included', async () => {
    const holder = new RateLockHolder(server());
    await holder.ensure();

    holder.release();
    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(holder.id()).toBeNull();
    expect(holder.expired()).toBe(false);
  });

  it('hands a waiter the lock of the basket there is now, never one that landed after a release', async () => {
    let landFirst!: (answer: RateLockDto) => void;
    const open = scripted(
      () => new Promise((resolve) => (landFirst = resolve)),
      async () => lock('B'),
    );
    const holder = new RateLockHolder(open);

    const waiting = holder.ensure();
    // The fiş was completed while the answer was on its way: the basket it was asked for is gone.
    holder.release();
    landFirst(lock('A'));

    expect(await waiting).toBe('B');
    expect(holder.id()).toBe('B');
    expect(holder.liveId()).toBe('B');
    expect(open).toHaveBeenCalledTimes(2);
  });

  it('says an open is on its way only until it answers or fails', async () => {
    // What a dialog waiting on its price reads: with an open in flight the price is coming, and
    // with none there is nothing to wait for.
    let land!: (answer: RateLockDto) => void;
    const open = scripted(
      () => new Promise((resolve) => (land = resolve)),
      () => Promise.reject(new Error('offline')),
    );
    const holder = new RateLockHolder(open);
    expect(holder.opening()).toBe(false);

    const first = holder.ensure();
    expect(holder.opening()).toBe(true);

    land(lock('lock-1'));
    await first;
    expect(holder.opening()).toBe(false);

    const second = holder.renew();
    expect(holder.opening()).toBe(true);

    await expect(second).rejects.toThrow('offline');
    expect(holder.opening()).toBe(false);
  });

  it('is no longer opening once the basket it was opening for is released', () => {
    const holder = new RateLockHolder(scripted(() => new Promise<RateLockDto>(() => undefined)));

    void holder.ensure();
    expect(holder.opening()).toBe(true);

    holder.release();
    expect(holder.opening()).toBe(false);
  });

  /**
   * `end`, where `release` is for a basket that goes on a screen that stays. A released holder
   * hands a late open to the basket there is now, and opens another lock for it; with the screen
   * gone there is no such basket, and nobody to hear an answer or a failure.
   */
  describe('once the screen it was on is gone', () => {
    /** Whether whoever asked has been told anything at all: an id, or a failure. */
    function heardBy(asked: Promise<string>) {
      const heard = vi.fn();
      asked.then(heard, heard);

      return heard;
    }

    /** Lets everything that is going to land, land. */
    const settle = () => vi.advanceTimersByTimeAsync(0);

    it('opens no second lock and holds none when its open lands afterwards', async () => {
      // The finding this pins. The till was left with its lock still on the way; the answer found
      // nothing held, took that for a basket that had moved on, and opened a second lock — held,
      // with its timer running, by a holder nobody would ever release.
      let land!: (answer: RateLockDto) => void;
      const open = scripted(
        () => new Promise((resolve) => (land = resolve)),
        async () => lock('B'),
      );
      const holder = new RateLockHolder(open);
      const waiter = heardBy(holder.ensure());

      holder.end();
      land(lock('A'));
      await settle();

      expect(open).toHaveBeenCalledTimes(1);
      expect(holder.id()).toBeNull();
      expect(holder.liveId()).toBeNull();
      expect(holder.opening()).toBe(false);
      expect(vi.getTimerCount()).toBe(0);
      // And whoever was waiting is never resumed: there is no basket left to price on the id.
      expect(waiter).not.toHaveBeenCalled();
    });

    it('says nothing of an open that fails afterwards', async () => {
      // A rejection would land in a catch written for a lock that would not open — on a screen
      // that is no longer there to say so.
      let fail!: (error: Error) => void;
      const open = scripted(() => new Promise((_, reject) => (fail = reject)));
      const holder = new RateLockHolder(open);
      const waiter = heardBy(holder.ensure());

      holder.end();
      fail(new Error('offline'));
      await settle();

      expect(waiter).not.toHaveBeenCalled();
      expect(open).toHaveBeenCalledTimes(1);
      expect(holder.opening()).toBe(false);
    });

    it.each([
      ['ensure', (holder: RateLockHolder) => holder.ensure()],
      ['renew', (holder: RateLockHolder) => holder.renew()],
      ['fresh', (holder: RateLockHolder) => holder.fresh()],
    ])('opens nothing when %s is asked afterwards, and never answers', async (_, ask) => {
      // A pricing action whose turn comes just as the screen goes: it still asks, and is asked of
      // a holder that has nothing to give it.
      const open = server();
      const holder = new RateLockHolder(open);
      await holder.ensure();

      holder.end();
      const asker = heardBy(ask(holder));
      await settle();

      expect(open).toHaveBeenCalledTimes(1);
      expect(holder.id()).toBeNull();
      expect(holder.opening()).toBe(false);
      expect(vi.getTimerCount()).toBe(0);
      expect(asker).not.toHaveBeenCalled();
    });

    it('begins nothing', async () => {
      const open = server();
      const holder = new RateLockHolder(open);
      holder.end();

      const asker = heardBy(holder.begin());
      await settle();

      expect(open).not.toHaveBeenCalled();
      expect(asker).not.toHaveBeenCalled();
    });

    it('takes the count of the lock it held with it', async () => {
      const holder = new RateLockHolder(server());
      await holder.ensure();
      expect(vi.getTimerCount()).toBe(1);

      holder.end();

      expect(vi.getTimerCount()).toBe(0);
      expect(holder.id()).toBeNull();
      expect(holder.expired()).toBe(false);
    });
  });
});

describe('reportingRefusal', () => {
  /** A priced request that fails with `error`, as a resource's stream sees it. */
  const failing = (error: unknown) => throwError(() => error);

  /** Runs the request through the operator; answers what `refuse` was told and what came out. */
  function report(error: unknown, id: string | null | undefined) {
    const refuse = vi.fn<(id: string) => void>();
    let passedOn: unknown = null;

    failing(error)
      .pipe(reportingRefusal(refuse, id))
      .subscribe({ error: (seen: unknown) => (passedOn = seen) });

    return { refuse, passedOn };
  }

  it('reports the lock the request carried, and only when the server no longer knows it', () => {
    expect(report(refusal(RATE_LOCK_EXPIRED), 'lock-1').refuse).toHaveBeenCalledExactlyOnceWith(
      'lock-1',
    );

    // A request that carried no lock has none to report, whatever it failed with.
    expect(report(refusal(RATE_LOCK_EXPIRED), null).refuse).not.toHaveBeenCalled();
    expect(report(refusal(RATE_LOCK_EXPIRED), undefined).refuse).not.toHaveBeenCalled();

    // Any other failure says nothing about the lock: it is still the basket's.
    expect(report(refusal('Vault.InsufficientQuantity'), 'lock-1').refuse).not.toHaveBeenCalled();
    expect(report(new Error('offline'), 'lock-1').refuse).not.toHaveBeenCalled();
  });

  it('lets the failure through, reported or not', () => {
    const expired = refusal(RATE_LOCK_EXPIRED);
    const offline = new Error('offline');

    // Whoever reads the request still has to see it fail: a quote with no answer, not a quote of
    // nothing.
    expect(report(expired, 'lock-1').passedOn).toBe(expired);
    expect(report(expired, null).passedOn).toBe(expired);
    expect(report(offline, 'lock-1').passedOn).toBe(offline);
  });
});

describe('recordLapse', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('marks the lock the server refused, and says the failure was a lapse', async () => {
    const holder = new RateLockHolder(server());
    const id = await holder.ensure();

    expect(recordLapse(holder, id, refusal(RATE_LOCK_EXPIRED))).toBe(true);
    expect(holder.expired()).toBe(true);
  });

  it('says so for a lapse found on this side, where there is no id to mark', () => {
    const holder = new RateLockHolder(server());

    expect(recordLapse(holder, null, new RateLockLapsed())).toBe(true);
  });

  it('touches nothing for any other failure', async () => {
    const holder = new RateLockHolder(server());
    const id = await holder.ensure();

    expect(recordLapse(holder, id, refusal('Vault.InsufficientQuantity'))).toBe(false);
    expect(holder.expired()).toBe(false);
  });
});
