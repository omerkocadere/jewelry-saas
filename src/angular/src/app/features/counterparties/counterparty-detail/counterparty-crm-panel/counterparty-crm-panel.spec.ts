import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { CounterpartyTagsService } from '@core/api/counterparty-tags/counterparty-tags.service';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CounterpartyDto,
  SetMeasurementsCommand,
  SetSpecialDatesCommand,
} from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CounterpartyCrmPanel } from './counterparty-crm-panel';

const CARD: CounterpartyDto = {
  id: 7,
  fullName: 'Ayşe Demir',
  type: 'Individual',
  role: 'Customer',
  phoneNumber: null,
  email: null,
  nationalId: null,
  taxNumber: null,
  taxOffice: null,
  address: null,
  city: null,
  notes: null,
  marketingConsent: false,
  marketingConsentAt: null,
  creditLimit: null,
  creditLimitUnit: null,
  tags: [],
  specialDates: [{ id: 3, kind: 'Birthday', date: '2026-05-12', label: null, daysUntil: 213 }],
  measurements: [],
};

/** The card page around the panel: it reads the card again whenever the panel says it saved. */
@Component({
  imports: [CounterpartyCrmPanel],
  template: `<app-counterparty-crm-panel [customer]="card()" (changed)="reloaded()" />`,
})
class HostComponent {
  readonly card = signal(CARD);
  /** What the server answers on the next read of the card. */
  next = CARD;
  reloaded(): void {
    this.card.set(structuredClone(this.next));
  }
}

/** The panel's own seams, reached the way its template reaches them. */
interface PanelSeams {
  datesForm: FieldTree<{
    dates: { id: number | null; kind: string; date: Date | null; label: string }[];
  }>;
  measurementsForm: FieldTree<{
    rows: { measurementType: string; value: number | null; note: string }[];
  }>;
}

async function render() {
  const setSpecialDates = vi.fn<(id: number, command: SetSpecialDatesCommand) => Observable<void>>(
    () => of(undefined),
  );
  const setMeasurements = vi.fn<(id: number, command: SetMeasurementsCommand) => Observable<void>>(
    () => of(undefined),
  );

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: CounterpartiesService,
        useValue: { setSpecialDates, setMeasurements } as unknown as CounterpartiesService,
      },
      { provide: CurrentAccountsService, useValue: {} },
      {
        provide: CounterpartyTagsService,
        useValue: { getCounterpartyTags: () => of([]) } as unknown as CounterpartyTagsService,
      },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(false) } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(HostComponent);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const panel = fixture.debugElement.query(By.directive(CounterpartyCrmPanel))
    .componentInstance as unknown as PanelSeams;

  return { panel, host: fixture.componentInstance, settle, setSpecialDates, setMeasurements };
}

describe('CounterpartyCrmPanel', () => {
  it('keeps a ring size typed and not yet saved when a birthday is saved and the card reloads', async () => {
    const { panel, host, settle, setSpecialDates } = await render();

    // The ring size is typed, not saved; then a second date is added and its section saved.
    panel.measurementsForm.rows[0].value().value.set(18);
    host.next = {
      ...CARD,
      specialDates: [
        ...CARD.specialDates,
        { id: 4, kind: 'Anniversary', date: '2026-06-01', label: null, daysUntil: 233 },
      ],
    };
    panel.datesForm().value.update(({ dates }) => ({
      dates: [...dates, { id: null, kind: 'Anniversary', date: new Date(2026, 5, 1), label: '' }],
    }));
    await submit(panel.datesForm);
    await settle();

    // The day saved is the day read: a DateOnly is a day on the reader's calendar both ways.
    expect(setSpecialDates.mock.calls[0][1].dates.map((date) => date.date)).toEqual([
      '2026-05-12',
      '2026-06-01',
    ]);
    // The dates section took the server's answer; the measurements kept what was typed.
    expect(
      panel.datesForm
        .dates()
        .value()
        .map((date) => date.id),
    ).toEqual([3, 4]);
    expect(panel.measurementsForm.rows[0].value().value()).toBe(18);
  });

  it('refuses a measurement past its column under its own box, and sends nothing', async () => {
    const { panel, setMeasurements } = await render();

    panel.measurementsForm.rows[1].value().value.set(1000);
    await submit(panel.measurementsForm);

    expect(setMeasurements).not.toHaveBeenCalled();
    expect(
      panel.measurementsForm.rows[1]
        .value()
        .errors()
        .map((error) => error.kind),
    ).toEqual(['max']);
  });

  it('drops a date row left without a date from the editor as well as from the save', async () => {
    const { panel, setSpecialDates } = await render();

    panel.datesForm().value.update(({ dates }) => ({
      dates: [...dates, { id: null, kind: 'Birthday', date: null, label: 'eşi' }],
    }));
    await submit(panel.datesForm);

    expect(setSpecialDates.mock.calls[0][1].dates).toHaveLength(1);
    expect(panel.datesForm.dates().value()).toHaveLength(1);
  });
});
