import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { IkasOrderDetailDto, InvoiceStateDto, InvoiceStatus } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { IkasOrderInvoice } from './ikas-order-invoice';
import type { OrderInvoicing } from './order-invoicing';

function invoice(status: InvoiceStatus): InvoiceStateDto {
  return {
    id: 1,
    mode: 'Simulation',
    status,
    kind: 'EArchive',
    origin: 'Automatic',
    attempt: 1,
    invoiceNumber: null,
    viewUrl: null,
    issuedAt: null,
    figures: { scheme: 'GoldSpecialBase', total: 0, laborSharePercent: null, vatPercent: 20, vat: 0, lines: [] },
    errorCode: 'Invoicing.Invoice.UnsupportedCurrency',
    payFlexCode: null,
    errorMessage: null,
  };
}

describe('IkasOrderInvoice', () => {
  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [IkasOrderInvoice],
      providers: [providePrimeNG({}), provideTranslocoTesting()],
    });
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  });

  function render(status: InvoiceStatus, isOwner = true, invoicedInIkas = false) {
    const ours = invoice(status);
    const invoicing = {
      isOwner: signal(isOwner),
      invoice: signal(ours),
      preview: signal(undefined),
      previewLoading: signal(false),
      previewRefusal: signal(null),
      issuable: signal(false),
      canIssue: signal(false),
      refreshing: signal(false),
      downloading: signal(false),
      issue: vi.fn(),
      refresh: vi.fn(),
      download: vi.fn(),
      markInvoicedElsewhere: vi.fn(),
      undoInvoicedElsewhere: vi.fn(),
    } satisfies OrderInvoicing;

    const fixture = TestBed.createComponent(IkasOrderInvoice);
    fixture.componentRef.setInput('order', {
      id: 'o-1',
      orderNumber: '1001',
      currencyCode: 'USD',
      invoices: invoicedInIkas ? [{ id: 'ikas-1' }] : [],
      invoice: ours,
    } as unknown as IkasOrderDetailDto);
    fixture.componentRef.setInput('invoicing', invoicing);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const button = (label: string) =>
      [...el.querySelectorAll('button')].find((b) => b.textContent?.includes(label)) ?? null;

    return { invoicing, button };
  }

  it('offers the owner to say an order left without an invoice was invoiced elsewhere — and nothing to take back yet', () => {
    const { invoicing, button } = render('Unissuable');

    button('invoicing.elsewhere.button')?.click();

    expect(invoicing.markInvoicedElsewhere).toHaveBeenCalledOnce();
    expect(button('invoicing.elsewhere.undo')).toBeNull();
  });

  it('lets the owner take a mark made by mistake back', () => {
    const { invoicing, button } = render('InvoicedElsewhere');

    button('invoicing.elsewhere.undo')?.click();

    expect(invoicing.undoInvoicedElsewhere).toHaveBeenCalledOnce();
    expect(button('invoicing.elsewhere.button')).toBeNull();
  });

  it('offers no undo once ikas records an invoice on the order — it was invoiced', () => {
    expect(render('InvoicedElsewhere', true, true).button('invoicing.elsewhere.undo')).toBeNull();
  });

  it('offers neither to anyone but the owner', () => {
    expect(render('InvoicedElsewhere', false).button('invoicing.elsewhere.undo')).toBeNull();
    expect(render('Unissuable', false).button('invoicing.elsewhere.button')).toBeNull();
  });
});
