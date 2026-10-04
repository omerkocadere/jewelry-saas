import { HttpErrorResponse } from '@angular/common/http';
import type { RateLockDto } from '@core/api/models';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  heldLockOf,
  isRateLockExpired,
  RATE_LOCK_EXPIRED,
  RateLockHolder,
  RateLockLapsed,
  recordLapse,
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
    const received = NOW.getTime();

    expect(heldLockOf(lock('a'), received)).toEqual({ id: 'a', deadline: received + HELD_FOR_MS });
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

  it('opens again after a first open that failed', async () => {
    const open = scripted(
      () => Promise.reject(new Error('offline')),
      async () => lock('lock-1'),
    );
    const holder = new RateLockHolder(open);

    await expect(holder.ensure()).rejects.toThrow('offline');

    expect(await holder.ensure()).toBe('lock-1');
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
