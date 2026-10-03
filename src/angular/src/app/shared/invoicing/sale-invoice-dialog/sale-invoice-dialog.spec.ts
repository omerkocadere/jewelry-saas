import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import type {
  InvoiceStateDto,
  IssueSaleInvoiceCommand,
  PreviewSaleInvoiceParams,
  SaleInvoiceBadgeDto,
  SaleInvoicePreviewDto,
} from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { SaleInvoiceDialog } from './sale-invoice-dialog';
import { SaleInvoicePanel } from './sale-invoice-panel';
import type { SaleInvoiceChange, SaleInvoiceTarget } from './sale-invoice-target';

@Component({
  imports: [SaleInvoiceDialog],
  template: `
    <app-sale-invoice-dialog [(visible)]="open" [fis]="fis()" (changed)="changes.push($event)" />
  `,
})
class HostComponent {
  readonly open = signal(false);
  readonly fis = signal<SaleInvoiceTarget | null>(null);
  readonly changes: SaleInvoiceChange[] = [];
}

const NOT_INVOICED: SaleInvoiceBadgeDto = {
  status: null,
  mode: 'Simulation',
  invoiceNumber: null,
  canIssue: true,
};

/** A 10.000 TL gold fiş at the shop's own 20% share and 20% VAT. */
const figuresAt = (laborSharePercent: number, vatPercent: number) => ({
  scheme: 'GoldSpecialBase' as const,
  total: 10_000,
  laborSharePercent,
  laborGross: 100 * laborSharePercent,
  vatPercent,
  vat: 333.33,
  lines: [],
});

const preview = (moved: PreviewSaleInvoiceParams = {}): SaleInvoicePreviewDto => {
  const laborSharePercent = moved.laborSharePercent ?? 20;
  const vatPercent = moved.vatPercent ?? 20;
  return {
    mode: 'Simulation',
    scheme: 'GoldSpecialBase',
    buyerName: 'Mehmet Demir',
    buyerIsCompany: false,
    buyerIdentified: true,
    laborSharePercent,
    vatPercent,
    defaultLaborSharePercent: 20,
    defaultVatPercent: 20,
    allowedVatPercents: [1, 10, 20],
    figures: figuresAt(laborSharePercent, vatPercent),
  };
};

const invoice = (over: Partial<InvoiceStateDto> = {}): InvoiceStateDto => ({
  id: 1,
  mode: 'Simulation',
  status: 'Issued',
  kind: 'EArchive',
  origin: 'Manual',
  attempt: 1,
  invoiceNumber: 'DEMO-2026-000001',
  viewUrl: null,
  issuedAt: '2026-10-03T10:00:00Z',
  figures: figuresAt(20, 20),
  errorCode: null,
  errorMessage: null,
  ...over,
});

/** The server's refusal as the client receives it: a problem body with the error's code. */
const refusal = (status: number, code: string) =>
  throwError(() => new HttpErrorResponse({ status, error: { code, detail: code } }));

/** The panel's own seams, reached the way its template and the dialog's footer reach them. */
interface PanelSeams {
  terms: { set(terms: { laborSharePercent: number | null; vatPercent: number | null }): void };
  figures(): { laborSharePercent: number | null; vatPercent: number } | null;
  invoice(): InvoiceStateDto | null;
  issuable(): boolean;
  canIssue(): boolean;
  issueLabel(): string | null;
  issue(): Promise<void>;
}

