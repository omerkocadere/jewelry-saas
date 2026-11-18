import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import type { PriceScreenDto } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { of, Subject, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { OPEN_BOARD_STREAM } from '../board-line';
import { LivePrices } from './live-prices';

/** An EventSource the test drives: it records its path and listeners and lets the test fire events. */
class FakeStream {
  closed = false;
  private readonly listeners = new Map<string, ((event: MessageEvent<string>) => void)[]>();

  constructor(readonly path: string) {}

  addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
  }

  close(): void {
    this.closed = true;
  }

  fire(type: string, data = ''): void {
    for (const listener of this.listeners.get(type) ?? [])
      listener({ data } as MessageEvent<string>);
  }
}

function board(buy = 6950): PriceScreenDto {
  return {
    tenantName: 'Goldman',
    storeName: null,
    logoUrl: null,
    theme: 'Dark',
    announcement: null,
    quoteCurrency: 'TRY',
    rows: [
      {
        assetKey: 'GOLD:24',
        kind: 'Gold',
        purity: '24K',
        currency: null,
        coinCode: null,
        buy,
        sell: 7050,
      },
      {
        assetKey: 'COIN:3',
        kind: 'GoldCoin',
        purity: null,
        currency: null,
        coinCode: 'CEYREK_YENI',
        buy: 11100,
        sell: 11450,
      },
    ],
    pricesAsOf: '2026-09-29T09:00:00Z',
    serverTime: '2026-09-29T09:00:05Z',
  };
}

/** Figures in whichever separators the test locale writes: 6.950,00 or 6,950.00. */
const figure = (whole: string, cents = '00') => new RegExp(`${whole}[.,]${cents}`);

