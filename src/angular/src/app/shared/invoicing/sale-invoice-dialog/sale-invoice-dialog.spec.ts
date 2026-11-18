import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import type {
  InvoiceStateDto,
  IssueSaleInvoiceCommand,
  PreviewSaleInvoiceParams,
  SaleInvoiceBadgeDto,
  SaleInvoiceDto,
  SaleInvoicePreviewDto,
} from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { SaleInvoiceDialog } from './sale-invoice-dialog';
import { SaleInvoicePanel } from './sale-invoice-panel';
import type { SaleInvoiceChange, SaleInvoiceTarget } from './sale-invoice-target';

@Component({
  imports: [SaleInvoiceDialog],
  template: ` <app-sale-invoice-dialog [(fis)]="fis" (changed)="changes.push($event)" /> `,
})
class HostComponent {
  /** The fiş the dialog is open for — null while it is shut. */
  readonly fis = signal<SaleInvoiceTarget | null>(null);
  readonly changes: SaleInvoiceChange[] = [];
}

const NOT_INVOICED: SaleInvoiceBadgeDto = {
  status: null,
  mode: 'Simulation',
  invoiceNumber: null,
  canIssue: true,
};

/** A 10.000 TL gold fiş at the tenant's own 20% share and 20% VAT. */
const figuresAt = (laborSharePercent: number, vatPercent: number) => ({
  scheme: 'GoldSpecialBase' as const,
  total: 10_000,
  laborSharePercent,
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
    mayTakeEInvoice: false,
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
  payFlexCode: null,
  errorMessage: null,
  closure: null,
  closureOpen: false,
  ...over,
});

/**
 * What every sale-invoice endpoint answers with: the invoice, and the fiş's badge as the server builds it
 * for the fiş's own lists. The badge names the invoice's status, mode and number; whether it may still be
 * issued is the server's own answer, so a test says it — it is not worked out from the status.
 */
const answer = (over: Partial<InvoiceStateDto> = {}, canIssue = false): SaleInvoiceDto => {
  const state = invoice(over);

  return {
    invoice: state,
    badge: {
      status: state.status,
      mode: state.mode,
      invoiceNumber: state.invoiceNumber,
      canIssue,
    },
  };
};

/** The server's refusal as the client receives it: a problem body with the error's code. */
const refusal = (status: number, code: string) =>
  throwError(() => new HttpErrorResponse({ status, error: { code, detail: code } }));

