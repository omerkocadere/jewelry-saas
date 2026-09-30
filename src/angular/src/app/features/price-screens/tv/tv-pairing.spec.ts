import { HttpErrorResponse, type HttpContext } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { PairingTicket } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SESSIONLESS, SUPPRESS_ERRORS } from '@core/interceptors';
import { providePrimeNG } from 'primeng/config';
import { of, Subject, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { TvPairing } from './tv-pairing';

function ticket(code: string): PairingTicket {
  return { code, secret: `secret-${code}`, expiresAt: '2026-09-28T09:10:00Z' };
}

const gone = new HttpErrorResponse({ status: 404 });

describe('TvPairing', () => {
  let fixture: ComponentFixture<TvPairing>;
  let openPriceScreenPairing: ReturnType<typeof vi.fn>;
  let completePriceScreenPairing: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    vi.useFakeTimers();
    openPriceScreenPairing = vi
      .fn()
      .mockReturnValueOnce(of(ticket('111111')))
      .mockReturnValue(of(ticket('222222')));
    completePriceScreenPairing = vi.fn(() => of({ paired: false }));

    await TestBed.configureTestingModule({
      imports: [TvPairing],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        {
          provide: PriceScreensService,
          useValue: { openPriceScreenPairing, completePriceScreenPairing },
        },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(TvPairing);
    fixture.componentRef.setInput('now', Date.now());
    await vi.advanceTimersByTimeAsync(0);
  });

  afterEach(() => vi.useRealTimers());

  /** An unpaired TV has no session to lose: a refusal while pairing must not sign anyone out. */
  it('asks for and about its code outside the staff session', async () => {
    await vi.advanceTimersByTimeAsync(4_000);

    for (const [options] of [
      openPriceScreenPairing.mock.calls[0],
      completePriceScreenPairing.mock.calls[0].slice(1),
    ] as [{ context: HttpContext }][]) {
      expect(options.context.get(SESSIONLESS)).toBe(true);
      expect(options.context.get(SUPPRESS_ERRORS)).toBe('all');
    }
  });

  /**
   * The server decides when a code is gone. A TV that dropped its code early on its own clock left
   * the server accepting claims for a code nobody was showing — a screen paired to no TV.
   */
  it('keeps asking about its code for as long as the server holds it', async () => {
    await vi.advanceTimersByTimeAsync(9 * 60_000 + 56_000);

    expect(openPriceScreenPairing).toHaveBeenCalledOnce();
    expect(completePriceScreenPairing).toHaveBeenLastCalledWith(
      { code: '111111', secret: 'secret-111111' },
      expect.anything(),
    );
  });

  it('shows a new code once the server says the old one is gone', async () => {
    completePriceScreenPairing.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 404 })),
    );

    await vi.advanceTimersByTimeAsync(4_000);

    expect(openPriceScreenPairing).toHaveBeenCalledTimes(2);
  });

  /** A TV nobody pairs — removed, or its setup abandoned — must not ask the server for months. */
  it('stops asking after half an hour unpaired, and starts again on a touch', async () => {
    // The server retires each code ten minutes after opening it.
    let openedAt = Date.now();
    let opened = 1;
    openPriceScreenPairing.mockImplementation(() => {
      openedAt = Date.now();
      return of(ticket(String(++opened).repeat(6)));
    });
    completePriceScreenPairing.mockImplementation(() =>
      Date.now() - openedAt >= 10 * 60_000 ? throwError(() => gone) : of({ paired: false }),
    );

    await vi.advanceTimersByTimeAsync(30 * 60_000);
    const asked = completePriceScreenPairing.mock.calls.length;
    expect(openPriceScreenPairing).toHaveBeenCalledTimes(3);

    await vi.advanceTimersByTimeAsync(10 * 60_000);
    expect(completePriceScreenPairing.mock.calls.length).toBe(asked);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).not.toMatch(/\d{3} \d{3}/);

    document.dispatchEvent(new PointerEvent('pointerdown'));
    await vi.advanceTimersByTimeAsync(4_000);

    expect(openPriceScreenPairing).toHaveBeenCalledTimes(4);
    expect(completePriceScreenPairing.mock.calls.length).toBeGreaterThan(asked);
  });

  /**
   * Half an hour is checked when a code is gone, not on a timer: a code that arrived at 29:48 is on screen
   * while someone may be typing it, and the TV keeps asking about it past the half hour.
   */
  it('never falls quiet on a code it is still showing', async () => {
    const start = Date.now();
    completePriceScreenPairing.mockImplementation(({ code }: { code: string }) =>
      code === '111111' && Date.now() - start >= 29 * 60_000 + 48_000
        ? throwError(() => gone)
        : of({ paired: false }),
    );

    await vi.advanceTimersByTimeAsync(30 * 60_000 + 30_000);
    fixture.detectChanges();

    expect(completePriceScreenPairing).toHaveBeenLastCalledWith(
      { code: '222222', secret: 'secret-222222' },
      expect.anything(),
    );
    expect(fixture.nativeElement.textContent).toContain('222 222');
  });

  /** A slow network must not open a second code and swap the one on screen while someone types it. */
  it('asks one question at a time, and drops one left unanswered', async () => {
    completePriceScreenPairing.mockReturnValue(throwError(() => gone));
    openPriceScreenPairing.mockReturnValue(new Subject<PairingTicket>());

    await vi.advanceTimersByTimeAsync(13_000);
    expect(openPriceScreenPairing).toHaveBeenCalledTimes(2);

    await vi.advanceTimersByTimeAsync(3_000);
    expect(openPriceScreenPairing).toHaveBeenCalledTimes(3);
  });

  /** The server repeats "paired" for a minute; the page hears it once, not a fresh board read every poll. */
  it('passes a pairing on once', async () => {
    const paired = vi.fn();
    fixture.componentInstance.paired.subscribe(paired);
    completePriceScreenPairing.mockReturnValue(of({ paired: true }));

    await vi.advanceTimersByTimeAsync(12_000);

    expect(completePriceScreenPairing).toHaveBeenCalledTimes(3);
    expect(paired).toHaveBeenCalledOnce();
  });
});
