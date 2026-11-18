import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type { IkasOrderDetailDto, InvoiceStatus } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, FileDownloadHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom, of, Subject, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { injectOrderInvoicing, orderIssueLabel } from './order-invoicing';

/** Keys as they are, a parameter written after its key — enough to see which words, and what they name. */
const t = (key: string, params?: Record<string, unknown>) =>
  params ? `${key}${JSON.stringify(params)}` : key;

/**
 * The words of the drawer's issue button, and of the confirm that holds an order: the button tries again only
 * for an invoice that went wrong; a held one is issued as any order is, and the hold says so in the button's
 * own words.
 */
describe('order invoicing', () => {
  it.each<[InvoiceStatus | null, string]>([
    ['Failed', 'invoicing.retryIssue'],
    ['Unissuable', 'invoicing.retryIssue'],
    ['Deferred', 'invoicing.issue.action.PayFlexLive'],
    [null, 'invoicing.issue.action.PayFlexLive'],
  ])("names a %s order's button %s", (status, label) => {
    expect(orderIssueLabel(status, 'PayFlexLive', t)).toBe(label);
  });

  describe('holding an order', () => {
    const confirmAction = vi.fn();

    beforeEach(async () => {
      confirmAction.mockClear();
      TestBed.configureTestingModule({
        providers: [
          provideTranslocoTesting({
            'invoicing.defer.message': 'Issue it any time with "{{button}}".',
            'invoicing.issue.action.PayFlexTest': 'Issue test invoice',
          }),
          {
            provide: MarketplaceIkasService,
            useValue: {
              previewIkasOrderInvoice: () =>
                of({ mode: 'PayFlexTest', figures: { laborSharePercent: 20 } }),
            },
          },
          { provide: ConfirmDialogHelper, useValue: { confirmAction } },
          { provide: FileDownloadHelper, useValue: {} },
          { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
        ],
      });
      await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
    });

    it("tells the owner the held order is issued with the button's own words", async () => {
      const order = signal({
        id: 'o-1',
        orderNumber: '1045',
        invoices: [],
        invoice: { status: 'Failed', mode: 'PayFlexTest' },
      } as unknown as IkasOrderDetailDto);
      const invoicing = TestBed.runInInjectionContext(() => injectOrderInvoicing(order, vi.fn()));
      TestBed.tick();
      await Promise.resolve();

      invoicing.defer();

      expect(confirmAction).toHaveBeenCalledOnce();
      expect(confirmAction.mock.calls[0][1].message).toBe(
        'Issue it any time with "Issue test invoice".',
      );
    });

    // One message, the card's: a preview asked for an order ikas closed would only be refused again beneath it.
    it.each<[string, Record<string, unknown>, boolean]>([
      ['refused', { status: 'Failed', closure: null }, true],
      ['held', { status: 'Deferred', closure: null }, true],
      ['closed in full', { status: 'Unissuable', closure: 'Cancelled' }, false],
      ['closed in part', { status: 'Failed', closure: 'PartiallyRefunded' }, false],
    ])('offers a %s order an invoice from here: %s', (_, ours, issuable) => {
      const order = signal({
        id: 'o-1',
        orderNumber: '1045',
        invoices: [],
        invoice: { mode: 'PayFlexTest', ...ours },
      } as unknown as IkasOrderDetailDto);
      const invoicing = TestBed.runInInjectionContext(() => injectOrderInvoicing(order, vi.fn()));

      expect(invoicing.issuable()).toBe(issuable);
    });
  });

  describe('an order ikas closed in part, with no invoice here yet', () => {
    const confirmAction = vi.fn();

    beforeEach(async () => {
      TestBed.configureTestingModule({
        providers: [
          provideTranslocoTesting(),
          {
            provide: MarketplaceIkasService,
            useValue: {
              previewIkasOrderInvoice: () =>
                throwError(
                  () =>
                    new HttpErrorResponse({
                      status: 409,
                      error: {
                        code: 'Invoicing.Order.PartlyClosed',
                        detail: 'Bir kısmı iptal edildi.',
                      },
                    }),
                ),
            },
          },
          { provide: ConfirmDialogHelper, useValue: { confirmAction } },
          { provide: FileDownloadHelper, useValue: {} },
          { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
        ],
      });
      await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
    });

    // Its refusal tells the owner to press "Başka yerde kestim": the server records the order before marking it.
    it('may be marked invoiced elsewhere, as its refusal says', async () => {
      const order = signal({
        id: 'o-1',
        orderNumber: '1045',
        invoices: [],
        invoice: null,
      } as unknown as IkasOrderDetailDto);
      const invoicing = TestBed.runInInjectionContext(() => injectOrderInvoicing(order, vi.fn()));
      TestBed.tick();
      await Promise.resolve();

      expect(invoicing.previewRefusal()).toBe('Bir kısmı iptal edildi.');
      expect(invoicing.canMarkPartlyClosed()).toBe(true);
      invoicing.markInvoicedElsewhere();
      expect(confirmAction).toHaveBeenCalledOnce();
    });
  });

  describe('the workmanship share the owner gives the invoice', () => {
    const confirmAction = vi.fn();
    const preview = vi.fn();
    const issue = vi.fn(() => of({}));

    /** The preview the server would answer at a share: a plain sale with no share at 0, gold exempt otherwise. */
    const previewAt = (share: number) => ({
      mode: 'Simulation',
      isPaid: true,
      mayTakeEInvoice: false,
      figures:
        share === 0
          ? { scheme: 'Standard', total: 1000, laborSharePercent: null, lines: [] }
          : { scheme: 'GoldExempt', total: 1000, laborSharePercent: share, lines: [] },
    });

    beforeEach(async () => {
      confirmAction.mockReset();
      preview.mockReset();
      preview.mockImplementation((_id: string, params?: { laborSharePercent?: number }) =>
        of(previewAt(params?.laborSharePercent ?? 20)),
      );
      issue.mockClear();
      TestBed.configureTestingModule({
        providers: [
          provideTranslocoTesting(),
          {
            provide: MarketplaceIkasService,
            useValue: { previewIkasOrderInvoice: preview, issueIkasOrderInvoice: issue },
          },
          { provide: ConfirmDialogHelper, useValue: { confirmAction } },
          { provide: FileDownloadHelper, useValue: {} },
          { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
        ],
      });
      await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
    });

    const unissued = {
      id: 'o-1',
      orderNumber: '1045',
      invoices: [],
      invoice: null,
    } as unknown as IkasOrderDetailDto;

    async function open(order = signal(unissued)) {
      const invoicing = TestBed.runInInjectionContext(() => injectOrderInvoicing(order, vi.fn()));
      await settle();
      return invoicing;
    }

    /** Past the debounce, and the answers in. */
    async function settle() {
      TestBed.tick();
      await new Promise((resolve) => setTimeout(resolve, 450));
      TestBed.tick();
      await Promise.resolve();
      TestBed.tick();
    }

    function issueSent(invoicing: ReturnType<typeof injectOrderInvoicing>) {
      invoicing.issue();
      confirmAction.mock.calls[0][0]();
      return issue.mock.calls[0] as unknown[];
    }

    it("starts from the tenant's own share and asks nothing more for it", async () => {
      const invoicing = await open();

      expect(invoicing.shareForm.laborSharePercent().value()).toBe(20);
      expect(preview).toHaveBeenCalledOnce();
      expect(invoicing.canIssue()).toBe(true);
    });

    it('figures the invoice again at 0, says there is no workmanship line, and issues at 0', async () => {
      const invoicing = await open();

      invoicing.shareForm.laborSharePercent().value.set(0);
      expect(invoicing.canIssue()).toBe(false); // the figures on screen are still 20 %'s
      await settle();

      expect(preview).toHaveBeenLastCalledWith('o-1', { laborSharePercent: 0 }, expect.anything());
      expect(invoicing.preview()?.figures.scheme).toBe('Standard');
      expect(invoicing.noLaborLine()).toBe(true);
      expect(invoicing.canIssue()).toBe(true);
      expect(issueSent(invoicing)[1]).toEqual({
        orderId: 'o-1',
        mode: 'Simulation',
        laborSharePercent: 0,
      });
    });

    it('refuses a share over the ceiling in the box, asking the server nothing', async () => {
      const invoicing = await open();

      invoicing.shareForm.laborSharePercent().value.set(55);
      await settle();

      expect(preview).toHaveBeenCalledOnce();
      expect(invoicing.previewRefusal()).not.toBeNull();
      expect(invoicing.canIssue()).toBe(false);
      expect(invoicing.noLaborLine()).toBe(false);
    });

    // PayFlex refused the issue: the order is read again, its preview asked again — and "try again" goes at the share
    // the owner typed, not the tenant's.
    it('keeps the typed share when the order is read again', async () => {
      const order = signal(unissued);
      const invoicing = await open(order);
      invoicing.shareForm.laborSharePercent().value.set(45);
      await settle();

      // Answered later, as over the wire: in between the preview is not in, and the footer's button reads the box.
      const reread = new Subject<ReturnType<typeof previewAt>>();
      preview.mockReturnValueOnce(reread);
      order.set({
        ...unissued,
        invoice: { status: 'Failed', mode: 'Simulation' },
      } as IkasOrderDetailDto);
      TestBed.tick();
      expect(invoicing.canIssue()).toBe(false);
      reread.next(previewAt(20));
      reread.complete();
      await settle();

      expect(invoicing.shareForm.laborSharePercent().value()).toBe(45);
      expect(issueSent(invoicing)[1]).toEqual({
        orderId: 'o-1',
        mode: 'Simulation',
        laborSharePercent: 45,
      });
    });
  });

  // The PDF the issue would cut: asked at the share on screen, and saved under the order's number.
  describe('the invoice previewed as a PDF', () => {
    const previewFile = vi.fn(() => of(new Blob(['%PDF-1.7'])));
    const saveAs = vi.fn();

    beforeEach(async () => {
      previewFile.mockClear();
      saveAs.mockClear();
      TestBed.configureTestingModule({
        providers: [
          provideTranslocoTesting(),
          {
            provide: MarketplaceIkasService,
            useValue: {
              previewIkasOrderInvoice: () =>
                of({ mode: 'PayFlexTest', figures: { laborSharePercent: 20 } }),
              previewIkasOrderInvoiceFile: previewFile,
            },
          },
          { provide: ConfirmDialogHelper, useValue: {} },
          { provide: FileDownloadHelper, useValue: { saveAs } },
          { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
        ],
      });
      await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
    });

    it('asks at the share in the box and saves the PDF under the order number', async () => {
      const order = signal({
        id: 'o-1',
        orderNumber: '1045',
        invoices: [],
        invoice: null,
      } as unknown as IkasOrderDetailDto);
      const invoicing = TestBed.runInInjectionContext(() => injectOrderInvoicing(order, vi.fn()));
      TestBed.tick();
      await Promise.resolve();

      invoicing.shareForm.laborSharePercent().value.set(0);
      await invoicing.previewFile();

      expect(previewFile).toHaveBeenCalledExactlyOnceWith('o-1', { laborSharePercent: 0 });
      expect(saveAs).toHaveBeenCalledExactlyOnceWith(expect.any(Blob), 'onizleme-1045.pdf');
      expect(invoicing.previewingFile()).toBe(false);
    });
  });
});