/** The panel's own seams, reached the way its template and the dialog's footer reach them. */
interface PanelSeams {
  terms: {
    (): { laborSharePercent: number | null; vatPercent: number | null };
    set(terms: { laborSharePercent: number | null; vatPercent: number | null }): void;
  };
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
  let issueAnswer: () => Observable<SaleInvoiceDto>;
  let readAnswer: () => Observable<SaleInvoiceDto>;
  let toast: { success: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    vi.useFakeTimers();
    previews = [];
    issued = [];
    reads = 0;
    previewAnswer = (moved) => of(preview(moved));
    issueAnswer = () => of(answer());
    readAnswer = () => of(answer());
    toast = { success: vi.fn() };

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The two sentences read back here: which bound a refused share is told.
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
        }),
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
    // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(HostComponent);
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    const reopen = async (as: SaleInvoiceBadgeDto) => {
      fixture.componentInstance.fis.set({ id: 7, documentNo: '2026-00007', badge: as });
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

  it('previews a fiş that has no invoice at the tenant’s own share and rate, once', async () => {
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

    panel().terms.set({ laborSharePercent: 25, vatPercent: 20 });
    await flush();
    // Still the figures of the share before: what is on screen is not what the boxes give.
    expect(panel().canIssue()).toBe(false);

    await flush(1_000);
    // Only what was moved off the tenant's own travels.
    expect(previews).toEqual([{}, { laborSharePercent: 25, vatPercent: undefined }]);
    expect(panel().figures()?.laborSharePercent).toBe(25);
    expect(panel().canIssue()).toBe(true);
  });

  it('asks nothing new for a figure typed back to the tenant’s own', async () => {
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
    panel().terms.set({ laborSharePercent: 25, vatPercent: 10 });
    await flush(1_000);

    await panel().issue();
    await flush();

    expect(issued).toEqual([{ id: 7, mode: 'Simulation', laborSharePercent: 25, vatPercent: 10 }]);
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
    readAnswer = () => of(answer({ mode: 'PayFlexTest', invoiceNumber: 'KGA2026000000007' }));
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

  it('offers the invoice where the one its chip named is no longer the fiş’s — the tenant changed mode', async () => {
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
      readAnswer = () => of(answer({ mode: 'PayFlexLive', invoiceNumber: 'KGA2026000000001' }));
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
    let answers = [answer({ status: 'Failed', invoiceNumber: null }, true), answer()];
    readAnswer = () => of(answers.shift() ?? answer());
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
      of(answer({ status: 'Failed', invoiceNumber: null, errorMessage: 'Alıcı hatalı' }, true));
    const { host, panel, flush } = await open();

    await panel().issue();
    await flush();

    expect(reads).toBe(1);
    expect(panel().invoice()?.status).toBe('Failed');
    expect(host.changes.at(-1)?.badge).toMatchObject({ status: 'Failed', canIssue: true });
    expect(toast.success).not.toHaveBeenCalled();
    expect(panel().issueLabel()).toBe('invoicing.retryIssue');
  });

  /**
   * What the screen behind is told is the fiş's badge as the server answers it — the one its lists are
   * drawn from. The panel used to work one out from the invoice it had just read: status, mode and number
   * copied across, and "may be issued" guessed as "it was refused".
   */
  describe('the badge it hands the screen behind', () => {
    /**
     * A refused invoice on a fiş that has since stopped being a plain sale — cancelled, say. The server
     * says it is not to be tried again; the guess said it was, of every refused invoice.
     */
    const REFUSED_AND_CLOSED: SaleInvoiceBadgeDto = {
      status: 'Failed',
      mode: 'Simulation',
      invoiceNumber: null,
      canIssue: false,
    };

    const refusedAndClosed = (over: Partial<InvoiceStateDto> = {}): SaleInvoiceDto => ({
      invoice: invoice({ status: 'Failed', invoiceNumber: null, ...over }),
      badge: REFUSED_AND_CLOSED,
    });

    it('is the server’s own after a command, as it is answered — nothing of it is worked out here', async () => {
      issueAnswer = () => throwError(() => new Error('refused'));
      readAnswer = () => of(refusedAndClosed());
      const { host, panel, flush } = await open();

      await panel().issue();
      await flush();

      expect(host.changes).toEqual([{ saleId: 7, badge: REFUSED_AND_CLOSED }]);
      // What the panel keeps is the invoice, and the invoice alone.
      expect(panel().invoice()).toEqual(invoice({ status: 'Failed', invoiceNumber: null }));
    });

    it('is told where only what may be done has moved since the chip was drawn', async () => {
      // Refused, and offered again when the list was read; the fiş has been cancelled since.
      readAnswer = () => of(refusedAndClosed());
      const { host, flush } = await open({ ...REFUSED_AND_CLOSED, canIssue: true });
      await flush();

      expect(host.changes).toEqual([{ saleId: 7, badge: REFUSED_AND_CLOSED }]);
    });

    it('is not told where the server’s badge is the one it shows — whatever the invoice itself says', async () => {
      // The invoice read carries more than a badge does: what PayFlex said of it, say. That is the
      // panel's to show, and no news to a chip.
      readAnswer = () => of(refusedAndClosed({ errorMessage: 'Alıcı hatalı' }));
      const { host, panel, flush } = await open(REFUSED_AND_CLOSED);
      await flush();

      expect(reads).toBe(1);
      expect(panel().invoice()?.errorMessage).toBe('Alıcı hatalı');
      expect(host.changes).toEqual([]);
    });

    it('does not take the fiş screen’s own "why not" for a move: no invoice endpoint ever carries one', async () => {
      // The fiş's own screen is told why a sale gets no invoice; the badge read here never says.
      readAnswer = () => of(refusedAndClosed());
      const { host, flush } = await open({
        ...REFUSED_AND_CLOSED,
        refusal: 'Invoicing.Sale.CounterpartyRequired',
      });
      await flush();

      expect(host.changes).toEqual([]);
    });
  });

  it('offers a first preview that got no answer again, with its retry, and issues nothing meanwhile', async () => {
    previewAnswer = () => throwError(() => new HttpErrorResponse({ status: 0 }));
    const { fixture, panel, flush } = await open();
    await flush(1_000);

    expect(fixture.debugElement.query(By.css('app-load-error'))).not.toBeNull();
    expect(fixture.debugElement.query(By.css('p-message[severity="warn"]'))).toBeNull();
    expect(panel().canIssue()).toBe(false);

    previewAnswer = (moved) => of(preview(moved));
    fixture.debugElement
      .query(By.css('app-load-error button'))
      .nativeElement.dispatchEvent(new Event('click'));
    await flush(1_000);

    expect(previews).toEqual([{}, {}]);
    expect(fixture.debugElement.query(By.css('app-load-error'))).toBeNull();
    expect(panel().canIssue()).toBe(true);
  });

  it('keeps a refusal the server explained as a message — there is nothing to retry', async () => {
    previewAnswer = () => refusal(400, 'Invoicing.Sale.CounterpartyRequired');
    const { fixture, panel, flush } = await open();
    await flush(1_000);

    expect(fixture.debugElement.query(By.css('app-load-error'))).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Invoicing.Sale.CounterpartyRequired');
    expect(panel().canIssue()).toBe(false);
  });

  it('keeps a way out at the foot of the dialog when there is nothing to issue', async () => {
    const { fixture, host, flush } = await open({
      status: 'Issued',
      mode: 'Simulation',
      invoiceNumber: 'DEMO-2026-000001',
      canIssue: false,
    });
    await flush(1_000);

    const footer = document.querySelector('.p-dialog-footer');
    const close = Array.from(footer?.querySelectorAll('button') ?? []).find((button) =>
      button.textContent?.includes('common.close'),
    );
    expect(close).toBeDefined();

    close!.click();
    fixture.detectChanges();
    expect(host.fis()).toBeNull();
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
    panel().terms.set({ laborSharePercent: 25, vatPercent: 20 });
    await flush(1_000);
    const first = panel();

    host.fis.set(null);
    await flush();
    await reopen(NOT_INVOICED);
    await flush(1_000);

    expect(panel()).not.toBe(first);
    expect(previews.at(-1)).toEqual({});
    expect(panel().figures()?.laborSharePercent).toBe(20);
  });

  /**
   * The share typed through the box PrimeNG draws, not written to the model. A bound handed to that
   * box is a clamp: as focus leaves it, and on Enter, a figure outside the bound becomes the bound,
   * the invoice is figured at the bound and the button issues it — an invoice at the top bound for an
   * issuer who typed 150, and at 0,01 % for one who typed 0.
   */
  describe('a share typed in the box itself', () => {
    /** The share's box as PrimeNG drew it. */
    const shareInput = () => document.querySelector<HTMLInputElement>('#saleInvoiceLaborShare')!;

    const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

    /** The dialog's own button, named for what it would cut. */
    const issueButton = () =>
      [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')].find((button) =>
        button.textContent?.includes('invoicing.issue.action.Simulation'),
      )!;

    /** The two ways an entry ends: focus leaves the box, or Enter. */
    const ENDINGS = [
      ['the box being left', 'leave'],
      ['Enter in the box', 'enter'],
    ] as const;

    /** A share no invoice can carry, as it stays in the box, and the bound the issuer is told. */
    const REFUSED = [
      ['150', 150, '150 %', 'invoicing.rule.laborShare <= 30'],
      ['35', 35, '35 %', 'invoicing.rule.laborShare <= 30'],
      ['0', 0, '0 %', 'invoicing.rule.laborShare >= 0.01'],
    ] as const;

    describe.each(REFUSED)('%s', (keys, figure, shown, message) => {
      it.each(ENDINGS)('issues nothing and says which bound, on %s', async (_, ending) => {
        const { panel, flush } = await open();
        const typed = numberBox(shareInput());

        typed.type(keys);
        typed[ending]();
        await flush(1_000);

        // Still what the issuer typed: the box has not turned it into the bound.
        expect(panel().terms().laborSharePercent).toBe(figure);
        expect(shareInput().value).toBe(shown);
        // Said where the figures would be, and there are none to issue: the button is greyed.
        expect(dialogText()).toContain(message);
        expect(panel().canIssue()).toBe(false);
        expect(issueButton().disabled).toBe(true);

        await panel().issue();
        await flush();

        expect(issued).toEqual([]);
        // The server is not asked to figure an invoice the form has already refused.
        expect(previews.filter((moved) => moved.laborSharePercent === figure)).toEqual([]);
      });
    });

    it('shows no figures of another share under a share it refuses', async () => {
      const { panel, flush } = await open();
      const typed = numberBox(shareInput());

      typed.type('25');
      typed.leave();
      await flush(1_000);
      expect(panel().figures()?.laborSharePercent).toBe(25);
      expect(document.querySelector('app-invoice-figures')).not.toBeNull();

      typed.type('150');
      typed.leave();
      await flush(1_000);

      expect(document.querySelector('app-invoice-figures')).toBeNull();
    });

    it('issues at the share typed', async () => {
      const { flush } = await open();
      const typed = numberBox(shareInput());

      typed.type('25');
      typed.leave();
      await flush(1_000);
      issueButton().click();
      await flush();

      expect(issued).toEqual([
        { id: 7, mode: 'Simulation', laborSharePercent: 25, vatPercent: 20 },
      ]);
    });

    it('takes a share back once it is typed within the bounds again', async () => {
      const { panel, flush } = await open();
      const typed = numberBox(shareInput());

      typed.type('150');
      typed.leave();
      await flush(1_000);
      expect(panel().canIssue()).toBe(false);

      typed.type('25');
      typed.leave();
      await flush(1_000);

      expect(panel().figures()?.laborSharePercent).toBe(25);
      expect(panel().canIssue()).toBe(true);
      expect(dialogText()).not.toContain('invoicing.rule.laborShare <=');
    });

    it('issues at the ceiling itself', async () => {
      const { flush } = await open();
      const typed = numberBox(shareInput());

      typed.type('30');
      typed.leave();
      await flush(1_000);
      issueButton().click();
      await flush();

      expect(issued).toEqual([
        { id: 7, mode: 'Simulation', laborSharePercent: 30, vatPercent: 20 },
      ]);
    });

    describe('a share worth a second look', () => {
      const warning = () =>
        document.querySelector('[role="dialog"] [data-testid="labor-share-high"]');

      it('asks the issuer to check a share over 20, and still lets the invoice go', async () => {
        const { panel, flush } = await open();
        const typed = numberBox(shareInput());

        typed.type('25');
        typed.leave();
        await flush(1_000);

        expect(warning()).not.toBeNull();
        expect(panel().canIssue()).toBe(true);
      });

      it('says nothing about the tenant’s own 20, nor about a share over the ceiling', async () => {
        const { flush } = await open();
        await flush(1_000);
        expect(warning()).toBeNull();

        const typed = numberBox(shareInput());
        typed.type('35');
        typed.leave();
        await flush(1_000);

        // The refusal is told where the figures would be; a warning on top would say it twice.
        expect(warning()).toBeNull();
        expect(dialogText()).toContain('invoicing.rule.laborShare <= 30');
      });
    });

    it('still keeps a minus sign out of the box', async () => {
      // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can
      // be typed under it.
      const { panel } = await open();

      numberBox(shareInput()).type('-5');

      expect(panel().terms().laborSharePercent).toBe(5);
    });
  });
});
