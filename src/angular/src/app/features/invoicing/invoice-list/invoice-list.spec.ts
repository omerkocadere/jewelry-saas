import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import type { GetInvoicesParams, UserProfileDto } from '@core/api/models';
import { AppRoles } from '@core/constants';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { InvoiceList } from './invoice-list';

const NO_INVOICES = {
  pageNumber: 1,
  pageSize: 25,
  totalPages: 0,
  totalCount: 0,
  hasPreviousPage: false,
  hasNextPage: false,
  items: [],
};

/** The form the page edits, as the test drives it. */
interface Filters {
  kind: () => { value: { set(v: 'EArchive' | 'EInvoice' | null): void } };
}

/** The invoice list asks the server as its filters change; the kind is one of them. */
describe('InvoiceList', () => {
  let asked: GetInvoicesParams[];

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];

    TestBed.configureTestingModule({
      imports: [InvoiceList],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        {
          provide: InvoicingService,
          useValue: {
            getInvoices: (params: GetInvoicesParams) => {
              asked.push(params);
              return of(NO_INVOICES);
            },
          },
        },
      ],
    });
    TestBed.inject(SessionStore).setUser({
      id: 1,
      email: 'u@example.com',
      roles: [AppRoles.TenantAdmin],
      enabledModules: ['Core', 'Marketplace'],
    } as unknown as UserProfileDto);
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    const fixture = TestBed.createComponent(InvoiceList);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    const filters = (fixture.componentInstance as unknown as { filterForm: Filters }).filterForm;
    const settle = async () => {
      await vi.advanceTimersByTimeAsync(600);
      fixture.detectChanges();
    };
    const component = fixture.componentInstance as unknown as {
      statusOptions: () => { value: string }[];
    };
    return { filters, settle, options: component.statusOptions().map((o) => o.value) };
  }

  it('offers one "Kesildi" — sent and issued are the same to the owner — and the held orders', async () => {
    const { options } = await render();

    expect(options).toContain('Issued');
    expect(options).toContain('Deferred');
    // The server refuses `Sent`: choosing Issued already lists both.
    expect(options).not.toContain('Sent');
    expect(options.filter((status) => status === 'Issued')).toHaveLength(1);
  });

  it('reads both kinds until one is picked, then asks for that kind alone — and for both again once cleared', async () => {
    const { filters, settle } = await render();
    expect(asked).toHaveLength(1);
    expect(asked[0].Kind).toBeUndefined();

    filters.kind().value.set('EInvoice');
    await settle();
    expect(asked.slice(1)).toEqual([expect.objectContaining({ Kind: 'EInvoice' })]);

    filters.kind().value.set(null);
    await settle();
    expect(asked.slice(2)).toEqual([expect.objectContaining({ Kind: undefined })]);
  });
});
