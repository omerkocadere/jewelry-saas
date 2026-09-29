import { DATE_PIPE_DEFAULT_OPTIONS, DOCUMENT } from '@angular/common';
import { Component, computed, DestroyRef, effect, inject, signal } from '@angular/core';
import { injectT } from '@core/i18n';
import { ScreenConnection } from './screen-connection';
import { TvBoard } from './tv-board';
import { TvPairing } from './tv-pairing';
import { nextTurkeyHour, TV_DATE_OPTIONS } from './turkey-time';

/** The pointer disappears after this long still, so a mouse left on a TV box does not sit on a price. */
const CURSOR_IDLE_MS = 3_000;

/** A TV runs for weeks; a reload before the shop opens clears whatever a long-lived page accumulates. */
const NIGHTLY_RELOAD_HOUR = 4;

/**
 * `/tv` — the page a shop's TV keeps open, with no login and no shell.
 *
 * <p>Everything it shows follows {@link ScreenConnection}: a pairing code until a phone claims it,
 * then the board, a paused notice while the shop's subscription is, and nothing but a spinner until the
 * first answer arrives.</p>
 *
 * <p>What a TV needs that a phone does not: the screen kept awake (Screen Wake Lock, re-taken whenever
 * the page is shown again, since the browser drops it on hide), a nightly reload, the pointer hidden,
 * and the board's own light or dark — applied to the document for as long as this page is open, and put
 * back as it was on leaving, without touching the theme a person chose for the app.</p>
 */
@Component({
  selector: 'app-tv-screen',
  imports: [TvBoard, TvPairing],
  providers: [ScreenConnection, { provide: DATE_PIPE_DEFAULT_OPTIONS, useValue: TV_DATE_OPTIONS }],
  templateUrl: './tv-screen.html',
  host: {
    class: 'bg-page text-color block min-h-dvh',
    '[class.cursor-none]': 'idle()',
    '(document:pointermove)': 'wake()',
  },
})
export class TvScreen {
  protected readonly connection = inject(ScreenConnection);
  protected readonly t = injectT();
  private readonly document = inject(DOCUMENT);

  protected readonly board = computed(() => {
    const state = this.connection.state();
    return state.kind === 'live' ? state.board : null;
  });

  protected readonly idle = signal(true);
  private idleTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    this.connection.start();

    const root = this.document.documentElement;
    const wasDark = root.classList.contains('dark');
    // Dark until a board says otherwise: a pairing code reads best light-on-dark from across a room.
    effect(() => root.classList.toggle('dark', (this.board()?.theme ?? 'Dark') === 'Dark'));

    const releaseWakeLock = this.keepAwake();
    const nightly = this.reloadNightly();

    inject(DestroyRef).onDestroy(() => {
      root.classList.toggle('dark', wasDark);
      releaseWakeLock();
      clearTimeout(nightly);
      clearTimeout(this.idleTimer);
    });
  }

  protected wake(): void {
    this.idle.set(false);
    clearTimeout(this.idleTimer);
    this.idleTimer = setTimeout(() => this.idle.set(true), CURSOR_IDLE_MS);
  }

  /** Holds a screen wake lock while the page is shown; the returned function lets it go. */
  private keepAwake(): () => void {
    const wakeLock = this.document.defaultView?.navigator.wakeLock;
    let sentinel: WakeLockSentinel | null = null;

    const take = async (): Promise<void> => {
      if (!wakeLock || this.document.visibilityState !== 'visible') return;
      try {
        sentinel = await wakeLock.request('screen');
      } catch {
        // Refused (battery saver, an older TV browser): the TV's own sleep setting decides instead.
        sentinel = null;
      }
    };

    void take();
    const onVisibility = (): void => void take();
    this.document.addEventListener('visibilitychange', onVisibility);

    return () => {
      this.document.removeEventListener('visibilitychange', onVisibility);
      void sentinel?.release();
    };
  }

  private reloadNightly(): ReturnType<typeof setTimeout> {
    return setTimeout(
      () => this.document.defaultView?.location.reload(),
      nextTurkeyHour(Date.now(), NIGHTLY_RELOAD_HOUR) - Date.now(),
    );
  }
}
