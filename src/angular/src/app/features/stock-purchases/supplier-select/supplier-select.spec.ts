import { Component, LOCALE_ID, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type {
  CounterpartyListItemDto,
  CounterpartyOptionDto,
  GetCounterpartiesParams,
  PaginatedListOfCounterpartyListItemDto,
} from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state/navigation.store';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { Select } from 'primeng/select';
import { firstValueFrom, of, Subject } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { SupplierSelect } from './supplier-select';

const supplier = (
  id: number,
  fullName: string,
  over: Partial<CounterpartyListItemDto> = {},
): CounterpartyListItemDto =>
  ({
    id,
    fullName,
    role: 'Wholesaler',
    phoneNumber: '5320000000',
    balances: [],
    tags: [],
    city: null,
    marketingConsent: false,
    lastMovementAt: null,
    ...over,
  }) as CounterpartyListItemDto;

const SETTLED = supplier(1, 'Salih Atölye', { role: 'Workshop', phoneNumber: '5327362997' });
const OWED = supplier(2, 'Veysel Toptan', { balances: [{ unit: 'USD', balance: -300 }] });

/** One page of the server's list, narrowed by the search term and cut the way it cuts them. */
const pageOf = (
  everyone: CounterpartyListItemDto[],
  { PageNumber = 1, PageSize = 10, SearchTerm }: GetCounterpartiesParams,
): PaginatedListOfCounterpartyListItemDto => {
  const all = everyone.filter(
    (c) => !SearchTerm || c.fullName.toLowerCase().includes(SearchTerm.toLowerCase()),
  );
  const size = Math.min(PageSize, 50);
  const totalPages = Math.max(1, Math.ceil(all.length / size));

  return {
    pageNumber: PageNumber,
    pageSize: size,
    totalPages,
    totalCount: all.length,
    hasPreviousPage: PageNumber > 1,
    hasNextPage: PageNumber < totalPages,
    items: all.slice((PageNumber - 1) * size, PageNumber * size),
  };
};

/** Longer than the pause the box waits after the last key. */
const AFTER_TYPING = () => new Promise<void>((done) => setTimeout(done, 320));

@Component({
  imports: [SupplierSelect],
  template: `<app-supplier-select [(counterparty)]="picked" />`,
})
class HostComponent {
  readonly picked = signal<CounterpartyOptionDto | null>(null);
}

// jsdom has no `matchMedia`, which PrimeNG's overlay asks before it draws a panel — on the document's
// own window, the object the overlay reads it from. Nor `scrollIntoView`, which the select calls on
// the picked row as its panel opens: without it the select throws there, one line short of saying
// the panel is shown, and that report is what has the list read.
beforeAll(() => {
  Object.defineProperty(document.defaultView, 'matchMedia', {
    configurable: true,
    writable: true,
    value: (query: string): Partial<MediaQueryList> => ({
      matches: false,
      media: query,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    }),
  });
  Element.prototype.scrollIntoView ??= () => undefined;
});

async function render(all: CounterpartyListItemDto[]) {
  const getCounterparties = vi.fn((params: GetCounterpartiesParams) => of(pageOf(all, params)));

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      // As the app configures it (`app.config.ts`): every overlay is drawn on the body, so the panel
      // is outside the component here as it is on the real screen.
      providePrimeNG({ overlayAppendTo: 'body' }),
      provideTranslocoTesting({
        'common.loading': 'Yükleniyor...',
        'counterparty.findSupplier': 'Toptancı ya da atölye ara',
        'counterparty.noSupplierMatch': 'Eşleşen yok',
        'counterparty.settled': 'Bakiye yok',
        'currentAccount.counterpartyOwes': 'Bize borçlu',
        'currentAccount.tenantOwes': 'Biz borçluyuz',
        'sale.openBalance': 'Açık bakiye',
      }),
      { provide: LOCALE_ID, useValue: 'tr-TR' },
      { provide: CounterpartiesService, useValue: { getCounterparties } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
    ],
  }).compileComponents();

  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(HostComponent);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const select = () => fixture.debugElement.query(By.directive(Select)).componentInstance as Select;

  /**
   * A tap on the box, up to the select reporting its panel shown — and no further, so a read that
   * report starts is still on its way. The report comes from the overlay's enter motion, two frames
   * after the panel is drawn; waiting for the select's own keeps a second, made-up one from landing
   * on top of it.
   */
  const tap = async (): Promise<void> => {
    const shown = new Promise<void>((done) => {
      const listening = select().onShow.subscribe(() => {
        listening.unsubscribe();
        done();
      });
    });

    (fixture.debugElement.query(By.css('.p-select')).nativeElement as HTMLElement).click();
    await settle();
    await shown;
  };

  /** Opens the panel the way a tap on the box does, and waits for the list that tap has read. */
  const open = async (): Promise<void> => {
    await tap();
    await settle();
  };

  const names = () =>
    Array.from(document.querySelectorAll('[role="option"]')).map((o) =>
      (o.querySelector('span')?.textContent ?? '').trim(),
    );

  return {
    host: fixture.componentInstance,
    select,
    getCounterparties,
    /** One pass of change detection, without waiting for a read still on its way. */
    detect: () => fixture.detectChanges(),
    settle,
    tap,
    open,
    names,
    /** What each option prints, as a reader sees it: its pieces of text in order, one space apart. */
    rows: () =>
      Array.from(document.querySelectorAll('[role="option"]')).map((o) =>
        Array.from(o.querySelectorAll('span'))
          .filter((s) => !s.querySelector('span'))
          .map((s) => (s.textContent ?? '').replace(/\s+/g, ' ').trim())
          .filter(Boolean)
          .join(' '),
      ),
    text: () => fixture.nativeElement.textContent as string,
  };
}