describe('LivePrices', () => {
  let streams: FakeStream[];
  let getLivePrices: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    vi.useFakeTimers();
    streams = [];
    getLivePrices = vi.fn(() => of(board()));

    TestBed.configureTestingModule({
      imports: [LivePrices],
      providers: [
        provideTranslocoTesting(),
        { provide: PriceScreensService, useValue: { getLivePrices } },
        {
          provide: OPEN_BOARD_STREAM,
          useValue: (path: string) => {
            const stream = new FakeStream(path);
            streams.push(stream);
            return stream as unknown as EventSource;
          },
        },
      ],
    });
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    const fixture = TestBed.createComponent(LivePrices);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();

    const el: HTMLElement = fixture.nativeElement;
    return { fixture, el, text: () => el.textContent ?? '' };
  }

  it('lists every line under its section, with the tenant’s buy and sell', async () => {
    const { text } = await render();

    expect(text()).toContain('priceScreen.group.gold');
    expect(text()).toContain('priceScreen.group.coins');
    expect(text()).toMatch(figure('6[.,]?950'));
    expect(text()).toMatch(figure('11[.,]?450'));
  });

  it('listens on the tenant’s own stream, not a TV’s', async () => {
    await render();

    expect(streams.map((stream) => stream.path)).toEqual(['/api/PriceScreens/live/stream']);
  });

  it('shows a new price the moment the stream sends it', async () => {
    const { fixture, text } = await render();

    streams[0].fire('board', JSON.stringify(board(6980)));
    fixture.detectChanges();

    expect(text()).toMatch(figure('6[.,]?980'));
    expect(text()).not.toMatch(figure('6[.,]?950'));
  });

  /** As on the TV: an arrow pinned to the column's edge would sit a whole figure away from a short one. */
  it('hangs a moved price’s arrow off the figure, not off the column', async () => {
    const { fixture, el } = await render();

    streams[0].fire('board', JSON.stringify(board(6980)));
    fixture.detectChanges();

    const arrow = el.querySelector('app-board-figure .move');
    expect(arrow?.textContent).toBe('▲');
    expect(arrow?.parentElement?.localName).toBe('app-board-figure');
    expect(arrow?.parentElement?.textContent).toMatch(figure('6[.,]?980'));
  });

  /** The same rule as the TV: a figure that stays up after the market has moved is one the tenant may be held to. */
  it('takes the figures down after a minute of silence', async () => {
    const { fixture, text } = await render();
    getLivePrices.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 0 })));

    await vi.advanceTimersByTimeAsync(61_000);
    fixture.detectChanges();

    expect(text()).toContain('livePrices.offlineTitle');
    expect(text()).not.toMatch(figure('6[.,]?950'));
  });

  /** A platform account belongs to no tenant; the server says so with a 403 and nothing is retried. */
  it('says the board needs a tenant’s account when the server refuses it', async () => {
    getLivePrices.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 403 })));

    const { text } = await render();
    await vi.advanceTimersByTimeAsync(60_000);

    expect(text()).toContain('livePrices.unavailable');
    expect(streams).toHaveLength(0);
    expect(getLivePrices).toHaveBeenCalledTimes(1);
  });

  /** Loading, failed and live are three states: a first read that fails must not read as still loading. */
  it('says the prices cannot be reached when the first read fails', async () => {
    getLivePrices.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 503 })));

    const { el, text } = await render();

    expect(text()).toContain('livePrices.offlineTitle');
    expect(el.querySelector('p-skeleton')).toBeNull();
  });

  /** A tap onto the page and straight off it, before the first read lands, must leave nothing running. */
  it('opens no stream and retries nothing once the page is left mid-read', async () => {
    const pending = new Subject<PriceScreenDto>();
    getLivePrices.mockReturnValue(pending);
    const { fixture } = await render();

    fixture.destroy();
    pending.next(board());
    pending.complete();
    await vi.advanceTimersByTimeAsync(60_000);

    expect(streams).toHaveLength(0);
    expect(getLivePrices).toHaveBeenCalledTimes(1);
  });

  it('retries nothing once the page is left after a failed read', async () => {
    const pending = new Subject<PriceScreenDto>();
    getLivePrices.mockReturnValue(pending);
    const { fixture } = await render();

    fixture.destroy();
    pending.error(new HttpErrorResponse({ status: 0 }));
    await vi.advanceTimersByTimeAsync(60_000);

    expect(getLivePrices).toHaveBeenCalledTimes(1);
  });

  it('offers full screen only where the browser can do it', async () => {
    const { el } = await render();

    expect(el.querySelector('[data-action="fullscreen"]')).toBeNull();
  });

  /** For the computer behind a tenant's TV: the same board a paired TV shows, filling the screen. */
  it('draws the TV board full screen, and goes back to the list on leaving it', async () => {
    const requestFullscreen = vi.fn(() => Promise.resolve());
    let fullscreenElement: Element | null = null;
    Object.defineProperty(document, 'fullscreenEnabled', { configurable: true, get: () => true });
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => fullscreenElement,
    });
    Object.defineProperty(HTMLElement.prototype, 'requestFullscreen', {
      configurable: true,
      value: requestFullscreen,
    });

    try {
      const { fixture, el } = await render();
      const button = el.querySelector<HTMLButtonElement>('[data-action="fullscreen"]');
      expect(button).not.toBeNull();

      button!.click();
      expect(requestFullscreen).toHaveBeenCalledTimes(1);

      fullscreenElement = el.querySelector('[data-stage]');
      document.dispatchEvent(new Event('fullscreenchange'));
      fixture.detectChanges();
      expect(el.querySelector('app-tv-board')).not.toBeNull();

      fullscreenElement = null;
      document.dispatchEvent(new Event('fullscreenchange'));
      fixture.detectChanges();
      expect(el.querySelector('app-tv-board')).toBeNull();
    } finally {
      delete (document as unknown as Record<string, unknown>)['fullscreenEnabled'];
      delete (document as unknown as Record<string, unknown>)['fullscreenElement'];
      delete (HTMLElement.prototype as unknown as Record<string, unknown>)['requestFullscreen'];
    }
  });
});
