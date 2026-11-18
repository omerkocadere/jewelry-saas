import { DATE_PIPE_DEFAULT_OPTIONS, DOCUMENT } from '@angular/common';
import { Component, computed, DestroyRef, effect, inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { idleCursor } from '../idle-cursor';
import { keepScreenAwake } from '../keep-awake';
import { nextTurkeyHour, TV_DATE_OPTIONS } from '../turkey-time';
import { TvBoard } from '../tv-board';
import { ScreenConnection } from './screen-connection';
import { TvPairing } from './tv-pairing';

/** A TV runs for weeks; a reload before the tenant opens clears whatever a long-lived page accumulates. */
const NIGHTLY_RELOAD_HOUR = 4;

/**
 * `/tv` — the page a tenant's TV keeps open, with no login and no shell.
 *
 * <p>Everything it shows follows {@link ScreenConnection}: a pairing code until a phone claims it,
 * then the board, a paused notice while the tenant's subscription is, and nothing but a spinner until the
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
    '[class.cursor-none]': 'cursor.idle()',
    '(document:pointermove)': 'cursor.wake()',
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

  protected readonly cursor = idleCursor();

  constructor() {
    this.connection.start();

    const root = this.document.documentElement;
    const wasDark = root.classList.contains('dark');
    // Dark until a board says otherwise: a pairing code reads best light-on-dark from across a room.
    effect(() => root.classList.toggle('dark', (this.board()?.theme ?? 'Dark') === 'Dark'));

    const releaseWakeLock = keepScreenAwake(this.document);
    const nightly = this.reloadNightly();

    inject(DestroyRef).onDestroy(() => {
      root.classList.toggle('dark', wasDark);
      releaseWakeLock();
      clearTimeout(nightly);
    });
  }

  private reloadNightly(): ReturnType<typeof setTimeout> {
    return setTimeout(
      () => this.document.defaultView?.location.reload(),
      nextTurkeyHour(Date.now(), NIGHTLY_RELOAD_HOUR) - Date.now(),
    );
  }
}
