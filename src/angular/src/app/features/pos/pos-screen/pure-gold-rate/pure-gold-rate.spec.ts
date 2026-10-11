import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, signal, viewChild, type WritableSignal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { CounterRateDto, DisplayCurrency, GetCounterRateParams } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { LanguageManager } from '@core/i18n';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { numberBox } from '@shared/forms/number-box-testing';
import { formatMoney } from '@shared/money';
import { providePrimeNG } from 'primeng/config';
import {
  BehaviorSubject,
  NEVER,
  of,
  Subject,
  switchMap,
  throwError,
  timer,
  type Observable,
} from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { deviationPercent } from '@shared/money';
import {
  declaredRate,
  formatCountdown,
  needsEntry,
  PureGoldRate,
  type ReadOutLock,
} from './pure-gold-rate';

describe('pure gold rate', () => {
  it('is a display while the feed can answer', () => {
    expect(
      needsEntry({
        gramRate: 7000,
        source: 'Feed',
        asOf: null,
        lastKnown: 7000,
        lastKnownAsOf: null,
      }),
    ).toBe(false);
  });

  it('becomes an input the moment the feed goes silent', () => {
    expect(
      needsEntry({
        gramRate: null,
        source: null,
        asOf: null,
        lastKnown: 7000,
        lastKnownAsOf: null,
      }),
    ).toBe(true);
  });

  it('still asks when nothing was ever recorded', () => {
    expect(
      needsEntry({
        gramRate: null,
        source: null,
        asOf: null,
        lastKnown: null,
        lastKnownAsOf: null,
      }),
    ).toBe(true);
  });

  // `quoted`'s own fallback for "the request itself has no answer yet" — loading, or failed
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

/** What `HostComponent.readOn` holds until the control has said anything about its reading. */
const NEVER_SAID = Symbol('never said');

@Component({
  imports: [PureGoldRate],
  template: `<app-pure-gold-rate
    [currency]="currency()"
    [lock]="lock"
    [screenOffersRenewal]="screenOffers()"
    [renewing]="renewing()"
    [renewBlocked]="blocked()"
    (enteredRateChange)="enteredRate.set($event)"
    (rateInForceChange)="rateInForce.set($event)"
    (rateReadOnChange)="readOn.set($event)"
    (renewRequested)="renews = renews + 1"
  />`,
})
class HostComponent {
  /** The control itself: `refresh()` is what a parent calls after a refusal, and what these drive. */
  readonly rate = viewChild.required(PureGoldRate);

  readonly currency = signal<DisplayCurrency>('TRY');
  /** The typed figure as the POS holds it: only ever what the control reported. */
  readonly enteredRate = signal<number | null>(null);

  /**
   * Puts a figure in the control's box, where the seller's keys put it. A parent has no way to —
   * the control takes no figure from outside — so a spec that needs one typed writes the signal
   * the box itself writes, rather than driving the keys for every case that is not about them.
   */
  type(figure: number | null): void {
    (this.rate() as unknown as { enteredRate: WritableSignal<number | null> }).enteredRate.set(
      figure,
    );
  }
  /**
   * What the control last reported. `undefined` until it reports at all, so a control that never
   * reports fails every assertion below rather than passing the "none in force" ones by default.
   */
  readonly rateInForce = signal<number | null | undefined>(undefined);

  /** Whether the fiş has a rate to be sealed at, as the POS reads it off the report. */
  readonly satisfied = computed(() => {
    const rate = this.rateInForce();
    return rate === undefined ? null : rate !== null;
  });

  /** The lock the basket holds, as the POS hands it down. Null while it holds none. */
  readonly lockId = signal<string | null>(null);
  readonly refused: string[] = [];

  /**
   * What the control last said its figure was read on: a lock's id, null for no lock, and
   * `undefined` for nothing read yet. {@link NEVER_SAID} until it says at all, on
   * {@link rateInForce}'s reasoning — here `undefined` is one of the answers.
   */
  readonly readOn = signal<string | null | undefined | typeof NEVER_SAID>(NEVER_SAID);

  /** When that lock stops being sent, on this device's clock. */
  readonly deadline = signal<number | null>(null);
  readonly expired = signal(false);

  /**
   * The basket's lock as the POS hands it down — `SaleDraft.rateLock`, as much of it as the row
   * uses: the three readings above, and where the row says the server no longer knows a lock.
   */
  readonly lock: ReadOutLock = {
    id: this.lockId,
    deadline: this.deadline,
    expired: this.expired,
    refuse: (rateLockId) => void this.refused.push(rateLockId),
  };

  /**
   * The screen is offering the renewal itself — "Kur eskidi · Kuru yenile" where "Tamamla" was. At
   * the till that is `RateRenewalFlow.mustRenew`: a lapsed lock under a basket with lines in it,
   * or a renewal's question gone void over a lock that is still live.
   */
  readonly screenOffers = signal(false);
  /** A renewal is in flight. */
  readonly renewing = signal(false);
  /** A fiş is on its way: the rate may not be renewed under it. */
  readonly blocked = signal(false);
  renews = 0;
}

/** Every question the control has put to the counter-rate endpoint, in order. */
let asked: GetCounterRateParams[] = [];

/** Configures `HostComponent` against a stubbed endpoint that answers each question with `answer`.
 *  Does not render yet — the loading-window spec needs to assert *before* the request settles, so
 *  rendering is the caller's own step. */
async function configureWith(
  answer: (params: GetCounterRateParams) => Observable<CounterRateDto>,
): Promise<void> {
  asked = [];

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: LanguageManager, useValue: STUB_LANGUAGE },
      // A stub rather than provideHttpClientTesting: nothing here tests the request itself, only
      // what the component does with the answer.
      {
        provide: ValuationsService,
        useValue: {
          getCounterRate: (params: GetCounterRateParams) => {
            asked.push(params);
            return answer(params);
          },
        } as unknown as ValuationsService,
      },
    ],
  }).compileComponents();
}

