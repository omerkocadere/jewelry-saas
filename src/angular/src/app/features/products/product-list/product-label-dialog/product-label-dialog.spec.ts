import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import type {
  GenerateProductLabelsPdfCommand,
  GenerateProductLabelsZplCommand,
  LabelType,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SettingsService } from '@core/api/settings/settings.service';
import { LookupData } from '@core/data/lookup-data';
import { ZebraPrint } from '@core/hardware';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { ProductLabelDialog } from './product-label-dialog';

@Component({
  imports: [ProductLabelDialog],
  template: `<app-product-label-dialog [(visible)]="open" [productIds]="[1, 2]" />`,
})
class HostComponent {
  readonly open = signal(false);
}

/** The dialog, opened for two pieces on the label type the tenant keeps as its default. */
async function open(defaultLabelType: LabelType = 'Rfid') {
  // The server's answer is the ZPL itself; the count it was asked for is written into it here.
  const post = vi.fn((_url: string, command: GenerateProductLabelsZplCommand) =>
    of(`^XA${command.printCount}^XZ`),
  );
  const sendZpl = vi.fn<(zpl: string) => Promise<void>>(async () => undefined);
  const generateLabels = vi.fn<(command: GenerateProductLabelsPdfCommand) => Observable<Blob>>(() =>
    of(new Blob()),
  );
  const toast = { success: vi.fn(), error: vi.fn() };

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      // The sentences read back here: which bound a refused count is told, and that one is needed.
      provideTranslocoTesting({
        'validation.min': '{{field}} >= {{min}}',
        'validation.max': '{{field}} <= {{max}}',
        'validation.required': '{{field}} is required',
      }),
      { provide: HttpClient, useValue: { post } },
      { provide: ProductsService, useValue: { generateLabels } },
      { provide: SettingsService, useValue: {} },
      {
        provide: LookupData,
        useValue: {
          tenantSettings: signal({ defaultLabelType, defaultLabelSheetSize: null }),
          tenantSettingsLoading: signal(false),
        },
      },
      {
        // A Zebra on the desk, found and ready.
        provide: ZebraPrint,
        useValue: {
          status: signal('ready'),
          availablePrinters: signal([]),
          selectedPrinter: signal({ name: 'Zebra', uid: 'z', connection: 'usb' }),
          detect: vi.fn(async () => undefined),
          reset: vi.fn(),
          sendZpl,
        },
      },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(false) } },
      { provide: ToastHelper, useValue: toast },
      { provide: FileDownloadHelper, useValue: { saveAs: vi.fn() } },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(HostComponent);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();
  fixture.componentInstance.open.set(true);
  await settle();

  const dialog = fixture.debugElement.query(By.directive(ProductLabelDialog))
    .componentInstance as ProductLabelDialog;

  return { dialog, post, sendZpl, generateLabels, toast, settle };
}

/**
 * The copies typed through the box PrimeNG draws — an `ngModel` box, on no form. Told `[min]="1"` and
 * `[max]="5"`, the box moved a typed 50 to 5 and a typed 0 to 1 as focus left it, and on Enter, and
 * that many of each label went to the Zebra. The box is told `[min]="0"` only; a count outside 1–5 is
 * refused where it is read, and nothing is sent.
 */
