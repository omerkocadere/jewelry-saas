import { HttpErrorResponse, type HttpContext } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import type { PriceScreenDto } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { SESSIONLESS, SUPPRESS_ERRORS } from '@core/interceptors';
import { of, Subject, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { OPEN_BOARD_STREAM } from '../board-line';
import { ScreenConnection } from './screen-connection';

/** An EventSource the test drives: it records listeners and lets the test fire named events. */
class FakeStream {
  closed = false;
  private readonly listeners = new Map<string, ((event: MessageEvent<string>) => void)[]>();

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

function board(overrides: Partial<PriceScreenDto> = {}): PriceScreenDto {
  return {
    tenantName: 'Goldman',
    storeName: 'Avcılar',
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
        buy: 6950,
        sell: 7050,
      },
    ],
    pricesAsOf: '2026-09-28T11:32:02Z',
    serverTime: '2026-09-28T11:32:05Z',
    ...overrides,
  };
}

const unauthorized = new HttpErrorResponse({ status: 401 });
const removed = new HttpErrorResponse({ status: 404 });
const paused = new HttpErrorResponse({ status: 403 });
const offline = new HttpErrorResponse({ status: 0 });

describe('ScreenConnection', () => {
  let streams: FakeStream[];
  let getPriceScreen: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    vi.useFakeTimers();
    streams = [];
    getPriceScreen = vi.fn(() => of(board()));

    TestBed.configureTestingModule({
      providers: [
        ScreenConnection,
        { provide: PriceScreensService, useValue: { getPriceScreen } },
        {
          provide: OPEN_BOARD_STREAM,
          useValue: () => {
            const stream = new FakeStream();
            streams.push(stream);
            return stream as unknown as EventSource;
          },
        },
      ],
    });
  });

  afterEach(() => vi.useRealTimers());

  async function started(): Promise<ScreenConnection> {
    const connection = TestBed.inject(ScreenConnection);
    connection.start();
    await vi.advanceTimersByTimeAsync(0);
    return connection;
  }

  it('shows the board and opens the stream when the TV is paired', async () => {
    const connection = await started();

    expect(connection.state()).toEqual({ kind: 'live', board: board() });
    expect(streams).toHaveLength(1);
  });

  /** A TV's 401 is its pairing code, never a sign-out, and it reports its own failures on its own screen. */
  it('reads outside the staff session, with nothing toasted', async () => {
    await started();

    const [{ context }] = getPriceScreen.mock.calls[0] as [{ context: HttpContext }];
    expect(context.get(SESSIONLESS)).toBe(true);
    expect(context.get(SUPPRESS_ERRORS)).toBe('all');
  });

  /** 401: this TV holds no screen cookie — its answer is the pairing code, never the login page. */
  it('goes to its pairing code when the TV is not paired', async () => {
    getPriceScreen.mockReturnValue(throwError(() => unauthorized));

    const connection = await started();

    expect(connection.state().kind).toBe('pairing');
    expect(streams).toHaveLength(0);
  });

  it('goes to its pairing code when its screen was removed', async () => {
    getPriceScreen.mockReturnValue(throwError(() => removed));

    expect((await started()).state().kind).toBe('pairing');
  });

  it('says the screen is paused when the tenant’s subscription is', async () => {
    getPriceScreen.mockReturnValue(throwError(() => paused));

    expect((await started()).state().kind).toBe('inactive');
  });

  /** A paused TV's five-minute retry that finds no network has learned nothing new: it stays paused. */
  it('stays on its paused notice when the retry gets no answer at all', async () => {
    getPriceScreen.mockReturnValue(throwError(() => paused));
    const connection = await started();

    getPriceScreen.mockReturnValue(throwError(() => offline));
    await vi.advanceTimersByTimeAsync(5 * 60_000);

    expect(getPriceScreen).toHaveBeenCalledTimes(2);
    expect(connection.state().kind).toBe('inactive');
  });

  /** Removed while live: the server closes the stream, and the TV asks again — and learns it is unpaired. */
  it('asks again when the server closes the screen, and follows the answer', async () => {
    const connection = await started();
    getPriceScreen.mockReturnValue(throwError(() => removed));

    streams[0].fire('screen-closed', 'PriceScreen.Get.NotFound');
    await vi.advanceTimersByTimeAsync(0);

    expect(streams[0].closed).toBe(true);
    expect(connection.state().kind).toBe('pairing');
  });

  /**
   * A paired TV asks again every few seconds while its first read is slow. A read overtaken by a newer start
   * is cancelled: landing anyway, it would open a second stream nothing closes.
   */
  it('opens one stream however many starts overtake a slow read', async () => {
    const slow = new Subject<PriceScreenDto>();
    getPriceScreen.mockReturnValueOnce(slow).mockReturnValue(of(board()));

    const connection = TestBed.inject(ScreenConnection);
    connection.start();
    connection.start();
    await vi.advanceTimersByTimeAsync(0);
    slow.next(board());

    expect(slow.observed).toBe(false);
    expect(streams).toHaveLength(1);
    expect(connection.state().kind).toBe('live');
  });

  /** An overtaken read refused late must not flip a live TV back to its pairing code. */
  it('ignores the refusal of a read that was overtaken', async () => {
    const slow = new Subject<PriceScreenDto>();
    getPriceScreen.mockReturnValueOnce(slow).mockReturnValue(of(board()));

    const connection = TestBed.inject(ScreenConnection);
    connection.start();
    connection.start();
    await vi.advanceTimersByTimeAsync(0);
    slow.error(unauthorized);

    expect(connection.state().kind).toBe('live');
  });

  it('takes a new board from the stream, and marks which prices moved', async () => {
    const connection = await started();

    streams[0].fire(
      'board',
      JSON.stringify(board({ rows: [{ ...board().rows[0], buy: 6960, sell: 7040 }] })),
    );

    expect(connection.moves().get('GOLD:24')).toEqual({ buy: 1, sell: -1 });
  });

  /** A price that stays up after the line is cut is one the tenant may be held to. */
  it('stops trusting its figures after a minute of silence, and trusts them again once the line is back', async () => {
    const connection = await started();
    expect(connection.stale()).toBe(false);

    // The line is down: the start-over the silence prompts fails too.
    getPriceScreen.mockReturnValue(throwError(() => offline));
    await vi.advanceTimersByTimeAsync(61_000);
    expect(connection.stale()).toBe(true);

    getPriceScreen.mockReturnValue(of(board()));
    await vi.advanceTimersByTimeAsync(5_000);
    expect(connection.stale()).toBe(false);
  });

  it('keeps its last board and retries when the network drops, without going back to pairing', async () => {
    const connection = await started();
    getPriceScreen.mockReturnValue(throwError(() => offline));

    streams[0].fire('error');
    await vi.advanceTimersByTimeAsync(5_000);

    expect(connection.state().kind).toBe('live');
    expect(getPriceScreen).toHaveBeenCalledTimes(2);
  });

  /**
   * A connection that dies without a word — a router rebooting — raises no error on the stream until
   * TCP gives up, minutes later. Silence past the stale limit is the TV's own cue to start over.
   */
  it('starts over when its open stream goes silent past the stale limit', async () => {
    await started();

    await vi.advanceTimersByTimeAsync(62_000);

    expect(streams[0].closed).toBe(true);
    expect(getPriceScreen).toHaveBeenCalledTimes(2);
    expect(streams).toHaveLength(2);
  });

  /**
   * A proxy that kills the stream while the read still works: the read succeeding is not the line
   * being back, so the wait keeps doubling instead of hitting the server every five seconds forever.
   */
  it('backs off while the stream keeps failing, even though each read succeeds', async () => {
    await started();

    streams[0].fire('error');
    await vi.advanceTimersByTimeAsync(5_000);
    expect(getPriceScreen).toHaveBeenCalledTimes(2);

    streams[1].fire('error');
    await vi.advanceTimersByTimeAsync(5_000);
    expect(getPriceScreen).toHaveBeenCalledTimes(2);

    await vi.advanceTimersByTimeAsync(5_000);
    expect(getPriceScreen).toHaveBeenCalledTimes(3);
  });

  it('waits five seconds again once a stream has opened', async () => {
    await started();
    streams[0].fire('error');
    await vi.advanceTimersByTimeAsync(5_000);

    streams[1].fire('open');
    streams[1].fire('error');
    await vi.advanceTimersByTimeAsync(5_000);

    expect(getPriceScreen).toHaveBeenCalledTimes(3);
  });
});
