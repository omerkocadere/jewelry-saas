import { DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import type { VaultCountDto, VaultCountLineDto } from '@core/api/models';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, GuideDrawer, PageHeader } from '@shared/ui';
import { quantityDigits, ValuableNamer } from '@shared/valuables/valuable';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom, type Observable } from 'rxjs';
import { CountLineDialog } from '../count-line-dialog/count-line-dialog';
import { CountResultDialog } from '../count-result-dialog/count-result-dialog';

/**
 * Counting a drawer — the morning check and the evening close, which are the same screen because they
 * are the same operation.
 *
 * <p><b>Closing records what was found and moves nothing.</b> Each counted line's difference against
 * the drawer's balance at that moment is stored with the sheet; the balance itself is left alone. A
 * real shortage is put right by a person with a hand-typed movement, so the close ends on the result
 * — the differences are what that person needs in front of them.</p>
 *
 * <p><b>An empty box means "not counted", never "none there".</b> A drawer carries a dozen rows and a
 * seller counts the ones that matter; an untouched row records no difference at all. Typing an
 * explicit <code>0</code> is the other thing, and it reports the whole row missing. The screen says so
 * in words, because the two are one keystroke apart.</p>
 *
 * <p>Figures are held locally until saved rather than written per keystroke: a jeweler counts the till
 * in one go and then looks up, and a request per digit turns a shaky connection into a half-recorded
 * sheet.</p>
 */