describe('ProductLabelDialog — the copies of each label', () => {
  /** The copies box as PrimeNG drew it. */
  const box = () => document.querySelector<HTMLInputElement>('#printCount')!;

  const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

  /** "Yazıcıya gönder", in the dialog's footer. */
  const sendButton = () =>
    [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')].find((button) =>
      button.textContent?.includes('labels.sendToPrinter'),
    )!;

  /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
  const ENDINGS = [
    ['the tap on "Yazıcıya gönder"', 'leave'],
    ['Enter in the box', 'enter'],
  ] as const;

  /** A count the printer may not be sent, as it stays in the box, and the bound that is said. */
  const REFUSED = [
    ['50', 'labels.printCount <= 5'],
    ['0', 'labels.printCount >= 1'],
  ] as const;

  describe.each(REFUSED)('%s copies', (keys, message) => {
    it.each(ENDINGS)('prints nothing and says which bound, on %s', async (_, ending) => {
      const { post, sendZpl, settle } = await open();
      const typed = numberBox(box());

      typed.type(keys);
      typed[ending]();
      await settle();

      // Still what was typed: the box has not turned it into the bound.
      expect(box().value).toBe(keys);
      expect(dialogText()).toContain(message);

      sendButton().click();
      await settle();

      expect(post).not.toHaveBeenCalled();
      expect(sendZpl).not.toHaveBeenCalled();
    });
  });

  it('prints nothing for an emptied box, and says a count is needed', async () => {
    // The box hands over no figure at all once emptied. Sent on as it came, that was a request
    // with no count in it for the server to refuse.
    const { post, sendZpl, settle } = await open();
    const typed = numberBox(box());

    typed.clear();
    typed.leave();
    await settle();

    expect(box().value).toBe('');
    expect(dialogText()).toContain('labels.printCount is required');

    sendButton().click();
    await settle();

    expect(post).not.toHaveBeenCalled();
    expect(sendZpl).not.toHaveBeenCalled();
  });

  it('prints the count typed', async () => {
    const { post, sendZpl, settle } = await open();
    const typed = numberBox(box());

    typed.type('3');
    typed.leave();
    await settle();
    expect(dialogText()).not.toContain('labels.printCount <=');
    expect(dialogText()).not.toContain('labels.printCount >=');

    sendButton().click();
    await settle();

    expect(post).toHaveBeenCalledOnce();
    expect(post.mock.calls[0][1]).toEqual({ productIds: [1, 2], printCount: 3 });
    expect(sendZpl).toHaveBeenCalledExactlyOnceWith('^XA3^XZ');
  });

  // The two below await the send itself rather than a click: what they read is set once it has
  // finished, which a settled view does not wait for.
  it('leaves a failed request to the interceptor, and gives the button back', async () => {
    // The interceptor reports an HTTP failure; a toast of the dialog's own on top said it twice.
    const { dialog, post, sendZpl, toast } = await open();
    post.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 500 })));

    await dialog.sendToPrinter();

    expect(post).toHaveBeenCalledOnce();
    expect(sendZpl).not.toHaveBeenCalled();
    expect(toast.error).not.toHaveBeenCalled();
    expect(dialog.actionInProgress()).toBe(false);
  });

  it('says a printer that refused the labels, which no interceptor sees', async () => {
    const { dialog, sendZpl, toast } = await open();
    sendZpl.mockRejectedValueOnce(new Error('offline'));

    await dialog.sendToPrinter();

    expect(toast.error).toHaveBeenCalledExactlyOnceWith('labels.printerSendError');
    expect(toast.success).not.toHaveBeenCalled();
    expect(dialog.actionInProgress()).toBe(false);
    expect(dialog.visible()).toBe(true);
  });

  it('still keeps a minus sign out of the box', async () => {
    // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can be
    // typed under it.
    await open();

    numberBox(box()).type('-3');

    expect(box().value).toBe('3');
  });

  /**
   * A PDF takes no count: `downloadPdf` sends the pieces, the label type and the sheet, and prints
   * each label once. The copies box used to be drawn there all the same, and with its refusal it
   * told the owner "en fazla 5 olabilir" about a figure nothing would read.
   */
  describe('where the labels go to a PDF', () => {
    /** "PDF indir", in the dialog's footer. */
    const downloadButton = () =>
      [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')].find((button) =>
        button.textContent?.includes('labels.downloadPdf'),
      )!;

    it('draws no copies box', async () => {
      await open('Flag');

      expect(box()).toBeNull();
      expect(dialogText()).not.toContain('labels.printCount');
    });

    it('does not carry over the refusal of a count typed for the printer, and downloads', async () => {
      const { dialog, generateLabels, post, settle } = await open();
      const typed = numberBox(box());
      typed.type('50');
      typed.leave();
      await settle();
      expect(dialogText()).toContain('labels.printCount <= 5');

      // The owner turns to a PDF instead, with the 50 still in the box they can no longer see.
      dialog.selectedLabelType.set('Flag');
      await settle();

      expect(box()).toBeNull();
      expect(dialogText()).not.toContain('labels.printCount <= 5');

      downloadButton().click();
      await settle();

      expect(generateLabels).toHaveBeenCalledExactlyOnceWith({
        productIds: [1, 2],
        labelType: 'Flag',
        sheetSize: null,
      });
      expect(post).not.toHaveBeenCalled();
    });
  });
});
