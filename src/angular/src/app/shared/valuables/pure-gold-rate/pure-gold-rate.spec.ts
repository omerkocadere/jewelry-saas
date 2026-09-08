import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type { DisplayCurrency, MetalGramRateDto } from '@core/api/models';
import { LanguageManager } from '@core/i18n';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { formatMoney } from '@shared/money';
import { providePrimeNG } from 'primeng/config';
import { NEVER, of, type Observable } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { deviationPercent, needsEntry, PureGoldRate } from './pure-gold-rate';

describe('pure gold rate', () => {
  it('is a display while the feed can answer', () => {
    expect(
      needsEntry({ gramRate: 7000, provider: 'Harem', lastKnown: 7000, lastKnownAsOf: null }),
    ).toBe(false);
  });

  it('becomes an input the moment the feed goes silent', () => {
    expect(
      needsEntry({ gramRate: null, provider: null, lastKnown: 7000, lastKnownAsOf: null }),
    ).toBe(true);
  });

  it('still asks when nothing was ever recorded', () => {
    expect(
      needsEntry({ gramRate: null, provider: null, lastKnown: null, lastKnownAsOf: null }),
    ).toBe(true);
  });

  // valueOr's own fallback for "the request itself has no answer yet" — loading, or failed
  // outright. The component gates this behind `!isLoading()` before it ever reaches the outage
  // banner (see the component spec below), but the pure function has to say "type it" for that
  // gate to have anything worth guarding.
  it('asks when the request itself has no answer yet', () => {
    expect(needsEntry(null)).toBe(true);
  });

  it('measures how far a typed figure is from the last known one', () => {
    expect(deviationPercent(7000, 7350)).toBe(5);
    expect(deviationPercent(7000, 70000)).toBe(900);
  });

  // Both cases above type high, which leaves Math.abs unpinned — remove it and these still pass
  // while a rate that halved returns -50, fails `>= 10`, and draws no warning at all.
  it('measures a drop the same way it measures a rise', () => {
    expect(deviationPercent(7000, 6650)).toBe(5);
  });

  // The warning fires above a threshold; there must be no such thing as dividing by zero here.
  it('has nothing to compare against when nothing is known', () => {
    expect(deviationPercent(null, 7000)).toBeNull();
    expect(deviationPercent(0, 7000)).toBeNull();
  });
});

/** Enough of {@link LanguageManager} to format the last-known caption without touching
 *  localStorage or navigator.language. */
const STUB_LANGUAGE = { currentDateFnsLocale: () => undefined } as unknown as LanguageManager;

@Component({
  imports: [PureGoldRate],
  template: `<app-pure-gold-rate [currency]="currency()" [(rate)]="rate" />`,
})
class HostComponent {
  readonly currency = signal<DisplayCurrency>('TRY');
  readonly rate = signal<number | null>(null);
}

/** Configures `HostComponent` against a stubbed feed serving `stream`. Does not render yet — the
 *  loading-window spec needs to assert *before* the request settles, so rendering is the caller's
 *  own step. */
async function configure(stream: Observable<MetalGramRateDto>): Promise<void> {
  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: LanguageManager, useValue: STUB_LANGUAGE },
      // A stub rather than provideHttpClientTesting: nothing here tests the request itself, only
      // what the component does with the answer.
      {
        provide: ExchangeRatesService,
        useValue: { getMetalGramRate: () => stream } as unknown as ExchangeRatesService,
      },
    ],
  }).compileComponents();
}

/** Renders `HostComponent` and waits for the stubbed feed to resolve. */
async function renderResolved(dto: MetalGramRateDto): Promise<ComponentFixture<HostComponent>> {
  await configure(of(dto));

  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture;
}

describe('PureGoldRate — the write path never carries a stale figure', () => {
  it('mirrors the feed onto `rate` while it answers', async () => {
    const fixture = await renderResolved({
      gramRate: 7000,
      provider: 'Harem',
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    expect(fixture.componentInstance.rate()).toBe(7000);
  });

  it('never seeds `rate` from `lastKnown` when the feed goes silent', async () => {
    const fixture = await renderResolved({
      gramRate: null,
      provider: null,
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    expect(fixture.componentInstance.rate()).toBeNull();
  });

  // The display branch renders `feedRate()`, never the two-way `rate` model — a caller may already
  // be writing a restored draft into `rate` while the feed still answers, and that draft must never
  // appear under "İşlem kuru" dressed up as the feed's own figure.
  it('renders the feed while it answers, even after a parent writes over `rate`', async () => {
    const fixture = await renderResolved({
      gramRate: 7000,
      provider: 'Harem',
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    // The constructor effect tracks only `quoted()` and reads `rate` under `untracked`, so this
    // write is never seen by the effect and survives.
    fixture.componentInstance.rate.set(9999);
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain(formatMoney(7000, 'en-US', 'TRY'));
    expect(text).not.toContain(formatMoney(9999, 'en-US', 'TRY'));
  });
});

describe('PureGoldRate — the loading window is quiet, never the alarm', () => {
  it('does not show the outage banner while the first fetch is still in flight', async () => {
    // NEVER: the request never resolves, holding the resource in `loading` for the assertion —
    // deliberately not awaiting `whenStable()`, which would hang forever against this stream.
    await configure(NEVER);

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).not.toContain('rate.feedDown');
    expect(text).toContain('rate.loading');
  });
});
