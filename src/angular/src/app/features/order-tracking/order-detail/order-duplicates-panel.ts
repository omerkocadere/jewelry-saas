import { Component, input, output } from '@angular/core';
import type { DuplicateOrderDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';
import { Tag } from 'primeng/tag';

/**
 * "Mükerrer olabilir" in the order drawer: one quiet row under the order's tags — a warning tag, the number of every
 * other order this one may duplicate, however many, each a link that opens it in the drawer, "Karşılaştır", which lays
 * them side by side ({@link compared}), and a real button, "Bu mükerrer değil", that takes the order out of the rule.
 * Once dismissed, a quiet line says the warning is off, with the button that brings it back.
 *
 * <p>No message box and nothing that animates in: the user's call — a box that opened with a motion made the drawer
 * worse to read. The row wraps on a phone; the numbers say which orders, the comparison says how they differ.</p>
 *
 * <p>The buttons are outlined, never bare text: beside the number links a text button read as one more link (the
 * user's call), and the two on the warning in two colours, so they read as two actions (the user's call too):
 * "Karşılaştır" `info` — it opens something to look at — and "Bu mükerrer değil" `success` — it settles the warning.
 * Neither is `warn`: the tag carries the warning, and DESIGN-SYSTEM.md keeps a `warn` outline for a toggle that is on.
 * The way back, "geri getir", is `secondary`.</p>
 *
 * <p>The answer is the drawer's to save ({@link answered}), as the order's other edits are; {@link busy} holds both
 * buttons while it, or anything else of the drawer's, is on its way; only {@link answering} — this row's own answer
 * in flight — turns a button's icon into the spinner, so a tapped number loading the drawer spins nothing.</p>
 */
@Component({
  selector: 'app-order-duplicates-panel',
  imports: [ButtonDirective, Tag],
  template: `
    @if (dismissedAt()) {
      <div class="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm">
        <span class="text-muted-color">{{ t('orderTracking.duplicate.dismissed') }}</span>
        <button
          pButton
          type="button"
          size="small"
          severity="secondary"
          [outlined]="true"
          [disabled]="busy()"
          (click)="answered.emit(false)"
        >
          <i [class]="answering() ? 'pi pi-spin pi-spinner' : 'pi pi-undo'" aria-hidden="true"></i>
          <span>{{ t('orderTracking.duplicate.restore') }}</span>
        </button>
      </div>
    } @else if (duplicates().length) {
      <div class="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm">
        <p-tag [value]="t('orderTracking.duplicate.title')" severity="warn" icon="pi pi-clone" />
        @for (other of duplicates(); track other.id) {
          <button
            type="button"
            data-other
            class="text-primary focus-visible:ring-primary-500 cursor-pointer rounded-border font-medium tabular-nums hover:underline focus-visible:ring-2 focus-visible:outline-none"
            (click)="opened.emit(other.id)"
          >
            #{{ other.number }}
          </button>
        }
        <button
          pButton
          type="button"
          size="small"
          severity="info"
          [outlined]="true"
          (click)="compared.emit()"
        >
          <i class="pi pi-table" aria-hidden="true"></i>
          <span>{{ t('orderTracking.duplicate.compare') }}</span>
        </button>
        <button
          pButton
          type="button"
          size="small"
          severity="success"
          [outlined]="true"
          [disabled]="busy()"
          (click)="answered.emit(true)"
        >
          <i [class]="answering() ? 'pi pi-spin pi-spinner' : 'pi pi-check'" aria-hidden="true"></i>
          <span>{{ t('orderTracking.duplicate.dismiss') }}</span>
        </button>
      </div>
    }
  `,
})
export class OrderDuplicatesPanel {
  protected readonly t = injectT();

  /** The other orders this one may duplicate, newest first. */
  readonly duplicates = input.required<DuplicateOrderDto[]>();
  /** When the tenant said "Bu mükerrer değil"; null while it has not. */
  readonly dismissedAt = input.required<string | null>();
  /** An answer, or anything else of the drawer's, is on its way. */
  readonly busy = input(false);
  /** This panel's own answer is on its way: the one thing that turns its button's icon into the spinner. */
  readonly answering = input(false);

  /** Another order tapped: the drawer shows it. */
  readonly opened = output<number>();
  /** "Bu mükerrer değil" (true), or the warning brought back (false). */
  readonly answered = output<boolean>();
  /** "Karşılaştır": the drawer lays this order beside the others. */
  readonly compared = output<void>();
}
