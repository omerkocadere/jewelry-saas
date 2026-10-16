import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import type { OrderArrival } from '@core/api/models';
import { openSseStream, parseSseData, sseBackoff } from '@core/utils/sse.utils';
import { Subject } from 'rxjs';

/** Where the "sound on" choice is kept — per browser, since the till's tab and a phone want it apart. */
const SOUND_KEY = 'order-tracking.sound';

/**
 * New orders on the shop's panel, as they arrive — typed by a colleague or read in from the web shop — and
 * the "cıng" that tells the counter about them.
 *
 * <p><b>Only while a page of the panel is open.</b> A browser plays nothing from a tab that is not open, and
 * nothing at all with the phone locked: a ring in the pocket needs an app, which is later work. The list
 * stays open all day at the counter, the way an order screen is kept open in a restaurant.</p>
 *
 * <p><b>The browser lets a page make a sound only after the reader has touched it</b>, so the sound is a
 * switch the reader turns on — its first press is that touch — and the choice is remembered in this
 * browser. Drawn with the Web Audio API: two short tones, no file to load or to fail.</p>
 *
 * <p>Provided by the page that listens; the stream closes with it. It reconnects on the app's SSE schedule
 * ({@link sseBackoff}).</p>
 */
@Injectable()
export class OrderArrivals {
  private readonly backoff = sseBackoff();
  private source: EventSource | null = null;
  private retry: ReturnType<typeof setTimeout> | null = null;
  private audio: AudioContext | null = null;

  /** Every new order, for the page to refresh what it shows. */
  readonly arrived$ = new Subject<OrderArrival>();

  /** The sound is on in this browser. */
  readonly soundOn = signal(readSound());

  /** How many orders arrived since the page opened — a count beside the switch. */
  readonly count = signal(0);

  constructor() {
    this.connect();
    inject(DestroyRef).onDestroy(() => {
      this.source?.close();
      if (this.retry) clearTimeout(this.retry);
      void this.audio?.close();
      this.arrived$.complete();
    });
  }

  /** Turns the sound on — ringing once, so the reader hears what it will sound like — or off. */
  toggleSound(): void {
    const on = !this.soundOn();
    this.soundOn.set(on);
    writeSound(on);
    if (on) this.ring();
  }

  private connect(): void {
    const source = openSseStream('/api/order-tracking/orders/stream');
    this.source = source;
    source.addEventListener('open', () => this.backoff.reset());
    source.addEventListener('order-arrived', (event) => {
      const arrival = parseSseData<OrderArrival>(event as MessageEvent<string>);
      if (!arrival) return;
      this.count.update((n) => n + 1);
      if (this.soundOn()) this.ring();
      this.arrived$.next(arrival);
    });
    source.addEventListener('error', () => {
      source.close();
      this.retry = setTimeout(() => this.connect(), this.backoff.next());
    });
  }

  /** Two bright tones, a fifth apart — a till's "cıng", short enough to repeat for every order. */
  private ring(): void {
    try {
      this.audio ??= new AudioContext();
      const ctx = this.audio;
      void ctx.resume();
      const start = ctx.currentTime;
      for (const [offset, frequency] of [
        [0, 1318.5],
        [0.12, 1975.5],
      ] as const) {
        const tone = ctx.createOscillator();
        const gain = ctx.createGain();
        tone.type = 'sine';
        tone.frequency.value = frequency;
        gain.gain.setValueAtTime(0.0001, start + offset);
        gain.gain.exponentialRampToValueAtTime(0.35, start + offset + 0.01);
        gain.gain.exponentialRampToValueAtTime(0.0001, start + offset + 0.45);
        tone.connect(gain).connect(ctx.destination);
        tone.start(start + offset);
        tone.stop(start + offset + 0.5);
      }
    } catch {
      // No sound device, or a browser without Web Audio: the list still refreshes.
    }
  }
}

function readSound(): boolean {
  try {
    return localStorage.getItem(SOUND_KEY) === '1';
  } catch {
    return false;
  }
}

function writeSound(on: boolean): void {
  try {
    localStorage.setItem(SOUND_KEY, on ? '1' : '0');
  } catch {
    // A private window keeps no storage; the switch works for this visit.
  }
}