/** {@link configureWith}, for a feed that answers every question the same way. */
async function configure(stream: Observable<CounterRateDto>): Promise<void> {
  await configureWith(() => stream);
}

/** Renders `HostComponent` and waits for the stubbed feed to resolve. */
async function renderResolved(dto: CounterRateDto): Promise<ComponentFixture<HostComponent>> {
  await configure(of(dto));

  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture;
}

describe('PureGoldRate — only what a person typed ever leaves', () => {
  // The finding this component was rewritten for. The model used to mirror `gramRate`, so a healthy
  // screen posted the feed's own number back as a *declaration*: with the server's freshness window
  // lapsed a moment later, the handler found no feed rate, fell back to that figure and stamped it
  // `Entered` — on a number nobody typed. Making the model unable to hold the feed's figure is what
  // makes that unrepresentable rather than merely checked.
  it('leaves the model empty while the feed answers', async () => {
    const fixture = await renderResolved({
      gramRate: 7000,
      source: 'Feed',
      asOf: null,
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    expect(fixture.componentInstance.enteredRate()).toBeNull();
  });

  it('never seeds the model from `lastKnown` when the feed goes silent', async () => {
    const fixture = await renderResolved({
      gramRate: null,
      source: null,
      asOf: null,
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    expect(fixture.componentInstance.enteredRate()).toBeNull();
  });

  // The display branch renders `boardRate()`, never the typed figure. Nothing can put one in while
  // the feed answers — the box is off screen and the control takes no figure from outside — so this
  // writes the box's own signal from the inside, to pin the read-out to the feed's figure alone:
  // whatever that signal held, it must never appear under "İşlem kuru" dressed up as the feed's.
  it('renders the feed while it answers, whatever the typed figure holds', async () => {
    const fixture = await renderResolved({
      gramRate: 7000,
      source: 'Feed',
      asOf: null,
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    // The figure is linked to `currency` and `boardRate`, neither of which this write moves, so it
    // is not cleared and survives to be rendered — or, as asserted, not rendered.
    fixture.componentInstance.type(9999);
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain(formatMoney(7000, 'en-US', 'TRY'));
    expect(text).not.toContain(formatMoney(9999, 'en-US', 'TRY'));
  });
});

/** The feed answering nothing at all — the state that puts the input on screen. */
const SILENT: CounterRateDto = {
  gramRate: null,
  source: null,
  asOf: null,
  lastKnown: 7000,
  lastKnownAsOf: null,
};

describe('PureGoldRate — a typed figure belongs to one currency and one silence', () => {
  it('drops a figure typed for the currency before it', async () => {
    const fixture = await renderResolved(SILENT);

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(fixture.componentInstance.enteredRate()).toBe(7100);

    fixture.componentInstance.currency.set('USD');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // A lira rate is not the dollar's. Carrying it across would put a figure nobody typed for this
    // currency on the wire, stamped `Entered`.
    expect(fixture.componentInstance.enteredRate()).toBeNull();
  });

  // The design's own ruling on the race: "besleme kazanır". Once it can speak it is the only
  // authority and the server ignores a declared figure outright, so a number typed during the outage
  // is history — and leaving it would let a feed that goes quiet again a minute later re-arm the
  // submit button on a figure nobody has looked at since.
  it('drops what was typed once the feed comes back', async () => {
    const feed = new BehaviorSubject<CounterRateDto>(SILENT);
    await configure(feed);

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(fixture.componentInstance.enteredRate()).toBe(7100);

    feed.next({ gramRate: 7050, source: 'Feed', asOf: null, lastKnown: 7050, lastKnownAsOf: null });
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance.enteredRate()).toBeNull();
    expect(fixture.componentInstance.satisfied()).toBe(true);
  });
});

describe('PureGoldRate — what the parent is told about its submit gate', () => {
  it('reports satisfied off the feed alone', async () => {
    const fixture = await renderResolved({
      gramRate: 7000,
      source: 'Feed',
      asOf: null,
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    expect(fixture.componentInstance.satisfied()).toBe(true);
  });

  // The parent cannot answer this for itself: the feed's figure is deliberately invisible to it, and
  // the model it *can* see is null in both the healthy case and the unanswered one.
  it('reports unsatisfied while the feed is silent and nobody has typed', async () => {
    const fixture = await renderResolved({
      gramRate: null,
      source: null,
      asOf: null,
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    expect(fixture.componentInstance.satisfied()).toBe(false);
  });

  it('reports satisfied once the counter types one', async () => {
    const fixture = await renderResolved({
      gramRate: null,
      source: null,
      asOf: null,
      lastKnown: 7000,
      lastKnownAsOf: null,
    });

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.componentInstance.satisfied()).toBe(true);
  });
});

describe('PureGoldRate — the rate in force', () => {
  it('reports what the counter typed as the rate in force while nothing else is', async () => {
    const fixture = await renderResolved(SILENT);

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.componentInstance.rateInForce()).toBe(7100);
  });
});

/** Everything the component has drawn, for the "is the field still there" assertions. */
function textOf(fixture: ComponentFixture<HostComponent>): string {
  return (fixture.nativeElement as HTMLElement).textContent ?? '';
}

describe('declaredRate', () => {
  it('is the figure typed', () => {
    expect(declaredRate(7100)).toBe(7100);
    expect(declaredRate(0.01)).toBe(0.01);
  });

  it('is nothing for an empty box', () => {
    expect(declaredRate(null)).toBeNull();
  });

  it('is nothing for a zero, which is no rate at all', () => {
    expect(declaredRate(0)).toBeNull();
  });
});

/**
 * The rate typed through the box PrimeNG draws, not written to the model. The box used to be told a
 * least of ₺0,01, and a bound handed to that box is a clamp: as focus leaves it, and on Enter, a
 * typed 0 became ₺0,01 — a rate in force, declared on the fiş and stamped `Entered`, that nobody
 * typed.
 */
describe('PureGoldRate — a rate typed in the box itself', () => {
  /** The rate box as PrimeNG drew it. */
  const rateInput = (fixture: ComponentFixture<HostComponent>) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('#pureGoldRateRate')!;

  /** Lets what the box told the model reach the report the parent reads. */
  async function settle(fixture: ComponentFixture<HostComponent>): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  /** The two ways an entry ends: focus leaves the box, or Enter. */
  const ENDINGS = [
    ['the box is left', 'leave'],
    ['Enter in the box', 'enter'],
  ] as const;

  it.each(ENDINGS)('reads a typed 0 as no rate at all, once %s', async (_, ending) => {
    const fixture = await renderResolved(SILENT);
    const box = numberBox(rateInput(fixture));

    box.type('0');
    box[ending]();
    await settle(fixture);

    // Exactly an empty box: no rate in force, so the fiş has nothing to be sealed at.
    expect(fixture.componentInstance.rateInForce()).toBeNull();
    expect(fixture.componentInstance.satisfied()).toBe(false);
    expect(declaredRate(fixture.componentInstance.enteredRate())).toBeNull();
    // Still what the seller typed: the box has not turned it into a rate of its own.
    expect(rateInput(fixture).value).toBe('₺0.00');
    // And nothing measures how far "no rate" is from the last known one.
    expect(textOf(fixture)).not.toContain('rate.farFromLastKnown');
  });

  it('reads a 0 typed over a rate as no rate at all, and leaves it in the box', async () => {
    const fixture = await renderResolved(SILENT);
    const box = numberBox(rateInput(fixture));
    box.type('7100');
    box.leave();
    await settle(fixture);
    expect(fixture.componentInstance.rateInForce()).toBe(7100);

    box.type('0');
    box.leave();
    await settle(fixture);

    expect(fixture.componentInstance.rateInForce()).toBeNull();
    expect(fixture.componentInstance.satisfied()).toBe(false);
    expect(rateInput(fixture).value).toBe('₺0.00');
  });

  it('takes the rate typed, as typed', async () => {
    const fixture = await renderResolved(SILENT);
    const box = numberBox(rateInput(fixture));

    box.type('7100.5');
    box.leave();
    await settle(fixture);

    expect(fixture.componentInstance.enteredRate()).toBe(7100.5);
    expect(fixture.componentInstance.rateInForce()).toBe(7100.5);
    expect(fixture.componentInstance.satisfied()).toBe(true);
    expect(rateInput(fixture).value).toBe('₺7,100.50');
  });

  it('still keeps a minus sign out of the box', async () => {
    // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can be
    // typed under it.
    const fixture = await renderResolved(SILENT);

    numberBox(rateInput(fixture)).type('-5');
    await settle(fixture);

    expect(rateInput(fixture).value).toBe('₺5.00');
    expect(fixture.componentInstance.enteredRate()).toBe(5);
  });
});

/**
 * The press a tap or a click begins with, as the browser sends it — and hands it back, so a spec
 * can ask whether its default was prevented. That default is what moves the focus to the button.
 */
function pressed(target: HTMLElement): MouseEvent {
  const press = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
  target.dispatchEvent(press);

  return press;
}

describe('PureGoldRate — a refresh over a failed request keeps the field on screen', () => {
  // The one state `isLoading() && !hasValue()` got wrong. Reloading from 'error' is allowed,
  // `isLoading()` covers 'reloading', and `hasValue()` stays false while the error stands — so both
  // terms were true and the template flipped out of the input state into "Kur alınıyor…" for the
  // length of every failed request, tearing the <p-inputnumber> out of the DOM and taking focus and
  // the phone's keyboard with it. `status() === 'loading'` is the distinction Angular already draws:
  // a fresh request, never a reload.
  //
  // The retry is `refresh()`, which is the only thing that re-asks: a refused write sends the
  // control back to its feed, and that is exactly the moment the counter is mid-sale with the
  // keyboard open.
  it('keeps the input mounted while a failing feed is retried', async () => {
    // The request has to take *time* to fail, or there is no window to assert in: a synchronously
    // erroring stream is back in 'error' within one microtask, and the flash this pins lasts exactly
    // as long as a real request to an unreachable feed does.
    const ROUND_TRIP_MS = 200;
    const unreachable = timer(ROUND_TRIP_MS).pipe(
      switchMap(() => throwError(() => new Error('the feed is unreachable'))),
    );

    vi.useFakeTimers();

    try {
      await configure(unreachable);

      const fixture = TestBed.createComponent(HostComponent);
      fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(ROUND_TRIP_MS);
      fixture.detectChanges();

      // A failed first load already asks for the figure — the counter types one and carries on.
      const input = () => (fixture.nativeElement as HTMLElement).querySelector('#pureGoldRateRate');
      expect(textOf(fixture)).toContain('rate.feedDown');
      expect(input()).not.toBeNull();

      fixture.componentInstance.type(7100);
      fixture.detectChanges();

      // The refusal sends it back to the feed: the retry is in flight and the feed is still down.
      // The resource is 'reloading' with no value — what the old `isLoading() && !hasValue()` read
      // as "loading".
      fixture.componentInstance.rate().refresh();
      fixture.detectChanges();
      fixture.detectChanges();

      expect(textOf(fixture)).not.toContain('rate.loading');
      expect(textOf(fixture)).toContain('rate.feedDown');
      expect(input()).not.toBeNull();
      expect(fixture.componentInstance.enteredRate()).toBe(7100);

      // And it is still there once the retry has failed too.
      await vi.advanceTimersByTimeAsync(ROUND_TRIP_MS);
      fixture.detectChanges();

      expect(input()).not.toBeNull();
    } finally {
      vi.useRealTimers();
    }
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

/** The feed answering, as a lock opened over it would carry it. */
const FEED: CounterRateDto = {
  gramRate: 7000,
  source: 'Feed',
  asOf: null,
  lastKnown: 7000,
  lastKnownAsOf: null,
};

describe('PureGoldRate — the basket’s lock', () => {
  it('asks the rate on the lock once the basket has one', async () => {
    const fixture = await renderResolved(FEED);
    expect(asked.at(-1)?.RateLockId).toBeUndefined();

    fixture.componentInstance.lockId.set('lock-1');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(asked.at(-1)).toEqual({ Metal: 'Gold', Currency: 'TRY', RateLockId: 'lock-1' });
  });

  // "Besleme sessizken açılan kilit de sessizdir": the counter typed a rate, then scanned a piece.
  // The lock arriving re-asks the rate on it — a fresh request by Angular's count — and that must
  // neither take the field out from under the seller nor drop the figure in it.
  it('keeps the field and the typed figure when a lock opens over a silent feed', async () => {
    const onLock = new Subject<CounterRateDto>();
    await configureWith((params) => (params.RateLockId ? onLock : of(SILENT)));

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance.lockId.set('lock-1');
    // Not `whenStable`: the ask on the lock is pending, and it would wait on it for good.
    fixture.detectChanges();
    fixture.detectChanges();

    const input = () => (fixture.nativeElement as HTMLElement).querySelector('#pureGoldRateRate');
    expect(textOf(fixture)).not.toContain('rate.loading');
    expect(input()).not.toBeNull();
    expect(fixture.componentInstance.enteredRate()).toBe(7100);
    expect(fixture.componentInstance.satisfied()).toBe(true);

    onLock.next(SILENT);
    onLock.complete();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(input()).not.toBeNull();
    expect(fixture.componentInstance.enteredRate()).toBe(7100);
  });

  it('drops what was typed when the lock’s snapshot has a rate of its own', async () => {
    // Typed in an outage that ended before the basket was priced: the lock carries the feed's
    // figure, and the server would ignore a declared one.
    await configureWith((params) => of(params.RateLockId ? FEED : SILENT));

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance.lockId.set('lock-1');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance.enteredRate()).toBeNull();
    expect(fixture.componentInstance.rateInForce()).toBe(7000);
  });

  it('reports a lock the server no longer knows', async () => {
    await configureWith((params) =>
      params.RateLockId
        ? throwError(
            () => new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }),
          )
        : of(FEED),
    );

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance.lockId.set('lock-1');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.componentInstance.refused).toEqual(['lock-1']);
  });
});

/**
 * The figure on hand is held through the next ask, so the row does not blank as the basket takes a
 * lock. What that figure may not do meanwhile is seal a fiş: the fiş goes out on the new lock, at a
 * rate this row has not shown yet. So the parent is told which lock the figure in force was read
 * on, and holds "Tamamla" until it is the basket's own.
 */
describe('PureGoldRate — which lock its figure was read on', () => {
  /** A fixture drawn and settled against whatever `configureWith` was told to answer. */
  async function drawn(): Promise<ComponentFixture<HostComponent>> {
    const fixture = TestBed.createComponent(HostComponent);
    await settled(fixture);

    return fixture;
  }

  async function settled(fixture: ComponentFixture<HostComponent>): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('is no lock while the basket holds none', async () => {
    const fixture = await renderResolved(FEED);

    expect(fixture.componentInstance.readOn()).toBeNull();
  });

  it('is still the reading before while the lock’s own rate is on its way, and the lock’s once that lands', async () => {
    const onLock = new Subject<CounterRateDto>();
    await configureWith((params) => (params.RateLockId ? onLock : of(FEED)));
    const fixture = await drawn();

    fixture.componentInstance.lockId.set('lock-1');
    // Not `whenStable`: the ask on the lock is pending, and it would wait on it for good.
    fixture.detectChanges();
    fixture.detectChanges();

    // The moment's 7.000 is still what is shown, and it is said to be the moment's.
    expect(fixture.componentInstance.rateInForce()).toBe(7000);
    expect(fixture.componentInstance.readOn()).toBeNull();

    onLock.next({ ...FEED, gramRate: 7010 });
    onLock.complete();
    await settled(fixture);

    expect(fixture.componentInstance.rateInForce()).toBe(7010);
    expect(fixture.componentInstance.readOn()).toBe('lock-1');
  });

  it('is still the lock before while a renewed lock’s rate is on its way', async () => {
    const onRenewed = new Subject<CounterRateDto>();
    await configureWith((params) => (params.RateLockId === 'lock-2' ? onRenewed : of(FEED)));
    const fixture = await drawn();
    fixture.componentInstance.lockId.set('lock-1');
    await settled(fixture);
    expect(fixture.componentInstance.readOn()).toBe('lock-1');

    fixture.componentInstance.lockId.set('lock-2');
    fixture.detectChanges();
    fixture.detectChanges();

    expect(fixture.componentInstance.readOn()).toBe('lock-1');

    onRenewed.next({ ...FEED, gramRate: 7010 });
    onRenewed.complete();
    await settled(fixture);

    expect(fixture.componentInstance.readOn()).toBe('lock-2');
  });

  it('is the lock it was handed once the ask on it has failed: nothing of the reading before is in force, and the box is the way through', async () => {
    // It must not be able to stick. A failed ask leaves no figure held, so there is nothing from
    // another lock on screen to wait out: the input is, and what the counter types stands.
    await configureWith((params) =>
      params.RateLockId ? throwError(() => new Error('the feed is unreachable')) : of(FEED),
    );
    const fixture = await drawn();

    fixture.componentInstance.lockId.set('lock-1');
    await settled(fixture);

    expect(fixture.componentInstance.readOn()).toBe('lock-1');
    expect(fixture.componentInstance.rateInForce()).toBeNull();
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('#pureGoldRateRate'),
    ).not.toBeNull();

    fixture.componentInstance.type(7100);
    await settled(fixture);

    expect(fixture.componentInstance.rateInForce()).toBe(7100);
    expect(fixture.componentInstance.readOn()).toBe('lock-1');
  });

  it('goes back to no lock, by way of the lock it had, when the basket lets its lock go', async () => {
    const onNone = new Subject<CounterRateDto>();
    let asksOnNone = 0;
    await configureWith((params) => {
      if (params.RateLockId) return of(FEED);

      // The first ask on no lock is the till opening; the next is the basket letting its lock go.
      return asksOnNone++ === 0 ? of(FEED) : onNone;
    });
    const fixture = await drawn();
    fixture.componentInstance.lockId.set('lock-1');
    await settled(fixture);

    // The fiş was completed and the basket reset.
    fixture.componentInstance.lockId.set(null);
    fixture.detectChanges();
    fixture.detectChanges();

    expect(fixture.componentInstance.readOn()).toBe('lock-1');

    onNone.next(FEED);
    onNone.complete();
    await settled(fixture);

    expect(fixture.componentInstance.readOn()).toBeNull();
  });

  it('has read nothing yet while its very first ask is still out — which is not "read on no lock"', async () => {
    await configure(NEVER);
    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    fixture.detectChanges();

    expect(fixture.componentInstance.readOn()).toBeUndefined();
  });

  /**
   * An earlier read failed and the counter typed a rate: that figure is in force with no answer on
   * hand. When the basket then takes a lock, the row asks its rate on it — and until that ask has
   * ended the typed figure is not the lock's. The lock may hold a rate of its own, and that is
   * what a fiş sent in that moment would be sealed at, under a gram figure worked out from the
   * typed one. Said to be the lock's at once, "Tamamla" was live over "Kur alınıyor…".
   */
  describe('with a rate typed after a read that failed, as the basket takes a lock', () => {
    /** The row with 7.100 typed over a failed read, and the basket's lock just handed to it. */
    async function typedOverAFailedRead(
      onLock: Observable<CounterRateDto>,
    ): Promise<ComponentFixture<HostComponent>> {
      await configureWith((params) =>
        params.RateLockId ? onLock : throwError(() => new Error('the feed is unreachable')),
      );
      const fixture = await drawn();
      fixture.componentInstance.type(7100);
      await settled(fixture);

      // Asked on no lock, and failed: the typed figure is what is in force, and it is no lock's.
      expect(fixture.componentInstance.rateInForce()).toBe(7100);
      expect(fixture.componentInstance.readOn()).toBeNull();

      fixture.componentInstance.lockId.set('lock-1');
      // Not `whenStable`: the ask on the lock is pending, and it would wait on it for good.
      fixture.detectChanges();
      fixture.detectChanges();

      return fixture;
    }

    it('has read nothing on that lock while the ask on it is still out, though the typed rate is still in force', async () => {
      const fixture = await typedOverAFailedRead(NEVER);

      expect(fixture.componentInstance.rateInForce()).toBe(7100);
      expect(fixture.componentInstance.readOn()).toBeUndefined();
    });

    it('is the lock’s once that ask answers, at the lock’s own rate', async () => {
      const onLock = new Subject<CounterRateDto>();
      const fixture = await typedOverAFailedRead(onLock);

      onLock.next(FEED);
      onLock.complete();
      await settled(fixture);

      expect(fixture.componentInstance.readOn()).toBe('lock-1');
      expect(fixture.componentInstance.rateInForce()).toBe(7000);
      expect(fixture.componentInstance.enteredRate()).toBeNull();
    });

    it('is the lock’s once that ask fails as well, on the typed rate: an ask ends one way or the other', async () => {
      const onLock = new Subject<CounterRateDto>();
      const fixture = await typedOverAFailedRead(onLock);

      onLock.error(new Error('the feed is unreachable'));
      await settled(fixture);

      expect(fixture.componentInstance.readOn()).toBe('lock-1');
      expect(fixture.componentInstance.rateInForce()).toBe(7100);
    });
  });
});

describe('formatCountdown', () => {
  it.each([
    [570_000, '9:30'],
    [60_000, '1:00'],
    [7_000, '0:07'],
    // A second that has started is a second still left: 0:01 until the lock is really out.
    [200, '0:01'],
    [0, '0:00'],
    [-3_000, '0:00'],
  ])('reads %d ms as %s', (msLeft, expected) => {
    expect(formatCountdown(msLeft)).toBe(expected);
  });
});

describe('PureGoldRate — "Sepet kuru"', () => {
  const renewButton = (fixture: ComponentFixture<HostComponent>) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
      'button[aria-label="rate.renew"]',
    );

  /** Renders the feed answering, with the basket holding a lock that has `msLeft` to run. */
  async function renderLocked(msLeft: number): Promise<ComponentFixture<HostComponent>> {
    const fixture = await renderResolved(FEED);

    fixture.componentInstance.lockId.set('lock-1');
    fixture.componentInstance.deadline.set(Date.now() + msLeft);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  it('is the plain transaction rate while the basket holds no lock', async () => {
    const fixture = await renderResolved(FEED);

    expect(textOf(fixture)).toContain('rate.transaction');
    expect(textOf(fixture)).not.toContain('rate.basket');
    expect(renewButton(fixture)).toBeNull();
  });

  it('is captioned as the basket’s own, with the time left and a way to renew it', async () => {
    const fixture = await renderLocked(9 * 60_000);

    expect(textOf(fixture)).toContain('rate.basket');
    expect(textOf(fixture)).not.toContain('rate.transaction');
    expect(textOf(fixture)).toMatch(/[89]:\d\d/);
    expect(renewButton(fixture)).not.toBeNull();
  });

  it('keeps the dot with the time it introduces, as one item of the row that wraps', async () => {
    // The figures wrap under the caption at 375 px. As two items of that row, a wrap between them
    // left the dot alone at the end of a line with the time below it.
    const fixture = await renderLocked(9 * 60_000);

    const dot = [...(fixture.nativeElement as HTMLElement).querySelectorAll('span')].find(
      (span) => span.textContent?.trim() === '·',
    )!;
    const group = dot.parentElement!;

    expect(group.classList.contains('flex-wrap')).toBe(false);
    expect(group.textContent).toMatch(/·\s*[89]:\d\d/);
    expect(group.parentElement!.classList.contains('flex-wrap')).toBe(true);
  });

  it('asks for a renewal and does nothing else about it', async () => {
    // Re-pricing a basket is not this control's to do: it has no basket.
    const fixture = await renderLocked(9 * 60_000);

    renewButton(fixture)!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.renews).toBe(1);
  });

  it('does not let a press on its action take the focus from wherever it is', async () => {
    const fixture = await renderLocked(9 * 60_000);

    expect(pressed(renewButton(fixture)!).defaultPrevented).toBe(true);
  });

  it('greys its action, without spinning it, while a renewal may not be asked', async () => {
    // A fiş is being sealed on this lock. Enabled, the button was a tap that did nothing.
    const fixture = await renderLocked(9 * 60_000);

    fixture.componentInstance.blocked.set(true);
    fixture.detectChanges();

    expect(renewButton(fixture)!.disabled).toBe(true);
    expect(renewButton(fixture)!.querySelector('.pi-spinner')).toBeNull();

    renewButton(fixture)!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.renews).toBe(0);
  });

  /**
   * The span the rate in force is drawn in — the one that holds the figure itself, not the row's span
   * around it. Once the "/gr" beside the figure was dropped, a lapsed lock left the figure the only
   * text in that row span too, and the first span to match was the row.
   */
  const figure = (fixture: ComponentFixture<HostComponent>) =>
    [...(fixture.nativeElement as HTMLElement).querySelectorAll('span')].find(
      (span) =>
        span.childElementCount === 0 &&
        span.textContent?.trim() === formatMoney(7000, 'en-US', 'TRY'),
    )!;

  it('drops the countdown and its action once the lock has lapsed under lines, and keeps the figure', async () => {
    const fixture = await renderLocked(9 * 60_000);

    fixture.componentInstance.expired.set(true);
    // Lines priced on it are still in the basket: the screen's own "Kur eskidi · Kuru yenile" has
    // taken the place of "Tamamla", and two ways to do one thing would be one too many.
    fixture.componentInstance.screenOffers.set(true);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('rate.basket');
    expect(figure(fixture).classList.contains('text-muted-color')).toBe(true);
    expect(textOf(fixture)).not.toMatch(/\d:\d\d/);
    expect(renewButton(fixture)).toBeNull();
  });

  it('keeps the way to renew a lapsed lock the screen is not offering to renew', async () => {
    // Over an empty basket nothing is stale, so the screen says nothing — and the lock is still
    // the one this row shows. Without the action here it was a muted "Sepet kuru" with nothing to
    // tap until the next pricing action took a new lock.
    const fixture = await renderLocked(9 * 60_000);

    fixture.componentInstance.expired.set(true);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('rate.basket');
    expect(figure(fixture).classList.contains('text-muted-color')).toBe(true);
    // No time left to state, and no dot left introducing one.
    expect(textOf(fixture)).not.toMatch(/\d:\d\d/);
    expect(textOf(fixture)).not.toContain('·');
    expect(renewButton(fixture)).not.toBeNull();

    renewButton(fixture)!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.renews).toBe(1);
  });

  it('leaves the renewal to the screen over a live lock too, and goes on counting it down', async () => {
    // A renewal's question went void — the basket was written under it — over a lock that is
    // still good. The screen says "Kur eskidi · Kuru yenile" where "Tamamla" was; drawn here as
    // well, the same act had two controls a thumb apart, one of them beside a running countdown.
    const fixture = await renderLocked(9 * 60_000);

    fixture.componentInstance.screenOffers.set(true);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('rate.basket');
    expect(textOf(fixture)).toMatch(/[89]:\d\d/);
    expect(renewButton(fixture)).toBeNull();
  });

  it('greys and spins that action over a lapsed lock exactly as over a live one', async () => {
    const fixture = await renderLocked(9 * 60_000);
    fixture.componentInstance.expired.set(true);

    // A fiş on its way: greyed, not spinning.
    fixture.componentInstance.blocked.set(true);
    fixture.detectChanges();

    expect(renewButton(fixture)!.disabled).toBe(true);
    expect(renewButton(fixture)!.querySelector('.pi-spinner')).toBeNull();

    // The renewal itself in flight: greyed, and spinning.
    fixture.componentInstance.blocked.set(false);
    fixture.componentInstance.renewing.set(true);
    fixture.detectChanges();

    expect(renewButton(fixture)!.disabled).toBe(true);
    expect(renewButton(fixture)!.querySelector('.pi-spinner')).not.toBeNull();
  });

  it('shows a live lock as it always has: the figure, the dot, the time left and the action', async () => {
    const fixture = await renderLocked(9 * 60_000);

    expect(figure(fixture).classList.contains('text-muted-color')).toBe(false);
    expect(textOf(fixture)).toMatch(/·\s*[89]:\d\d/);
    expect(renewButton(fixture)).not.toBeNull();
    expect(renewButton(fixture)!.disabled).toBe(false);
  });

  it.each([
    ['is offering the renewal', true],
    ['is not', false],
  ])('asks the server nothing as the lock lapses, while the screen %s', async (_, offered) => {
    // "Saat yalnız ekran durumunu çevirir, istek atmaz": the lock runs out on this device's clock,
    // the row turns, and the rate goes on being the one asked on the lock the basket holds. A tab
    // left open overnight, or a phone woken from sleep, sends nothing by itself.
    vi.useFakeTimers();

    try {
      await configure(of(FEED));

      const fixture = TestBed.createComponent(HostComponent);
      const flush = async (ms = 0) => {
        fixture.detectChanges();
        await vi.advanceTimersByTimeAsync(ms);
        fixture.detectChanges();
      };
      fixture.componentInstance.lockId.set('lock-1');
      fixture.componentInstance.deadline.set(Date.now() + 3_000);
      await flush();

      const sent = [...asked];
      expect(sent.at(-1)?.RateLockId).toBe('lock-1');

      // The count runs out, and then the holder says so.
      await flush(5_000);
      fixture.componentInstance.expired.set(true);
      fixture.componentInstance.screenOffers.set(offered);
      await flush(60_000);

      expect(asked).toEqual(sent);
    } finally {
      vi.useRealTimers();
    }
  });

  it('counts the lock down on this device’s clock', async () => {
    vi.useFakeTimers();

    try {
      await configure(of(FEED));

      const fixture = TestBed.createComponent(HostComponent);
      fixture.componentInstance.lockId.set('lock-1');
      fixture.componentInstance.deadline.set(Date.now() + 90_000);
      fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();

      expect(textOf(fixture)).toContain('1:30');

      await vi.advanceTimersByTimeAsync(30_000);
      fixture.detectChanges();

      expect(textOf(fixture)).toContain('1:00');
    } finally {
      vi.useRealTimers();
    }
  });
});

describe('PureGoldRate — the countdown’s clock runs only while a lock counts down', () => {
  /** Renders the till idle under fake timers, and watches every timer the page starts and stops. */
  async function renderWatched() {
    const started = vi.spyOn(globalThis, 'setInterval');
    const stopped = vi.spyOn(globalThis, 'clearInterval');

    await configure(of(FEED));

    const fixture = TestBed.createComponent(HostComponent);
    const flush = async (ms = 0) => {
      fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    await flush();

    return {
      fixture,
      flush,
      /** The once-a-second timers started so far — the countdown's; nothing else here ticks at that rate. */
      clocks: () => started.mock.results.filter((_, call) => started.mock.calls[call][1] === 1_000),
      stopped,
    };
  }

  // Fake timers before the spies and real ones after them: the spies wrap the fakes.
  const underFakeTimers = async (run: () => Promise<void>) => {
    vi.useFakeTimers();

    try {
      await run();
    } finally {
      vi.restoreAllMocks();
      vi.useRealTimers();
    }
  };

  it('runs no timer on a till that holds no lock', async () => {
    await underFakeTimers(async () => {
      // A till left open all day with an empty basket has nothing to count.
      const { flush, clocks } = await renderWatched();

      await flush(5 * 60_000);

      expect(clocks()).toHaveLength(0);
    });
  });

  it('starts one as a lock is held, and from the present however long the till sat idle', async () => {
    await underFakeTimers(async () => {
      const { fixture, flush, clocks } = await renderWatched();
      await flush(5 * 60_000);

      fixture.componentInstance.lockId.set('lock-1');
      fixture.componentInstance.deadline.set(Date.now() + 90_000);
      await flush();

      expect(clocks()).toHaveLength(1);
      // Counted from now, not from the moment the screen was drawn five minutes ago.
      expect(textOf(fixture)).toContain('1:30');

      await flush(30_000);

      expect(textOf(fixture)).toContain('1:00');
      expect(clocks()).toHaveLength(1);
    });
  });

  it('stops it once the lock has lapsed, and starts another for the lock that replaces it', async () => {
    await underFakeTimers(async () => {
      const { fixture, flush, clocks, stopped } = await renderWatched();

      fixture.componentInstance.lockId.set('lock-1');
      fixture.componentInstance.deadline.set(Date.now() + 90_000);
      await flush();

      fixture.componentInstance.expired.set(true);
      await flush();

      expect(stopped).toHaveBeenCalledWith(clocks()[0].value);

      // Renewed: a new lock, a new deadline, and a count again.
      fixture.componentInstance.lockId.set('lock-2');
      fixture.componentInstance.deadline.set(Date.now() + 600_000);
      fixture.componentInstance.expired.set(false);
      await flush();

      expect(clocks()).toHaveLength(2);
      expect(textOf(fixture)).toContain('10:00');
    });
  });

  it('stops it when the basket lets its lock go', async () => {
    await underFakeTimers(async () => {
      // A fiş completed: the basket is reset and holds no lock.
      const { fixture, flush, clocks, stopped } = await renderWatched();

      fixture.componentInstance.lockId.set('lock-1');
      fixture.componentInstance.deadline.set(Date.now() + 90_000);
      await flush();

      fixture.componentInstance.lockId.set(null);
      fixture.componentInstance.deadline.set(null);
      await flush();

      expect(stopped).toHaveBeenCalledWith(clocks()[0].value);
    });
  });

  it('stops it when the screen is left with the lock still counting down', async () => {
    await underFakeTimers(async () => {
      // Navigated away mid-basket: the count had minutes to run, and nothing is left to read it.
      const { fixture, flush, clocks, stopped } = await renderWatched();

      fixture.componentInstance.lockId.set('lock-1');
      fixture.componentInstance.deadline.set(Date.now() + 90_000);
      await flush();

      expect(clocks()).toHaveLength(1);
      expect(stopped).not.toHaveBeenCalledWith(clocks()[0].value);

      fixture.destroy();

      expect(stopped).toHaveBeenCalledWith(clocks()[0].value);
    });
  });
});

describe('PureGoldRate — a lock opened in the feed’s silence can be renewed from the read-out', () => {
  const renewButton = (fixture: ComponentFixture<HostComponent>) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
      'button[aria-label="rate.renew"]',
    );

  const input = (fixture: ComponentFixture<HostComponent>) =>
    (fixture.nativeElement as HTMLElement).querySelector('#pureGoldRateRate');

  /**
   * Renders a feed that says what `onLock` says for each lock — and nothing for a request that
   * carries none — with the basket holding `lock-1`, nine minutes left on it.
   */
  async function renderHolding(
    onLock: (rateLockId: string) => CounterRateDto,
  ): Promise<ComponentFixture<HostComponent>> {
    await configureWith((params) => of(params.RateLockId ? onLock(params.RateLockId) : SILENT));

    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.lockId.set('lock-1');
    fixture.componentInstance.deadline.set(Date.now() + 9 * 60_000);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  /** The basket takes `lock-2`, as a renewal installs it. */
  async function renewOnto(fixture: ComponentFixture<HostComponent>): Promise<void> {
    fixture.componentInstance.lockId.set('lock-2');
    fixture.componentInstance.deadline.set(Date.now() + 10 * 60_000);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('says whose rate the counter is typing, how long it stands, and offers to ask again', async () => {
    // Opened while the feed was down, the lock holds no rate — and goes on holding none after the
    // feed is back. Without a way to renew it here, the till said "Kur beslemesi yok" for the rest
    // of the lock's ten minutes.
    const fixture = await renderHolding(() => SILENT);

    expect(textOf(fixture)).toContain('rate.feedDown');
    expect(input(fixture)).not.toBeNull();
    expect(textOf(fixture)).toContain('rate.basket');
    expect(textOf(fixture)).toMatch(/[89]:\d\d/);

    renewButton(fixture)!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.renews).toBe(1);
  });

  it('leaves the focus in the rate box when the renewal beside it is pressed', async () => {
    // The seller is typing the rate. A press that blurred the box took the caret, and on a phone
    // the keyboard, out from under them. The press's own default is what moves the focus; the
    // click that follows it still asks for the renewal.
    const fixture = await renderHolding(() => SILENT);

    expect(pressed(renewButton(fixture)!).defaultPrevented).toBe(true);

    renewButton(fixture)!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.renews).toBe(1);
  });

  it('shows none of that while the basket holds no lock', async () => {
    // Nothing is held, so there is nothing to renew: the next pricing action opens a lock itself.
    const fixture = await renderResolved(SILENT);

    expect(input(fixture)).not.toBeNull();
    expect(textOf(fixture)).not.toContain('rate.basket');
    expect(textOf(fixture)).not.toContain('rate.transaction');
    expect(renewButton(fixture)).toBeNull();
  });

  it('leaves the renewal to the screen once the lock has lapsed under lines', async () => {
    // As over a rate in force: "Kur eskidi · Kuru yenile" takes the place of "Tamamla".
    const fixture = await renderHolding(() => SILENT);

    fixture.componentInstance.expired.set(true);
    fixture.componentInstance.screenOffers.set(true);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('rate.basket');
    expect(textOf(fixture)).not.toMatch(/\d:\d\d/);
    expect(renewButton(fixture)).toBeNull();
    expect(input(fixture)).not.toBeNull();
  });

  it('keeps the way to renew a lapsed silent lock the screen is not offering to renew', async () => {
    // The empty basket's lock, opened in an outage and now past its time: "Kur beslemesi yok"
    // under a caption, and — until this — nothing to tap, with the feed long since back.
    const fixture = await renderHolding(() => SILENT);

    fixture.componentInstance.expired.set(true);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('rate.feedDown');
    expect(input(fixture)).not.toBeNull();
    expect(textOf(fixture)).toContain('rate.basket');
    expect(textOf(fixture)).not.toMatch(/\d:\d\d/);

    renewButton(fixture)!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.renews).toBe(1);
  });

  it('keeps the typed figure through a renewal that finds the feed still silent', async () => {
    const fixture = await renderHolding(() => SILENT);

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    await renewOnto(fixture);

    // The counter asked, the feed still had nothing, and what they typed is still what the fiş
    // will be sealed at.
    expect(asked.at(-1)?.RateLockId).toBe('lock-2');
    expect(input(fixture)).not.toBeNull();
    expect(fixture.componentInstance.enteredRate()).toBe(7100);
    expect(fixture.componentInstance.rateInForce()).toBe(7100);
  });

  it('drops the typed figure when the renewal finds a rate', async () => {
    const fixture = await renderHolding((rateLockId) => (rateLockId === 'lock-1' ? SILENT : FEED));

    fixture.componentInstance.type(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    await renewOnto(fixture);

    // The new lock carries the feed's figure, and the server would ignore a declared one.
    expect(fixture.componentInstance.enteredRate()).toBeNull();
    expect(fixture.componentInstance.rateInForce()).toBe(7000);
    expect(input(fixture)).toBeNull();
    expect(textOf(fixture)).toContain(formatMoney(7000, 'en-US', 'TRY'));
  });
});
