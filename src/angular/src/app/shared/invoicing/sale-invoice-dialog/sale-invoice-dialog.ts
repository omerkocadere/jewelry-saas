import {
  Component,
  computed,
  input,
  linkedSignal,
  model,
  output,
  untracked,
  viewChild,
} from '@angular/core';
import { injectT } from '@core/i18n';
import { AppDialog } from '@shared/ui';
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
 * <p><b>One per screen, not one per row.</b> A list of fişler keeps a single instance and tells it which
 * fiş with {@link fis} before opening it; each {@link SaleInvoiceChip} only says "open".</p>
 *
 * <p>The shell only: the heading, the four exits and the button. What is read, typed and issued lives in
 * {@link SaleInvoicePanel}, made anew for every opening.</p>
 *
 * ```html
 * <app-sale-invoice-dialog [(visible)]="invoiceOpen" [fis]="invoiceFis()" (changed)="onInvoice($event)" />
 * ```
 */
@Component({
  selector: 'app-sale-invoice-dialog',
  imports: [AppDialog, SaleInvoicePanel],
  templateUrl: './sale-invoice-dialog.html',
})
export class SaleInvoiceDialog {
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();

  /** The fiş to open for — set before {@link visible} turns true, and read at that moment only. */
  readonly fis = input<SaleInvoiceTarget | null>(null);

  /** The fiş's invoice moved — issued, refused, settled. The screen behind redraws its chip from it. */
  readonly changed = output<SaleInvoiceChange>();

  /**
   * The fiş as it was when the dialog opened, kept while it closes so the panel does not empty on its way
   * out. Read once per opening: the screen behind redraws the fiş as its invoice moves, and that must not
   * start the panel over under the reader.
   */
  private readonly opening = linkedSignal<boolean, Opening | null>({
    source: this.visible,
    computation: (visible, previous) => {
      if (!visible) return previous?.value ?? null;

      const fis = untracked(this.fis);
      return fis ? { fis } : null;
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
  /** Empty while there is nothing to issue — the footer is then not drawn at all. */
  protected readonly issueLabel = computed(() => this.panel()?.issueLabel() ?? undefined);
  protected readonly canIssue = computed(() => this.panel()?.canIssue() ?? false);
  /** A real invoice cannot be taken back: its button is the one that says so by colour. */
  protected readonly issueSeverity = computed(() =>
    this.panel()?.mode() === 'PayFlexLive' ? 'warn' : undefined,
  );

  protected issue(): void {
    void this.panel()?.issue();
  }
}
