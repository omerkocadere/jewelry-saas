import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { VaultCountDto, VaultCountLineDto } from '@core/api/models';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { AppDialog, EmptyState, LoadError } from '@shared/ui';
import { ValuableNamer } from '@shared/valuables/valuable';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';

/** One line that came out different, with every figure already worded. */
interface DifferenceRow {
  readonly id: number;
  readonly label: string;
  /** What the drawer held when the sheet closed — the server's `heldAtClose`. */
  readonly held: string;
  readonly counted: string;
  /** Signed, with an explicit `+` on a surplus so the two directions read apart without colour. */
  readonly difference: string;
  readonly isShort: boolean;
}

/** What a closed sheet found, reduced to what the result view prints. */
interface CountResult {
  /** The drawer and when its sheet closed — the dialog's subtitle. */
  readonly heading: string;
  readonly differences: readonly DifferenceRow[];
  readonly evenCount: number;
  readonly uncountedCount: number;
}

/**
 * What a closed count found, line by line — and the reminder that finding it changed nothing.
 *
 * <p><b>Closing a count records; it does not correct.</b> The server stores each line's difference
 * against what the drawer held at the moment of closing and leaves the balance exactly as it was. A
 * shortage that is real is put right by a person, with a hand-typed movement on the Kasa screen, and this is
 * the screen that person reads it from — so it opens on its own the moment a sheet closes, and again
 * from any closed sheet in the history.</p>
 *
 * <p><b>The held figure is the one at close, not the frozen expectation.</b> The difference is
 * measured against the live balance at close, and a sale can land while the sheet is open; printing
 * the expectation from when the sheet was opened would show three numbers that do not add up. The
 * server names that figure itself (`heldAtClose`), so the screen does not reverse its subtraction.</p>
 */
@Component({
  selector: 'app-count-result-dialog',
  imports: [AppDialog, EmptyState, LoadError, Message, Skeleton],
  templateUrl: './count-result-dialog.html',
})
export class CountResultDialog {
  private readonly api = inject(VaultCountsService);
  private readonly namer = inject(ValuableNamer);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /**
   * The closed sheet to show. Null until one is chosen, which fetches nothing.
   *
   * <p>Keyed on this alone, not on `visible` as well: a closed sheet never changes, and a request
   * that went idle the moment the dialog closed would empty the panel in front of the user for the
   * length of the close animation.</p>
   */
  readonly countId = input<number | null>(null);

  // Toast suppressed: the dialog draws this failure itself, with a retry.
  private readonly sheet = rxResource({
    params: () => {
      const id = this.countId();
      return id === null ? undefined : { id };
    },
    stream: ({ params }) => this.api.getCount(params.id, suppressErrors()),
  });

  private readonly count = valueOr<VaultCountDto, undefined>(this.sheet, undefined);

  protected readonly isLoading = this.sheet.isLoading;
  protected readonly isError = computed(() => this.sheet.status() === 'error');

  protected readonly result = computed<CountResult | null>(() => {
    const count = this.count();
    if (!count) return null;

    const closedAt = count.closedAt ?? count.startedAt;

    return {
      heading: `${count.vaultName} · ${formatDate(closedAt, 'dd.MM.yyyy HH:mm', this.locale)}`,
      differences: count.lines
        .filter((line) => (line.difference ?? 0) !== 0)
        .map((line) => this.differenceRow(line)),
      evenCount: count.lines.filter((line) => line.difference === 0).length,
      uncountedCount: count.lines.filter((line) => line.countedQuantity === null).length,
    };
  });

  protected reload(): void {
    this.sheet.reload();
  }

  private differenceRow(line: VaultCountLineDto): DifferenceRow {
    // All non-null here: a line only carries a non-zero difference once it was counted and closed.
    const counted = line.countedQuantity ?? 0;
    const difference = line.difference ?? 0;
    const signed = this.namer.quantity(line.asset, difference);

    return {
      id: line.id,
      label: this.namer.label(line.asset),
      held: this.namer.quantity(line.asset, line.heldAtClose ?? 0),
      counted: this.namer.quantity(line.asset, counted),
      difference: difference > 0 ? `+${signed}` : signed,
      isShort: difference < 0,
    };
  }
}
