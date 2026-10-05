import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import type { BankCardCommissionsDto, CardCommissionRowDto } from '@core/api/models';
import { MAX_COMMISSION_RATE, MAX_INSTALMENTS } from '@core/constants';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { injectBoundRefusal, type NumberBounds } from '@shared/forms';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom } from 'rxjs';

/**
 * One run's rate while it is being edited. Null while its box is empty: `p-inputnumber` hands over
 * no figure for an emptied box, whatever the row it writes into is typed as.
 */
interface RateDraft {
  readonly instalments: number;
  rate: number | null;
}

/** One terminal's sheet while it is being edited. */
interface SheetDraft {
  readonly vaultId: number;
  readonly bankAccountName: string;
  rows: RateDraft[];
}

/**
 * What a run's rate may be: at most the domain ceiling ({@link MAX_COMMISSION_RATE}, which the tender
 * dialog refuses over too), and there at all — a run with no rate is not one the counter can fill in.
 * No least: the box's own `[min]="0"` keeps anything under nought from being typed.
 */
const RATE_BOUNDS: NumberBounds = { most: MAX_COMMISSION_RATE, required: true };

/**
 * A row as the command takes it. Asked only of a sheet {@link CardCommissions.rateRefusal} found
 * nothing on, where every box holds a rate — so an empty one here is a fault to stop on, never a
 * figure to make up.
 */
function ratedRow({ instalments, rate }: RateDraft): CardCommissionRowDto {
  if (rate === null) throw new Error('A commission run with no rate reached the save.');

  return { instalments, rate };
}

/**
 * What each of the shop's POS terminals charges, per instalment run.
 *
 * <p><b>Why this screen exists.</b> The rate was typed by hand into every card line, so two sellers
 * could book the same bank and the same run at different percentages and the day's commission figure
 * was only ever as good as the typing. Set here once, the tender dialog fills it in — and the sheet
 * doubles as the list of runs that bank actually sells, replacing a hard-coded `[1,2,3,6,9,12]` that
 * both offered runs the shop could not honour and hid the ones it could.</p>
 *
 * <p><b>Only the rate is a setting.</b> Who bears the commission stays a per-sale question, decided
 * at the counter — `CommissionBearer`'s own docblock is emphatic that it is a negotiation and not a
 * shop policy, and nothing here is allowed to answer it in advance.</p>
 *
 * <p>The whole sheet saves at once, on `ValuationSettings`' reasoning: a shop comparing 3 taksit
 * against 6 before deciding what to offer is editing one thing, and landing half of it leaves the
 * counter quoting a spread nobody chose.</p>
 *
 * <p><b>A rate over the ceiling is refused, never moved.</b> The boxes are `ngModel` boxes on plain
 * rows, not a form, and each used to be told the ceiling as its `[max]` — which PrimeNG's number box
 * enforces by moving the figure: a typed 150 became 99,99 as focus left it and was saved as that
 * run's rate. A box is now told only `[min]="0"`. A rate over the ceiling stays in it as typed, the
 * row says which bound it crossed, and {@link save} sends nothing while one is on the sheet. An
 * emptied box is refused the same way.</p>
 */