@Component({
  selector: 'app-count-screen',
  imports: [
    ButtonDirective,
    CountLineDialog,
    CountResultDialog,
    DatePipe,
    DecimalPipe,
    EmptyState,
    FloatLabel,
    FormsModule,
    GuideDrawer,
    InputNumber,
    Message,
    NgTemplateOutlet,
    PageHeader,
    RouterLink,
    Select,
    Skeleton,
  ],
  templateUrl: './count-screen.html',
})
export class CountScreen {
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(VaultCountsService);
  private readonly vaults = inject(VaultsService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  /** `isTenantAdmin`, not `isAnyAdmin` — it has to mean what `adminGuard` on /my-vault/manage means. */
  protected readonly isAdmin = inject(SessionStore).isTenantAdmin;

  private readonly options = rxResource({
    params: () => ({}),
    stream: () => this.vaults.getVaultOptions(),
  });

  /**
   * Only drawers this user works: counting a drawer is working it.
   *
   * `hasValue()`, not `value() ?? []`: in Angular 22 `value()` THROWS while the resource is in an
   * error state, so `??` never runs and the throw aborts change detection mid-render.
   */
  protected readonly vaultOptions = computed(() =>
    (this.options.hasValue() ? this.options.value() : [])
      .filter((v) => v.canWork)
      .map((v) => ({ value: v.id, label: vaultOptionLabel(v) })),
  );

  protected readonly vaultId = linkedSignal<{ value: number; label: string }[], number | null>({
    source: this.vaultOptions,
    // Pre-selected when there is only one, which is the common case at a counter — a picker with one
    // option is a tap that teaches nothing.
    computation: (options, previous) =>
      previous?.value ?? (options.length === 1 ? options[0].value : null),
  });

  /**
   * This drawer's recent sheets — the open one, if there is one, and the closed ones behind it.
   *
   * <p>One read answers both questions the screen asks. A second call filtered to `Status: 'Open'`
   * would return a row this page already holds, and every count action reloads the list, so the
   * duplicate cost two requests per tap on a query that runs three correlated sub-counts per row.</p>
   */
  private readonly recentCounts = rxResource({
    params: () => (this.vaultId() === null ? undefined : { vaultId: this.vaultId()! }),
    stream: ({ params }) =>
      this.api.getCounts({ VaultId: params.vaultId, PageNumber: 1, PageSize: 10 }),
  });

  /** `hasValue()` guarded: in Angular 22 `value()` throws while the resource is in an error state. */
  private readonly recentItems = computed(() =>
    this.recentCounts.hasValue() ? (this.recentCounts.value().items ?? []) : [],
  );

  /** At most one, guaranteed by a filtered unique index — so "the open one" is well defined. */
  private readonly openCountId = computed(
    () => this.recentItems().find((c) => c.status === 'Open')?.id ?? null,
  );

  private readonly sheet = rxResource({
    params: () => (this.openCountId() === null ? undefined : { id: this.openCountId()! }),
    stream: ({ params }) => this.api.getCount(params.id),
  });

  /** `valueOr`, like `recentItems` above: `value()` throws while the resource is in an error state. */
  protected readonly count = valueOr<VaultCountDto, undefined>(this.sheet, undefined);

  protected readonly isLoading = computed(
    () => this.options.isLoading() || this.recentCounts.isLoading(),
  );

  protected readonly hasOpenCount = computed(() => this.openCountId() !== null);

  /** Recently closed sheets on this drawer — what a manager opens this screen to check. */
  protected readonly pastCounts = computed(() =>
    this.recentItems().filter((c) => c.status !== 'Open'),
  );

  /**
   * What the seller has typed, by line id — held here rather than written straight to the server.
   * When the sheet reloads, a figure the server now holds is let go, so a saved figure is read back
   * from the server rather than kept as a local copy free to drift from it; one it does not hold yet
   * stays. A save reloads with every figure stored, and the list empties; a line added mid-count
   * reloads with none of them stored, and ten figures typed and not yet saved stay where they were.
   */
  protected readonly typed = linkedSignal<VaultCountDto | undefined, Record<number, number | null>>(
    {
      source: this.count,
      computation: (count, previous) => {
        const unsaved: Record<number, number | null> = {};
        for (const line of count?.lines ?? []) {
          const figure = previous?.value[line.id];
          if (figure !== undefined && figure !== line.countedQuantity) unsaved[line.id] = figure;
        }
        return unsaved;
      },
    },
  );

  protected readonly busy = signal(false);
  protected readonly lineDialogVisible = signal(false);

  /** The closed sheet whose result is on screen — the one just closed, or one picked from history. */
  protected readonly resultCountId = signal<number | null>(null);
  protected readonly resultVisible = signal(false);

  /** The figure a row shows: what was typed if anything, else what the server holds. */
  protected countedOf(line: VaultCountLineDto): number | null {
    const typed = this.typed();

    return line.id in typed ? typed[line.id] : line.countedQuantity;
  }

  protected setCounted(line: VaultCountLineDto, value: number | null): void {
    this.typed.update((current) => ({ ...current, [line.id]: value }));
  }

  /**
   * How far this row's count is from the book, or null when it was not counted.
   *
   * Against the sheet's frozen expectation, which is what the seller in front of it is comparing to.
   * The close records its own figure against the live balance — a sale can settle mid-count — so
   * this is a reading aid, not the recorded difference.
   */
  protected differenceOf(line: VaultCountLineDto): number | null {
    const counted = this.countedOf(line);

    return counted === null ? null : counted - line.expectedQuantity;
  }

  protected readonly digitsOf = quantityDigits;

  protected readonly countedLineCount = computed(
    () => (this.count()?.lines ?? []).filter((l) => this.countedOf(l) !== null).length,
  );

  protected readonly differingLineCount = computed(
    () => (this.count()?.lines ?? []).filter((l) => (this.differenceOf(l) ?? 0) !== 0).length,
  );

  protected readonly canClose = computed(() => this.countedLineCount() > 0);

  protected async start(): Promise<void> {
    const vaultId = this.vaultId();
    if (vaultId === null) return;

    await this.run(
      () => this.api.startCount({ vaultId, notes: null }),
      'vaultCount.started',
      () => {
        this.recentCounts.reload();
      },
    );
  }

  protected async save(): Promise<void> {
    await this.saveTyped('vaultCount.saved');
  }

  /**
   * The one button: saves what is typed, asks, closes the sheet, and shows what it found.
   *
   * <p>Two round trips rather than one, on purpose: the close reads the figures the server holds, and
   * folding them into the close would make one request that both stores them and freezes them — with
   * no way to retry the second half if the first succeeded.</p>
   *
   * <p><b>Asked first, because a closed sheet is closed for good.</b> There is no reopening one, so a
   * tap that lands a row too early means counting the whole drawer again. The question says exactly
   * what happens and nothing more: the sheet locks, the differences are recorded, and the drawer's
   * balances stay as they are.</p>
   */
  protected async closeSheet(): Promise<void> {
    const countId = this.openCountId();
    if (countId === null) return;

    // The figures have to reach the server before the close reads them.
    if (!(await this.saveTyped(null))) return;

    this.confirm.confirmAction(() => this.api.closeCount(countId), {
      header: this.t('vaultCount.close'),
      message: this.t('vaultCount.confirmClose'),
      successMessage: this.t('vaultCount.closed'),
      acceptLabel: this.t('vaultCount.close'),
      onSuccess: () => {
        this.recentCounts.reload();
        this.showResult(countId);
      },
    });
  }

  protected showResult(countId: number): void {
    this.resultCountId.set(countId);
    this.resultVisible.set(true);
  }

  protected cancel(): void {
    this.confirm.confirmCancel(() => this.api.cancelCount(this.openCountId()!), {
      header: this.t('vaultCount.cancelCount'),
      message: this.t('vaultCount.confirmCancel'),
      successMessage: this.t('vaultCount.cancelled'),
      acceptLabel: this.t('vaultCount.cancelCount'),
      onSuccess: () => {
        this.recentCounts.reload();
      },
    });
  }

  protected onLineAdded(): void {
    this.sheet.reload();
  }

  protected openLineDialog(): void {
    this.lineDialogVisible.set(true);
  }

  /** Zero while no sheet is open — the dialog that reads it is only rendered when one is. */
  protected readonly activeCountId = computed(() => this.openCountId() ?? 0);

  private async saveTyped(successKey: string | null): Promise<boolean> {
    const countId = this.openCountId();
    const entries = Object.entries(this.typed()).map(([lineId, countedQuantity]) => ({
      lineId: Number(lineId),
      countedQuantity,
    }));

    // Nothing typed since the last save. Not an error — the seller may simply be closing a sheet they
    // filled in a minute ago.
    if (countId === null || entries.length === 0) return true;

    return this.run(
      () => this.api.recordLines(countId, { countId, entries }),
      successKey,
      () => this.sheet.reload(),
    );
  }

  private run(
    call: () => Observable<unknown>,
    successKey: string | null,
    after: () => void,
  ): Promise<boolean> {
    return runBusy(
      this.busy,
      () => lastValueFrom(call()),
      () => {
        if (successKey) this.toast.success(this.t(successKey));
        after();
      },
    );
  }
}
