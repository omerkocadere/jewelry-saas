import { Component, LOCALE_ID, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type { CounterpartyOptionDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { CounterpartyPicker } from './counterparty-picker';

const SETTLED_CUSTOMER: CounterpartyOptionDto = {
  id: 3,
  fullName: 'Mehmet Yılmaz',
  role: 'Customer',
  phoneNumber: '5523409795',
  balances: [],
};

@Component({
  imports: [CounterpartyPicker],
  template: `<app-counterparty-picker [(counterparty)]="picked" />`,
})
class HostComponent {
  readonly picked = signal<CounterpartyOptionDto | null>(null);
}

// jsdom has no `matchMedia`, which PrimeNG's overlay asks before it draws a panel — on the document's
// own window, the object the overlay reads it from.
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
});

async function render(rows: CounterpartyOptionDto[]) {
  const searchCounterparties = vi.fn(() => of(rows));

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting({ 'sale.findCustomer': 'Müşteri ara' }),
      { provide: LOCALE_ID, useValue: 'tr-TR' },
      { provide: CounterpartiesService, useValue: { searchCounterparties } },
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

  const input = () => fixture.debugElement.query(By.css('input')).nativeElement as HTMLInputElement;

  return {
    settle,
    input,
    /** What each option prints, as a reader sees it: its pieces of text in order, one space apart. */
    rows: () =>
      Array.from(document.querySelectorAll('[role="option"]')).map((o) =>
        Array.from(o.querySelectorAll('span'))
          .filter((s) => !s.querySelector('span'))
          .map((s) => (s.textContent ?? '').replace(/\s+/g, ' ').trim())
          .filter(Boolean)
          .join(' '),
      ),
  };
}

describe('CounterpartyPicker — a customer row', () => {
  it('keeps the phone number that tells two namesakes apart, and says nothing about a settled account', async () => {
    const { input, settle, rows } = await render([SETTLED_CUSTOMER]);

    input().value = 'me';
    input().dispatchEvent(new Event('input'));
    // The autocomplete waits out its debounce before it asks.
    await new Promise((resolve) => setTimeout(resolve, 350));
    await settle();

    const [row] = rows();
    expect(rows()).toHaveLength(1);
    expect(row).toContain('Mehmet Yılmaz');
    // However the number is formatted, it is there.
    expect(row.replace(/\s/g, '')).toContain('5523409795');
    // Asked by key: the testing translations map no sentence for either, so an untranslated key is
    // what the row would print if it said anything about the balance.
    expect(row).not.toContain('counterparty.settled');
    expect(row).not.toContain('counterparty.balanceState.Settled');
  });
});