@Component({
  selector: 'app-card-commissions',
  imports: [
    ButtonDirective,
    EmptyState,
    FormsModule,
    InputNumber,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
    Select,
    Skeleton,
    Card,
  ],
  templateUrl: './card-commissions.html',
})
export class CardCommissions {
  private readonly api = inject(CardCommissionsService);
  private readonly toast = inject(ToastHelper);
  private readonly boundRefusal = injectBoundRefusal();
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  // Toast suppressed: the template shows the failure inline with its own retry, and without this the
  // same failure would reach the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getCardCommissions(suppressErrors()),
  });

  private readonly saved = valueOr<BankCardCommissionsDto[], BankCardCommissionsDto[]>(
    this.resource,
    [],
  );

  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');
  protected readonly saving = signal(false);

  /**
   * The edit buffer, re-seeded whenever the server answer changes.
   *
   * <p>Rows are copied one level deeper than the array: `p-inputnumber` writes straight into
   * `row.rate` on every keystroke, so sharing the resource's own objects would edit the thing
   * "vazgeç" is supposed to restore from.</p>
   */
  private readonly buffer = linkedSignal<SheetDraft[]>(() =>
    this.saved().map((sheet) => ({
      vaultId: sheet.vaultId,
      bankAccountName: sheet.bankAccountName,
      rows: sheet.rows.map((row) => ({ ...row })),
    })),
  );

  /** Every run the sheet could offer, labelled once per language rather than per sheet per render. */
  private readonly allRuns = computed(() =>
    Array.from({ length: MAX_INSTALMENTS }, (_, index) => ({
      label: this.t('cardCommission.instalments', { count: index + 1 }),
      value: index + 1,
    })),
  );

  /**
   * The buffer as the template reads it: each sheet paired with the runs still unclaimed on it.
   *
   * <p>A run already on the sheet is not offered again — two rows for 6 taksit are two answers to one
   * question, and the counter would take whichever came back first.</p>
   *
   * <p>A computed rather than the `availableRuns(sheet)` method the template used to call. That method
   * ran on every change-detection pass and twice per sheet, since `[options]` and `[disabled]` both
   * asked; each call rebuilt a 36-element array and translated every remaining run. On a screen where
   * each rate box writes on every keystroke, three terminals meant hundreds of `t()` calls per digit
   * typed — and `[options]` received a fresh array identity each time, so `p-select` reprocessed its
   * list continuously instead of never.</p>
   *
   * <p>`rows` is carried by reference on purpose: `p-inputnumber` writes straight into `row.rate`, so
   * copying here would take the seller's keystrokes somewhere {@link save} never reads.</p>
   */
  protected readonly sheets = computed(() => {
    const runs = this.allRuns();

    return this.buffer().map((sheet) => {
      const taken = new Set(sheet.rows.map((row) => row.instalments));

      return { ...sheet, availableRuns: runs.filter((run) => !taken.has(run.value)) };
    });
  });

  /** A shop with no terminals has nothing to configure — it needs an account first, not a rate. */
  protected readonly hasAccounts = computed(() => this.sheets().length > 0);

  /**
   * Which run the "add" control is offering, per terminal.
   *
   * <p>Keyed by account rather than one shared signal: two sheets are open at once on a desk, and a
   * single selection would jump between them as the shop worked down the page.</p>
   */
  protected readonly pending = signal<Record<number, number | null>>({});

  protected instalmentLabel(count: number): string {
    return this.t('cardCommission.instalments', { count });
  }

  /**
   * Why a row's rate is not saved — over the ceiling, or not there ({@link RATE_BOUNDS}) — in the
   * sentence a form's own rule uses, named for its run; or null.
   *
   * <p>Asked from the template once per row and pass. A row in order costs a comparison: its run is
   * only named where there is something to say.</p>
   */
  protected rateRefusal(row: RateDraft): string | null {
    return this.boundRefusal(row.rate, RATE_BOUNDS, () => this.instalmentLabel(row.instalments));
  }

  protected pendingFor(accountId: number): number | null {
    return this.pending()[accountId] ?? null;
  }

  protected setPending(accountId: number, value: number | null): void {
    this.pending.update((current) => ({ ...current, [accountId]: value }));
  }

  /** Adds the selected run, kept in ascending order so the sheet reads the way a rate card does. */
  protected addRow(accountId: number): void {
    const instalments = this.pendingFor(accountId);
    if (instalments === null) return;

    this.buffer.update((sheets) =>
      sheets.map((sheet) =>
        sheet.vaultId === accountId
          ? {
              ...sheet,
              rows: [...sheet.rows, { instalments, rate: 0 }].sort(
                (a, b) => a.instalments - b.instalments,
              ),
            }
          : sheet,
      ),
    );

    this.setPending(accountId, null);
  }

  /**
   * Drops a run from a sheet.
   *
   * No confirmation: nothing is written until save, and "vazgeç" restores the server's answer whole.
   */
  protected removeRow(accountId: number, instalments: number): void {
    this.buffer.update((sheets) =>
      sheets.map((sheet) =>
        sheet.vaultId === accountId
          ? { ...sheet, rows: sheet.rows.filter((row) => row.instalments !== instalments) }
          : sheet,
      ),
    );
  }

  protected async save(): Promise<void> {
    if (this.saving()) return;

    // Refused here, whole: the sheet saves at once, and a rate over the ceiling — or a run with none
    // — is one the server refuses and the counter could not use. Its row already says so; the toast
    // says it for a row scrolled out of sight, with the terminal it belongs to.
    for (const sheet of this.buffer()) {
      for (const row of sheet.rows) {
        const refusal = this.rateRefusal(row);

        if (refusal !== null) {
          this.toast.error(`${sheet.bankAccountName} · ${refusal}`);
          return;
        }
      }
    }

    // Mapped rather than sent whole: `SheetDraft` carries the bank's name for the heading, and the
    // command's own shape has no room for it. Spelled out because TypeScript would not have said so —
    // excess-property checking skips a variable, so the extra field would have ridden the wire.
    const sheets = this.buffer().map(({ vaultId, rows }) => ({
      vaultId,
      rows: rows.map(ratedRow),
    }));

    await runBusy(
      this.saving,
      () => lastValueFrom(this.api.saveCardCommissions({ sheets })),
      () => {
        this.toast.success(this.t('cardCommission.saved'));
        this.reload();
      },
    );
  }

  /**
   * Throws the edit buffer away and asks the server again.
   *
   * <p>One method for "vazgeç" and for the load error's retry, because on this screen they are the
   * same act: the buffer is a `linkedSignal` off the resource, so re-fetching is what restores it.
   * Two names for one `reload()` was two places to change when that stopped being true.</p>
   */
  protected reload(): void {
    this.resource.reload();
  }
}
