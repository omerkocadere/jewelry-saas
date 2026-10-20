import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { form } from '@angular/forms/signals';
import type { IkasOrderDetailDto, InvoiceStateDto, InvoiceStatus } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { IkasOrderInvoice } from './ikas-order-invoice';
import type { OrderInvoiceShare, OrderInvoicing } from './order-invoicing';

function invoice(status: InvoiceStatus, over: Partial<InvoiceStateDto> = {}): InvoiceStateDto {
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
    figures: {
      scheme: 'GoldSpecialBase',
      total: 0,
      laborSharePercent: null,
      vatPercent: 20,
      vat: 0,
      lines: [],
    },
    errorCode: 'Invoicing.Invoice.UnsupportedCurrency',
    payFlexCode: null,
    errorMessage: null,
    closure: null,
    closureOpen: false,
    ...over,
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

  function render(
    status: InvoiceStatus,
    isOwner = true,
    invoicedInIkas = false,
    over: Partial<InvoiceStateDto> = {},
    partlyClosedWithoutInvoice = false,
  ) {
    // The preview's refusal of an order ikas closed in part, which has no invoice here yet.
    const ours = partlyClosedWithoutInvoice ? null : invoice(status, over);
    const invoicing = {
      isOwner: signal(isOwner),
      invoice: signal(ours),
      preview: signal(undefined),
      shareForm: TestBed.runInInjectionContext(() =>
        form(signal<OrderInvoiceShare>({ laborSharePercent: 20 })),
      ),
      shareOpen: signal(false),
      noLaborLine: signal(false),
      previewLoading: signal(false),
      previewRefusal: signal(partlyClosedWithoutInvoice ? 'Bir kısmı iptal edildi.' : null),
      canMarkPartlyClosed: signal(partlyClosedWithoutInvoice),
      issuable: signal(partlyClosedWithoutInvoice),
      canIssue: signal(false),
      issueLabel: signal('invoicing.issue.action.Simulation'),
      refreshing: signal(false),
      downloading: signal(false),
      previewingFile: signal(false),
      handlingClosure: signal(false),
      issue: vi.fn(),
      refresh: vi.fn(),
      download: vi.fn(),
      previewFile: vi.fn(),
      markInvoicedElsewhere: vi.fn(),
      undoInvoicedElsewhere: vi.fn(),
      defer: vi.fn(),
      handleClosure: vi.fn(),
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

    return { invoicing, button, text: () => el.textContent ?? '' };
  }

  it('offers the owner to say an order left without an invoice was invoiced elsewhere — and nothing to take back yet', () => {
    const { invoicing, button } = render('Unissuable');

    button('invoicing.elsewhere.button')?.click();

    expect(invoicing.markInvoicedElsewhere).toHaveBeenCalledOnce();
    expect(button('invoicing.elsewhere.undo')).toBeNull();
  });

  it('offers "elsewhere" under the refusal of an order ikas closed in part that has no invoice here yet', () => {
    const { invoicing, button, text } = render('Unissuable', true, false, {}, true);

    expect(text()).toContain('Bir kısmı iptal edildi.');
    button('invoicing.elsewhere.button')?.click();

    expect(invoicing.markInvoicedElsewhere).toHaveBeenCalledOnce();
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

  it('lets the owner hold an order left without an invoice for now', () => {
    for (const status of ['Failed', 'Unissuable'] as const) {
      const { invoicing, button } = render(status);

      button('invoicing.defer.button')?.click();

      expect(invoicing.defer).toHaveBeenCalledOnce();
    }
  });

  it('offers a held order neither the hold nor a way back — "Faturayı kes" issues it — but still "elsewhere"', () => {
    const { button } = render('Deferred');

    expect(button('invoicing.defer.button')).toBeNull();
    expect(button('invoicing.elsewhere.undo')).toBeNull();
    expect(button('invoicing.elsewhere.button')).not.toBeNull();
  });

  it('offers the hold only while an order is refused or unissuable', () => {
    for (const status of ['Issued', 'Sent', 'Pending', 'InvoicedElsewhere'] as const) {
      expect(render(status).button('invoicing.defer.button')).toBeNull();
    }
  });

  it('offers neither the hold nor "elsewhere" for an order ikas closed in full — it needs no invoice', () => {
    for (const status of ['Failed', 'Unissuable', 'Deferred'] as const) {
      for (const closure of ['Cancelled', 'Refunded'] as const) {
        const { button, text } = render(status, true, false, { closure });

        expect(button('invoicing.defer.button')).toBeNull();
        expect(button('invoicing.elsewhere.button')).toBeNull();
        expect(text()).toContain('invoicing.help.noInvoiceNeeded');
      }
    }

    // A part closed order still needs its invoice, so both stay.
    const partly = render('Failed', true, false, { closure: 'PartiallyRefunded' });
    expect(partly.button('invoicing.defer.button')).not.toBeNull();
    expect(partly.button('invoicing.elsewhere.button')).not.toBeNull();
  });

  it('warns the owner of an issued invoice whose order was closed, and lets them say it is dealt with', () => {
    const { invoicing, button, text } = render('Issued', true, false, {
      closure: 'Refunded',
      closureOpen: true,
    });

    expect(text()).toContain('invoicing.closure.warning');
    button('invoicing.closure.handle')?.click();

    expect(invoicing.handleClosure).toHaveBeenCalledOnce();
  });

  it('warns of a closure only while the server says it is open — not once it is handled', () => {
    const handled = render('Issued', true, false, { closure: 'Cancelled', closureOpen: false });
    expect(handled.text()).not.toContain('invoicing.closure.warning');
    expect(handled.button('invoicing.closure.handle')).toBeNull();
  });

  it('shows a shop assistant neither the hold, the warning nor its button', () => {
    const failed = render('Failed', false);
    expect(failed.button('invoicing.defer.button')).toBeNull();

    const closed = render('Issued', false, false, { closure: 'Refunded', closureOpen: true });
    expect(closed.text()).not.toContain('invoicing.closure.warning');
    expect(closed.button('invoicing.closure.handle')).toBeNull();
  });

  it('offers neither to anyone but the owner', () => {
    expect(render('InvoicedElsewhere', false).button('invoicing.elsewhere.undo')).toBeNull();
    expect(render('Unissuable', false).button('invoicing.elsewhere.button')).toBeNull();
  });
});