describe('SaleInvoiceDialog', () => {
  let previews: PreviewSaleInvoiceParams[];
  let issued: IssueSaleInvoiceCommand[];
  let reads: number;
  let previewAnswer: (moved?: PreviewSaleInvoiceParams) => Observable<SaleInvoicePreviewDto>;
  let issueAnswer: () => Observable<InvoiceStateDto>;
  let readAnswer: () => Observable<InvoiceStateDto>;
  let toast: { success: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    vi.useFakeTimers();
    previews = [];
    issued = [];
    reads = 0;
    previewAnswer = (moved) => of(preview(moved));
    issueAnswer = () => of(invoice());
    readAnswer = () => of(invoice());
    toast = { success: vi.fn() };

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        { provide: ToastHelper, useValue: toast },
        { provide: FileDownloadHelper, useValue: { saveAs: vi.fn() } },
        {
          provide: SalesService,
          useValue: {
            previewSaleInvoice: (_: number, moved?: PreviewSaleInvoiceParams) => {
              previews.push(moved ?? {});
              return previewAnswer(moved);
            },
            issueSaleInvoice: (_: number, command: IssueSaleInvoiceCommand) => {
              issued.push(command);
              return issueAnswer();
            },
            getSaleInvoice: () => {
              reads++;
              return readAnswer();
            },
          } as unknown as SalesService,
        },
      ],
    });
  });

  afterEach(() => vi.useRealTimers());

  async function open(badge: SaleInvoiceBadgeDto = NOT_INVOICED) {
    const fixture = TestBed.createComponent(HostComponent);
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    const reopen = async (as: SaleInvoiceBadgeDto) => {
      fixture.componentInstance.fis.set({ id: 7, documentNo: '2026-00007', badge: as });
      fixture.componentInstance.open.set(true);
      fixture.detectChanges();
      await flush();
    };
    await reopen(badge);

    return {
      fixture,
      host: fixture.componentInstance,
      flush,
      reopen,
      panel: () => panelOf(fixture),
    };
  }

  const panelOf = (fixture: ComponentFixture<HostComponent>) =>
    fixture.debugElement.query(By.directive(SaleInvoicePanel))
      .componentInstance as unknown as PanelSeams;

  it('previews a fiş that has no invoice at the shop’s own share and rate, once', async () => {
    const { panel, flush } = await open();
    // Past the debounce: seeding the boxes with what the preview brought asks for nothing new.
    await flush(1_000);

    expect(reads).toBe(0);
    expect(previews).toEqual([{}]);
    expect(panel().figures()).toMatchObject({ laborSharePercent: 20, vatPercent: 20 });
    expect(panel().canIssue()).toBe(true);
    expect(panel().issueLabel()).toBe('invoicing.issue.action.Simulation');
  });

  it('figures the invoice again at a share just typed — and offers nothing until it has', async () => {
    const { panel, flush } = await open();

    panel().terms.set({ laborSharePercent: 35, vatPercent: 20 });
    await flush();
    // Still the figures of the share before: what is on screen is not what the boxes give.
    expect(panel().canIssue()).toBe(false);

    await flush(1_000);
    // Only what was moved off the shop's own travels.
    expect(previews).toEqual([{}, { laborSharePercent: 35, vatPercent: undefined }]);
    expect(panel().figures()?.laborSharePercent).toBe(35);
    expect(panel().canIssue()).toBe(true);
  });

  it('asks nothing new for a figure typed back to the shop’s own', async () => {
    const { panel, flush } = await open();

    panel().terms.set({ laborSharePercent: 20, vatPercent: 10 });
    await flush(1_000);
    panel().terms.set({ laborSharePercent: 20, vatPercent: 20 });
    await flush(1_000);

    expect(previews).toEqual([{}, { laborSharePercent: undefined, vatPercent: 10 }]);
    expect(panel().figures()?.vatPercent).toBe(20);
  });

  it('issues at what is on screen in the mode it named, and tells the screen behind', async () => {
    const { host, panel, flush } = await open();
    panel().terms.set({ laborSharePercent: 35, vatPercent: 10 });
    await flush(1_000);

    await panel().issue();
    await flush();

    expect(issued).toEqual([{ id: 7, mode: 'Simulation', laborSharePercent: 35, vatPercent: 10 }]);
    expect(host.changes).toEqual([
      {
        saleId: 7,
        badge: {
          status: 'Issued',
          mode: 'Simulation',
          invoiceNumber: 'DEMO-2026-000001',
          canIssue: false,
        },
      },
    ]);
    expect(toast.success).toHaveBeenCalledOnce();
    // The invoice is now what the dialog shows, and there is no second one to issue.
    expect(panel().invoice()?.invoiceNumber).toBe('DEMO-2026-000001');
    expect(panel().issuable()).toBe(false);
    expect(panel().issueLabel()).toBeNull();
  });

  it('reads the invoice of a fiş that has one, and previews nothing', async () => {
    const { host, panel, flush } = await open({
      status: 'Issued',
      mode: 'Simulation',
      invoiceNumber: 'DEMO-2026-000001',
      canIssue: false,
    });
    await flush(1_000);

    expect(reads).toBe(1);
    expect(previews).toEqual([]);
    expect(panel().invoice()?.status).toBe('Issued');
    expect(panel().issueLabel()).toBeNull();
    // What it read is what the screen behind already shows: there is nothing to tell it.
    expect(host.changes).toEqual([]);
  });

  it('tells the screen behind where the invoice has moved since its chip was drawn', async () => {
    // Sent when the list was read; delivered since, by the automatic run.
    readAnswer = () => of(invoice({ mode: 'PayFlexTest', invoiceNumber: 'KGA2026000000007' }));
    const { host, flush } = await open({
      status: 'Sent',
      mode: 'PayFlexTest',
      invoiceNumber: null,
      canIssue: false,
    });
    await flush();

    expect(host.changes).toEqual([
      {
        saleId: 7,
        badge: {
          status: 'Issued',
          mode: 'PayFlexTest',
          invoiceNumber: 'KGA2026000000007',
          canIssue: false,
        },
      },
    ]);
  });

  it('offers the invoice where the one its chip named is no longer the fiş’s — the shop changed mode', async () => {
    readAnswer = () => refusal(404, 'Invoicing.Invoice.NotFound');
    const { fixture, panel, flush } = await open({
      status: 'Issued',
      mode: 'Simulation',
      invoiceNumber: 'DEMO-2026-000001',
      canIssue: false,
    });
    await flush(1_000);

    // "None" is an answer, not a fault: no retry panel, and the fiş is offered the invoice it would get.
    expect(fixture.debugElement.query(By.css('app-load-error'))).toBeNull();
    expect(panel().invoice()).toBeNull();
    expect(previews).toEqual([{}]);
    expect(panel().canIssue()).toBe(true);
  });

  it('still shows a read that failed for a reason of its own, with its retry', async () => {
    readAnswer = () => refusal(500, 'Server.Error');
    const { fixture, panel, flush } = await open({
      status: 'Issued',
      mode: 'Simulation',
      invoiceNumber: 'DEMO-2026-000001',
      canIssue: false,
    });
    await flush(1_000);

    expect(fixture.debugElement.query(By.css('app-load-error'))).not.toBeNull();
    expect(previews).toEqual([]);
    expect(panel().issuable()).toBe(false);
  });

  it.each(['Invoicing.Invoice.AlreadyIssued', 'Invoicing.Invoice.InProgress'])(
    'reads the invoice where the preview says the fiş has one its chip had not heard of (%s)',
    async (code) => {
      previewAnswer = () => refusal(409, code);
      readAnswer = () => of(invoice({ mode: 'PayFlexLive', invoiceNumber: 'KGA2026000000001' }));
      const { host, panel, flush } = await open();
      await flush(1_000);

      expect(previews).toEqual([{}]);
      expect(reads).toBe(1);
      expect(panel().invoice()?.invoiceNumber).toBe('KGA2026000000001');
      expect(panel().issuable()).toBe(false);
      expect(panel().issueLabel()).toBeNull();
      expect(host.changes.at(-1)?.badge).toMatchObject({
        status: 'Issued',
        mode: 'PayFlexLive',
        invoiceNumber: 'KGA2026000000001',
      });
    },
  );

  it('reads a refused invoice again where the preview says it has been issued since', async () => {
    let answers = [invoice({ status: 'Failed', invoiceNumber: null }), invoice()];
    readAnswer = () => of(answers.shift() ?? invoice());
    previewAnswer = () => refusal(409, 'Invoicing.Invoice.AlreadyIssued');
    const { panel, flush } = await open({
      status: 'Failed',
      mode: 'Simulation',
      invoiceNumber: null,
      canIssue: true,
    });
    await flush(1_000);

    expect(reads).toBe(2);
    expect(panel().invoice()?.status).toBe('Issued');
    expect(panel().issuable()).toBe(false);
    answers = [];
  });

  it('shows what PayFlex refused, and offers to try it again', async () => {
    issueAnswer = () => throwError(() => new Error('refused'));
    readAnswer = () =>
      of(invoice({ status: 'Failed', invoiceNumber: null, errorMessage: 'Alıcı hatalı' }));
    const { host, panel, flush } = await open();

    await panel().issue();
    await flush();

    expect(reads).toBe(1);
    expect(panel().invoice()?.status).toBe('Failed');
    expect(host.changes.at(-1)?.badge).toMatchObject({ status: 'Failed', canIssue: true });
    expect(toast.success).not.toHaveBeenCalled();
    expect(panel().issueLabel()).toBe('invoicing.retryIssue');
  });

  it('previews again where a refused issue left no invoice behind — the mode moved, say', async () => {
    issueAnswer = () => throwError(() => new Error('mode changed'));
    readAnswer = () => throwError(() => new Error('not invoiced'));
    const { host, panel, flush } = await open();

    await panel().issue();
    await flush();

    expect(previews).toEqual([{}, {}]);
    expect(panel().invoice()).toBeNull();
    expect(host.changes).toEqual([]);
  });

  it('starts every opening afresh: what was typed the last time is not carried over', async () => {
    const { host, panel, flush, reopen } = await open();
    panel().terms.set({ laborSharePercent: 35, vatPercent: 20 });
    await flush(1_000);
    const first = panel();

    host.open.set(false);
    await flush();
    await reopen(NOT_INVOICED);
    await flush(1_000);

    expect(panel()).not.toBe(first);
    expect(previews.at(-1)).toEqual({});
    expect(panel().figures()?.laborSharePercent).toBe(20);
  });
});
