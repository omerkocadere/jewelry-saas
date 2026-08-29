import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import type { BankCardCommissionsDto, CardCommissionRowDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom } from 'rxjs';

/**
 * Longest run the fiş will accept — mirrors `SaleTenderCardTerms.MaxInstalments`.
 *
 * Offering more here would put a run on the sheet that `CompleteSaleDocumentCommandValidator` then
 * refuses, which the seller would discover with a customer already waiting.
 */
const MAX_INSTALMENTS = 36;

/** One terminal's sheet while it is being edited. */
interface SheetDraft {
  readonly bankAccountId: number;
  readonly bankAccountName: string;
  rows: CardCommissionRowDto[];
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
  ],
  templateUrl: './card-commissions.html',
})
export class CardCommissions {
  private readonly api = inject(CardCommissionsService);
  private readonly toast = inject(ToastHelper);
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
  protected readonly sheets = linkedSignal<SheetDraft[]>(() =>
    this.saved().map((sheet) => ({
      bankAccountId: sheet.bankAccountId,
      bankAccountName: sheet.bankAccountName,
      rows: sheet.rows.map((row) => ({ ...row })),
    })),
  );

  /** A shop with no terminals has nothing to configure — it needs an account first, not a rate. */
  protected readonly hasAccounts = computed(() => this.sheets().length > 0);

  /**
   * Which run the "add" control is offering, per terminal.
   *
   * <p>Keyed by account rather than one shared signal: two sheets are open at once on a desk, and a
   * single selection would jump between them as the shop worked down the page.</p>
   */
  protected readonly pending = signal<Record<number, number | null>>({});

  /**
   * The runs still unclaimed on a sheet — 1 to 36, less the ones already listed.
   *
   * A run already on the sheet is not offered again: two rows for 6 taksit are two answers to one
   * question, and the counter would take whichever came back first.
   */
  protected availableRuns(sheet: SheetDraft): { label: string; value: number }[] {
    const taken = new Set(sheet.rows.map((row) => row.instalments));

    return Array.from({ length: MAX_INSTALMENTS }, (_, index) => index + 1)
      .filter((count) => !taken.has(count))
      .map((count) => ({ label: this.t('cardCommission.instalments', { count }), value: count }));
  }

  protected instalmentLabel(count: number): string {
    return this.t('cardCommission.instalments', { count });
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

    this.sheets.update((sheets) =>
      sheets.map((sheet) =>
        sheet.bankAccountId === accountId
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
    this.sheets.update((sheets) =>
      sheets.map((sheet) =>
        sheet.bankAccountId === accountId
          ? { ...sheet, rows: sheet.rows.filter((row) => row.instalments !== instalments) }
          : sheet,
      ),
    );
  }

  protected async save(): Promise<void> {
    if (this.saving()) return;

    await runBusy(
      this.saving,
      () => lastValueFrom(this.api.saveCardCommissions({ sheets: this.sheets() })),
      () => {
        this.toast.success(this.t('cardCommission.saved'));
        this.resource.reload();
      },
    );
  }

  protected discard(): void {
    this.resource.reload();
  }

  protected reload(): void {
    this.resource.reload();
  }
}
