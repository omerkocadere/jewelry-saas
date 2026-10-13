import { Component, input } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type { CounterpartyDto, CounterpartyRole } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CollectionDialog } from '../collection-dialog/collection-dialog';
import { CounterpartyFormDialog } from '../counterparty-form-dialog/counterparty-form-dialog';
import { CounterpartyCrmPanel } from './counterparty-crm-panel/counterparty-crm-panel';
import { CounterpartyDetail } from './counterparty-detail';
import { CounterpartyEntries } from './counterparty-entries/counterparty-entries';
import { CounterpartyNotes } from './counterparty-notes/counterparty-notes';
import { IdentificationRecords } from './identification-records/identification-records';

// jsdom has no `ResizeObserver`, which PrimeNG's tab list asks for as it is drawn. Nothing here is resized, so one that
// never reports is the whole of it.
vi.stubGlobal(
  'ResizeObserver',
  class {
    readonly observe = vi.fn();
    readonly unobserve = vi.fn();
    readonly disconnect = vi.fn();
  },
);

// What each tab holds is its own spec's business: here a tab is a name that says it was mounted, and the card
// around them is the real one.
@Component({ selector: 'app-counterparty-entries', template: '' })
class EntriesStub {
  readonly counterpartyId = input.required<number>();
  readonly reload = vi.fn();
}

@Component({ selector: 'app-counterparty-notes', template: '' })
class NotesStub {
  readonly counterpartyId = input.required<number>();
}

@Component({ selector: 'app-counterparty-crm-panel', template: '' })
class CrmStub {
  readonly customer = input.required<unknown>();
}

@Component({
  selector: 'app-identification-records',
  template: '<p id="recordsOf">{{ counterpartyId() }}</p>',
})
class RecordsStub {
  readonly counterpartyId = input.required<number>();
}

@Component({ selector: 'app-collection-dialog', template: '' })
class CollectionStub {
  readonly visible = input<boolean>();
  readonly kind = input<string>();
  readonly counterpartyId = input<number>();
  readonly counterpartyName = input<string>();
}

@Component({ selector: 'app-counterparty-form-dialog', template: '' })
class FormStub {
  readonly visible = input<boolean>();
  readonly kind = input<string>();
  readonly counterpartyId = input<number>();
}

const card = (role: CounterpartyRole): CounterpartyDto =>
  ({
    id: 42,
    fullName: 'Ahmet Örnek',
    type: 'Individual',
    role,
    phoneNumber: null,
    city: null,
    tags: [],
  }) as unknown as CounterpartyDto;

describe('CounterpartyDetail', () => {
  let owner: boolean;
  let impersonating: boolean;
  let role: CounterpartyRole;

  beforeEach(() => {
    owner = true;
    impersonating = false;
    role = 'Customer';
  });

  async function render() {
    TestBed.configureTestingModule({
      imports: [CounterpartyDetail],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting({
          'counterparty.tab.entries': 'Account',
          'counterparty.tab.notes': 'Conversations',
          'customer.tab.crm': 'Details',
          'customer.tab.identification': 'Identity records',
        }),
        {
          provide: SessionStore,
          useValue: {
            isTenantAdmin: () => owner,
            canSeeEarnings: () => owner,
            isImpersonating: () => impersonating,
          },
        },
        { provide: ConfirmDialogHelper, useValue: { confirmDelete: vi.fn() } },
        {
          provide: CounterpartiesService,
          useValue: {
            getCounterpartyById: () => of(card(role)),
            getCounterparty360: () =>
              of({
                balances: [],
                totalPurchases: 0,
                currency: 'TRY',
                hasBought: [],
                documentCount: 0,
                lastPurchaseAt: null,
                upcomingDates: [],
              }),
          },
        },
      ],
    });
    TestBed.overrideComponent(CounterpartyDetail, {
      remove: {
        imports: [
          CounterpartyEntries,
          CounterpartyNotes,
          CounterpartyCrmPanel,
          IdentificationRecords,
          CollectionDialog,
          CounterpartyFormDialog,
        ],
      },
      add: { imports: [EntriesStub, NotesStub, CrmStub, RecordsStub, CollectionStub, FormStub] },
    });
    await TestBed.compileComponents();
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(CounterpartyDetail);
    fixture.componentRef.setInput('id', 42);
    for (let i = 0; i < 3; i++) {
      fixture.detectChanges();
      await fixture.whenStable();
    }
    fixture.detectChanges();
    return fixture;
  }

  const tabs = (fixture: { nativeElement: HTMLElement }) =>
    [...fixture.nativeElement.querySelectorAll('[role="tab"]')].map((t) => t.textContent?.trim());

  it('gives the owner a tab of identification records on a customer card, and opens it on the card', async () => {
    const fixture = await render();

    expect(tabs(fixture)).toContain('Identity records');

    const tab = [
      ...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLElement>('[role="tab"]'),
    ].find((t) => t.textContent?.includes('Identity records'));
    tab?.click();
    for (let i = 0; i < 2; i++) {
      fixture.detectChanges();
      await fixture.whenStable();
    }
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('#recordsOf')?.textContent).toBe(
      '42',
    );
  });

  it('shows no such tab to anyone who is not the owner: the endpoint refuses them, and the screen does not offer it', async () => {
    owner = false;

    const fixture = await render();

    expect(tabs(fixture)).toEqual(['Account', 'Conversations', 'Details']);
  });

  it("shows none in a session that is the owner's account in someone else's hands: the endpoints refuse it too", async () => {
    impersonating = true;

    const fixture = await render();

    expect(tabs(fixture)).toEqual(['Account', 'Conversations', 'Details']);
  });

  it('shows none on the card of a supplier: the counter takes no identity from one', async () => {
    role = 'Wholesaler';

    const fixture = await render();

    expect(tabs(fixture)).not.toContain('Identity records');
  });
});
