import { Component, computed, linkedSignal, model, output, viewChild } from '@angular/core';
import { injectT } from '@core/i18n';
import { AppDialog } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { SaleInvoicePanel } from './sale-invoice-panel';
import type { SaleInvoiceChange, SaleInvoiceTarget } from './sale-invoice-target';

/** One opening of the dialog. A new object each time it opens — that is what gives each its own panel. */
interface Opening {
  readonly fis: SaleInvoiceTarget;
}

/**
 * A fiş's invoice: read where it has one, issued where it has none. The supervisor's — an owner or a stock
 * officer; the chip that opens it is a button for nobody else, and the endpoints refuse everyone else.
 *
 * <p><b>One per screen, not one per row.</b> A list of fişler keeps a single instance and opens it by
 * naming the fiş ({@link fis}); each {@link SaleInvoiceChip} only says "open".</p>
 *
 * <p>The shell only: the heading, the four exits and the button. What is read, typed and issued lives in
 * {@link SaleInvoicePanel}, made anew for every opening.</p>
 *
 * ```html
 * <app-sale-invoice-dialog [(fis)]="invoiceFis" (changed)="onInvoice($event)" />
 * ```
 */
@Component({
  selector: 'app-sale-invoice-dialog',
  imports: [AppDialog, ButtonDirective, SaleInvoicePanel],
  templateUrl: './sale-invoice-dialog.html',
})
export class SaleInvoiceDialog {
  protected readonly t = injectT();

  /**
   * The fiş the dialog is open for, and null while it is shut — the one piece of state there is.
   *
   * <p>A screen opens the dialog by naming a fiş and the dialog shuts by forgetting it. There used to
   * be an "open" beside this, which every screen kept in a signal of its own and had to set second:
   * two things to say one, and an order nothing enforced.</p>
   */
  readonly fis = model<SaleInvoiceTarget | null>(null);

  /** The fiş's invoice moved — issued, refused, settled. The screen behind redraws its chip from it. */
  readonly changed = output<SaleInvoiceChange>();

  protected readonly visible = computed(() => this.fis() !== null);

  /**
   * The fiş as it was when the dialog opened, kept while it closes so the panel does not empty on its way
   * out. Read once per opening — as a fiş is named over a dialog that was shut: the screen behind
   * redraws the fiş as its invoice moves, and that must not start the panel over under the reader.
   */
  private readonly opening = linkedSignal<SaleInvoiceTarget | null, Opening | null>({
    source: this.fis,
    computation: (fis, previous) => {
      if (fis === null) return previous?.value ?? null;

      // Still open, so still the same opening — whatever the screen behind now says of the fiş.
      return previous?.source && previous.value ? previous.value : { fis };
    },
  });

  /** For `@for`, which makes a panel per opening and drops the one before it. */
  protected readonly openings = computed(() => {
    const opening = this.opening();
    return opening ? [opening] : [];
  });

  private readonly panel = viewChild(SaleInvoicePanel);

  protected readonly documentNo = computed(() => this.opening()?.fis.documentNo ?? undefined);

  protected readonly issuing = computed(() => this.panel()?.issuing() ?? false);
  /** Empty while there is nothing to issue — the footer is then a Close button alone. */
  protected readonly issueLabel = computed(() => this.panel()?.issueLabel() ?? undefined);
  protected readonly canIssue = computed(() => this.panel()?.canIssue() ?? false);
  /** A real invoice cannot be taken back: its button is the one that says so by colour. */
  protected readonly issueSeverity = computed(() =>
    this.panel()?.mode() === 'PayFlexLive' ? 'warn' : undefined,
  );

  protected issue(): void {
    void this.panel()?.issue();
  }

  /** Every way out of the dialog ends here: shut is "no fiş". */
  protected onVisibleChange(open: boolean): void {
    if (!open) this.fis.set(null);
  }
}
