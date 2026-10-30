import { DOCUMENT } from '@angular/common';
import { computed, DestroyRef, inject, Service, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import type { OrderArrival } from '@core/api/models';
import { SessionStore } from '@core/state';
import { injectLocalStorage } from '@core/utils/local-storage';
import { filter, Subject, throttleTime } from 'rxjs';
import { NotificationManager } from './notification-manager';

/** Where the "sound on" choice is kept — per browser, since the till's tab and a phone want it apart. */
const SOUND_KEY = 'order-tracking.sound';

/**
 * How long a tab that rang an order keeps the claim on it. Every open tab of the browser hears the same
 * order within a moment of each other; the claim is what makes it one "cıng" and not one per tab.
 */
const RING_CLAIM_MS = 5_000;

/** How long a ring waits for the browser to start the audio before giving the order up. */
const AUDIO_START_MS = 300;

/**
 * The least time between two rings. An ikas import publishes one arrival per order, hundreds at once: the first
 * rings, and the rest of the burst stays quiet rather than ringing over itself.
 */
const RING_GAP_MS = 2_000;

/**
 * New orders on the tenant's panel, as they arrive — typed by a colleague or read in from the web shop — and the
 * "cıng" that tells the counter about them.
 *
 * <p><b>Wherever the site is open, not on one page.</b> The orders ride the bell's stream ({@link NotificationManager}),
 * which is open on every page while someone is signed in: the server adds them for a user of a tenant, and only the
 * order panel publishes them. One stream per tab, not a second one beside the bell's — a browser allows six HTTP/1.1
 * connections per host across all its tabs, and two per tab left a fourth tab's requests waiting. A browser plays
 * nothing from a tab that is not open, and nothing at all with the phone locked: a ring in the pocket needs an app,
 * which is later work.</p>
 *
 * <p><b>The browser lets a page make a sound only after the reader has touched it</b>, so the sound is a switch the
 * reader turns on — its first press is that touch — and the choice is remembered in this browser. After a reload the
 * switch is on but the page has not been touched yet: the first touch anywhere on the site starts the audio, and an
 * order that arrives before it is not rung for (a missed ring costs nothing, the list shows the order). Drawn with the
 * Web Audio API: two short tones, no file to load or to fail.</p>
 *
 * <p><b>One ring per order across the browser's tabs.</b> Every open tab receives the order; the tabs claim it with
 * the Web Locks API, and only the one that gets the claim rings. A tab the reader has not touched cannot start its
 * audio and so never claims, which leaves the ring to the tab they are working in.</p>
 */
@Service()
export class OrderArrivals {
  private readonly session = inject(SessionStore);
  private readonly document = inject(DOCUMENT);
  private readonly storage = injectLocalStorage();
  private audio: AudioContext | null = null;

  /** Every new order, for a page that shows orders to refresh what it shows. */
  readonly arrived$ = new Subject<OrderArrival>();

  /**
   * Orders already on the panel changed — ikas shipped or cancelled one, a colleague edited one: a page that shows
   * orders asks again. No ring: nothing is new.
   */
  readonly changed$ = inject(NotificationManager).orderChanges$;

  /**
   * The stream came back — after a locked phone, a dropped network: an order that arrived meanwhile was announced to
   * nobody, so a page that shows orders asks again.
   */
  readonly resynced$ = inject(NotificationManager).streamResynced$;

  /** The sound is on in this browser. */
  readonly soundOn = signal(this.storage.get(SOUND_KEY) === '1');

  /**
   * Whether this session has an order panel to hear: a user of a tenant whose plan includes it. The switch is drawn
   * only for such a session.
   */
  readonly available = computed(
    () => this.session.hasTenantRole() && this.session.canUseModule('OrderTracking'),
  );

  constructor() {
    const orders$ = inject(NotificationManager).orderArrivals$.pipe(takeUntilDestroyed());
    orders$.subscribe((arrival) => this.arrived$.next(arrival));
    // Every order reaches the pages; the ring sounds for the first of a burst and then once per gap at most —
    // never for one the reader typed themselves, which they know of: twenty orders in a sitting, twenty rings.
    orders$
      .pipe(
        filter((arrival) => this.soundOn() && arrival.enteredBy !== this.session.user()?.id),
        throttleTime(RING_GAP_MS),
      )
      .subscribe((arrival) => void this.ring(arrival.orderId));

    const unlock = () => {
      if (this.soundOn()) void this.runningAudio();
    };
    this.document.addEventListener('pointerdown', unlock, { capture: true, passive: true });
    this.document.addEventListener('keydown', unlock, { capture: true, passive: true });

    inject(DestroyRef).onDestroy(() => {
      this.document.removeEventListener('pointerdown', unlock, { capture: true });
      this.document.removeEventListener('keydown', unlock, { capture: true });
      void this.audio?.close();
      this.arrived$.complete();
    });
  }

  /** Turns the sound on — ringing once, so the reader hears what it will sound like — or off. */
  toggleSound(): void {
    const on = !this.soundOn();
    this.soundOn.set(on);
    // A private window keeps no storage; the switch then works for this visit.
    this.storage.set(SOUND_KEY, on ? '1' : '0');
    if (on) void this.runningAudio().then((audio) => audio && playTones(audio));
  }

  /** The audio, running — or null when the browser has not been touched yet, or has no Web Audio. */
  private async runningAudio(): Promise<AudioContext | null> {
    try {
      this.audio ??= new AudioContext();
      if (this.audio.state !== 'running') {
        // Never awaited for long: an untouched page leaves resume() pending, and a ring that waits for the first
        // touch would sound late, for an order long since read.
        await Promise.race([
          this.audio.resume(),
          new Promise<void>((resolve) => setTimeout(resolve, AUDIO_START_MS)),
        ]);
      }
    } catch {
      return null;
    }
    return this.audio.state === 'running' ? this.audio : null;
  }

  private async ring(orderId: number): Promise<void> {
    const audio = await this.runningAudio();
    if (!audio) return;

    const locks = this.document.defaultView?.navigator.locks;
    if (!locks) {
      playTones(audio);
      return;
    }
    await locks.request(`order-ring-${orderId}`, { ifAvailable: true }, async (claim) => {
      // Null: another tab of this browser has the order.
      if (!claim) return;
      playTones(audio);
      await new Promise<void>((resolve) => setTimeout(resolve, RING_CLAIM_MS));
    });
  }
}

/** Two bright tones, a fifth apart — a till's "cıng", short enough to repeat for every order. */
function playTones(audio: AudioContext): void {
  const start = audio.currentTime;
  for (const [offset, frequency] of [
    [0, 1318.5],
    [0.12, 1975.5],
  ] as const) {
    const tone = audio.createOscillator();
    const gain = audio.createGain();
    tone.type = 'sine';
    tone.frequency.value = frequency;
    gain.gain.setValueAtTime(0.0001, start + offset);
    gain.gain.exponentialRampToValueAtTime(0.35, start + offset + 0.01);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + offset + 0.45);
    tone.connect(gain).connect(audio.destination);
    tone.start(start + offset);
    tone.stop(start + offset + 0.5);
  }
}