// A longer timeout than the default five seconds: these cases wait in real time — the box's typing
// pause and the overlay's two frames before it says the panel is shown — and a machine busy with
// other work stretches both. Measured at ~0.8 s for the slowest case alone, ~7.8 s in a loaded run.
describe('SupplierSelect', { timeout: 15_000 }, () => {
  it('never loads the whole book — one read of the first fifty, however many suppliers there are', async () => {
    const many = Array.from({ length: 10_000 }, (_, i) => supplier(100 + i, `Toptancı ${i + 1}`));
    const { getCounterparties, open, names } = await render(many);

    await open();

    expect(getCounterparties.mock.calls.map(([params]) => params)).toEqual([
      { SuppliersOnly: true, SearchTerm: undefined, PageSize: 50 },
    ]);
    expect(names()).toHaveLength(50);
  });

  it('asks the server for what is typed, after a pause, and shows its answer', async () => {
    const many = [
      ...Array.from({ length: 60 }, (_, i) => supplier(100 + i, `Toptancı ${i + 1}`)),
      supplier(999, 'Zeynep Kuyumculuk'),
    ];
    const { getCounterparties, open, detect, settle, rows } = await render(many);

    await open();
    expect(rows().join(' ')).not.toContain('Zeynep Kuyumculuk');

    const filter = document.querySelector('input.p-select-filter') as HTMLInputElement;
    // Each key in a turn of its own, as on a real screen: the pause is counted from the last one.
    for (const typed of ['z', 'ze', 'zey']) {
      filter.value = typed;
      filter.dispatchEvent(new Event('input'));
      detect();
    }
    await AFTER_TYPING();
    await settle();

    // Three keys, one question: the first two were still being typed over.
    const asked = getCounterparties.mock.calls.map(([params]) => params.SearchTerm);
    expect(asked.filter(Boolean)).toEqual(['zey']);
    expect(rows()).toEqual(['Zeynep Kuyumculuk Bakiye yok']);
  });

  it('keeps the picked supplier in the box while a search shows others', async () => {
    const { getCounterparties, host, detect, settle, open, rows, text } = await render([
      SETTLED,
      OWED,
    ]);

    host.picked.set({ ...OWED });
    await settle();
    await open();
    const filter = document.querySelector('input.p-select-filter') as HTMLInputElement;
    filter.value = 'salih';
    filter.dispatchEvent(new Event('input'));
    detect();
    await AFTER_TYPING();
    await settle();

    // The search was answered, and its answer does not hold the picked card: the list is that answer
    // and nothing else, while the box still names the pick.
    expect(getCounterparties.mock.calls.at(-1)?.[0].SearchTerm).toBe('salih');
    expect(rows()).toEqual(['Salih Atölye Bakiye yok']);
    expect(text()).toContain('Veysel Toptan');
  });

  it('opens nothing by itself, and asks for nothing — the list waits for a tap', async () => {
    const { getCounterparties, names } = await render([SETTLED, OWED]);

    expect(names()).toEqual([]);
    // Two of these are built with the purchases page; neither reads a list nobody has opened.
    expect(getCounterparties).not.toHaveBeenCalled();
  });

  it('says the list is on its way while the first opening reads it, never that nothing matches', async () => {
    const { getCounterparties, tap, detect, settle, rows } = await render([SETTLED, OWED]);
    const answer = new Subject<PaginatedListOfCounterpartyListItemDto>();
    getCounterparties.mockReturnValueOnce(answer);

    await tap();
    // Twice: the first pass sends the read, the second draws what the panel says meanwhile.
    detect();
    detect();

    const emptyPanel = () => document.querySelector('.p-select-empty-message')?.textContent?.trim();
    expect(emptyPanel()).toBe('Yükleniyor...');

    answer.next(pageOf([SETTLED, OWED], { PageSize: 50 }));
    answer.complete();
    await settle();

    expect(rows()[0]).toBe('Salih Atölye Bakiye yok');
  });

  it('reads the list again each time the panel is shown, so a balance a purchase just moved is not stale', async () => {
    const all = [SETTLED, OWED];
    const { getCounterparties, open, select, settle, rows } = await render(all);

    await open();
    expect(rows()[0]).toBe('Salih Atölye Bakiye yok');
    expect(getCounterparties).toHaveBeenCalledTimes(1);

    // A purchase from Salih is recorded; the next time the select reports its panel shown ...
    all[0] = { ...SETTLED, balances: [{ unit: 'USD', balance: -500 }] };
    select().onShow.emit({} as never);
    await settle();

    // ... the list is read again, and the row says what it says now.
    expect(getCounterparties).toHaveBeenCalledTimes(2);
    expect(rows()[0]).toMatch(/500/);
    expect(rows()[0]).not.toContain('Bakiye yok');
  });

  it('states where the account stands instead of a phone number, settled included', async () => {
    const { open, rows } = await render([SETTLED, OWED]);

    await open();

    const [settled, owed] = rows();
    expect(settled).toBe('Salih Atölye Bakiye yok');
    // An open balance is its own statement of standing; it is not followed by "settled".
    expect(owed).toContain('Veysel Toptan');
    expect(owed).toMatch(/300/);
    expect(owed).not.toContain('Bakiye yok');
    // Neither row carries the number.
    expect(rows().join(' ')).not.toMatch(/532|736|235/);
  });

  it('hands the picked card to its parent and keeps the standing under the box', async () => {
    const { host, open, settle, text } = await render([SETTLED, OWED]);

    await open();
    (document.querySelectorAll('[role="option"]')[1] as HTMLElement).click();
    await settle();

    expect(host.picked()).toEqual(
      expect.objectContaining({ id: 2, fullName: 'Veysel Toptan', role: 'Wholesaler' }),
    );
    expect(text()).toContain('Açık bakiye');
    expect(text()).toMatch(/300/);
  });

  it('clears to nothing, and the standing goes with the card', async () => {
    const { host, settle, text } = await render([SETTLED, OWED]);

    host.picked.set({ ...OWED });
    await settle();
    expect(text()).toContain('Açık bakiye');

    // The clear cross is an SVG, which has no `click()`.
    document
      .querySelector('.p-select-clear-icon')!
      .dispatchEvent(new MouseEvent('click', { bubbles: true }));
    await settle();

    expect(host.picked()).toBeNull();
    expect(text()).not.toContain('Açık bakiye');
  });
});
