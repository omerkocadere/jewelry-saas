import { Component, computed, inject, input, output } from '@angular/core';
import type { SaleInvoiceBadgeDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ButtonDirective } from 'primeng/button';
import { Tag } from 'primeng/tag';
import type { TagSeverity } from 'primeng/types/tag';
import { invoiceTag } from '../invoice-labels';

/** What the chip draws: a button that opens the invoice, or a plain state. */
interface ChipView {
  readonly label: string;
  readonly severity: TagSeverity;
  readonly icon: string;
  readonly opens: boolean;
}

/**
 * Whether the chip draws anything for this reader: an invoice's state for everyone, the offer to issue one
 * only for whoever issues. A list asks before it makes room for the chip — a strip with nothing in it is
 * worse than no strip.
 */
export function showsSaleInvoice(badge: SaleInvoiceBadgeDto | null, issues: boolean): boolean {
  return !!badge && (badge.status !== null || (issues && badge.canIssue));
}

/**
 * A fiş's invoice, wherever the fiş is shown — the fiş itself, the fiş list, the customer's ledger.
 *
 * <p><b>A button only for whoever issues</b> — an owner or a stock officer, the line the endpoints draw:
 * "Fatura kes" on a sale still to be invoiced, the invoice's state on one that has been. Everyone else
 * reads the state as a plain tag, and nothing at all on a sale with no invoice. Hiding the button is an
 * honest UI and never the boundary; the endpoint's policy is.</p>
 *
 * <p>It only says {@link open}: one dialog per screen answers every chip on it, so a list of fişler does
 * not carry a dialog per row.</p>
 */
@Component({
  selector: 'app-sale-invoice-chip',
  imports: [ButtonDirective, Tag],
  template: `
    @if (view(); as chip) {
      @if (chip.opens) {
        <button
          pButton
          type="button"
          size="small"
          [severity]="chip.severity"
          [outlined]="true"
          (click)="open.emit()"
        >
          <i class="pi {{ chip.icon }}" aria-hidden="true"></i>
          {{ chip.label }}
        </button>
      } @else {
        <p-tag [value]="chip.label" [severity]="chip.severity" />
      }
    }
  `,
})
export class SaleInvoiceChip {
  private readonly session = inject(SessionStore);
  private readonly t = injectT();

  /** The fiş's invoice as the server told this reader; null where there is nothing to show or do. */
  readonly badge = input.required<SaleInvoiceBadgeDto | null>();

  readonly open = output<void>();

  protected readonly view = computed<ChipView | null>(() => {
    const badge = this.badge();
    const issues = this.session.canManageStore();
    if (!badge || !showsSaleInvoice(badge, issues)) return null;

    const tag = invoiceTag(badge, this.t);
    if (tag) return { ...tag, icon: 'pi-file', opens: issues };

    // No invoice yet. Named by the tenant's mode, so a demo invoice is known for one before it is cut.
    return {
      label: this.t(`invoicing.issue.action.${badge.mode}`),
      severity: 'secondary',
      icon: 'pi-file-plus',
      opens: true,
    };
  });
}
