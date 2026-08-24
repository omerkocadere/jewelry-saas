import { DatePipe, DecimalPipe } from '@angular/common';
import { computed, inject, linkedSignal, signal, Component, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { lastValueFrom, type Observable } from 'rxjs';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { VaultCountDto, VaultCountLineDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { RouterLink } from '@angular/router';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { EmptyState, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { isCountedInPieces, ValuableNamer } from '@shared/valuables/valuable';
import { CountLineDialog } from '../count-line-dialog/count-line-dialog';

/**
 * Counting a drawer — the morning check and the evening close, which are the same screen because they
 * are the same operation.
 *
 * <p><b>An empty box means "not counted", never "none there".</b> A drawer carries a dozen rows and a
 * seller counts the ones that matter; the close leaves every untouched row exactly as it was. Typing
 * an explicit <code>0</code> is the other thing, and it writes the row off. The screen says so in
 * words, because the two are one keystroke apart and only one of them empties a drawer.</p>
 *
 * <p>Figures are held locally until saved rather than written per keystroke: a jeweler counts the till
 * in one go and then looks up, and a request per digit turns a shaky connection into a half-recorded
 * sheet.</p>
 */
@Component({
  selector: 'app-count-screen',
  imports: [
    DatePipe,
    DecimalPipe,
    FormsModule,
    RouterLink,
    ButtonDirective,
    FloatLabel,
    InputNumber,
    Message,
    Select,
    Skeleton,
    EmptyState,
    PageHeader,
    CountLineDialog,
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
      .filter((v) => v.isAssigned)
      .map((v) => ({ value: v.id, label: v.code ? `${v.name} (${v.code})` : v.name })),
  );

  protected readonly vaultId = linkedSignal<{ value: number; label: string }[], number | null>({
    source: this.vaultOptions,
    // Pre-selected when there is only one, which is the common case at a counter — a picker with one
    // option is a tap that teaches nothing.
    computation: (options, previous) =>
      previous?.value ?? (options.length === 1 ? options[0].value : null),
  });

  /**
   * The sheet already open on this drawer, if any. A drawer has at most one, guaranteed by a filtered
   * unique index — so "the open one" is a well-defined thing to ask for.
   */
  private readonly openSheet = rxResource({
    params: () => (this.vaultId() === null ? undefined : { vaultId: this.vaultId()! }),
    stream: ({ params }) =>
      this.api.getCounts({ VaultId: params.vaultId, Status: 'Open', PageNumber: 1, PageSize: 1 }),
  });

  private readonly openCountId = computed(() =>
    this.openSheet.hasValue() ? (this.openSheet.value().items?.[0]?.id ?? null) : null,
  );

  private readonly sheet = rxResource({
    params: () => (this.openCountId() === null ? undefined : { id: this.openCountId()! }),
    stream: ({ params }) => this.api.getCount(params.id),
  });

  protected readonly count = computed<VaultCountDto | undefined>(() => this.sheet.value());

  protected readonly isLoading = computed(
    () => this.options.isLoading() || this.openSheet.isLoading(),
  );

  protected readonly hasOpenCount = computed(() => this.openCountId() !== null);

  /** Recently closed sheets on this drawer — what a manager opens this screen to check. */
  private readonly history = rxResource({
    params: () => (this.vaultId() === null ? undefined : { vaultId: this.vaultId()! }),
    stream: ({ params }) =>
      this.api.getCounts({ VaultId: params.vaultId, PageNumber: 1, PageSize: 10 }),
  });

  protected readonly pastCounts = computed(() =>
    (this.history.hasValue() ? (this.history.value().items ?? []) : []).filter(
      (c) => c.status !== 'Open',
    ),
  );

  /**
   * What the seller has typed, by line id — held here rather than written straight to the server.
   * Cleared whenever the sheet reloads, so a saved figure is read back from the server rather than
   * kept as a local copy free to drift from it.
   */
  protected readonly typed = linkedSignal<VaultCountDto | undefined, Record<number, number | null>>(
    {
      source: this.count,
      computation: () => ({}),
    },
  );

  protected readonly busy = signal(false);
  protected readonly lineDialogVisible = signal(false);

  /** The figure a row shows: what was typed if anything, else what the server holds. */
  protected countedOf(line: VaultCountLineDto): number | null {
    const typed = this.typed();

    return line.id in typed ? typed[line.id] : line.countedQuantity;
  }

  protected setCounted(line: VaultCountLineDto, value: number | null): void {
    this.typed.update((current) => ({ ...current, [line.id]: value }));
  }

  /**
   * What this row would move, or null when it was not counted.
   *
   * Against the sheet's frozen expectation, which is what the seller in front of it is comparing to.
   * The close computes its own figure against the live balance — a sale can settle mid-count — so
   * this is a reading aid, not the adjustment.
   */
  protected differenceOf(line: VaultCountLineDto): number | null {
    const counted = this.countedOf(line);

    return counted === null ? null : counted - line.expectedQuantity;
  }

  protected fractionDigitsOf(line: VaultCountLineDto): number {
    return isCountedInPieces(line.asset.kind) ? 0 : 2;
  }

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
        this.openSheet.reload();
        this.history.reload();
      },
    );
  }

  protected async save(): Promise<void> {
    await this.saveTyped('vaultCount.saved');
  }

  /**
   * Saves first, then closes. Two round trips rather than one, on purpose: the close endpoint settles
   * against what the server holds, and folding the figures into it would make one request that both
   * records and spends them — with no way to retry the second half if the first succeeded.
   */
  private confirmClose(): void {
    this.confirm.confirmAction(
      () => this.api.closeCount(this.openCountId()!, { countId: this.openCountId()!, notes: null }),
      {
        header: this.t('vaultCount.close'),
        message: this.t('vaultCount.confirmClose', { count: this.differingLineCount() }),
        successMessage: this.t('vaultCount.closed'),
        acceptLabel: this.t('vaultCount.close'),
        onSuccess: () => {
          this.openSheet.reload();
          this.history.reload();
        },
      },
    );
  }

  /** The one button. Saves what is typed, then asks before settling the drawer. */
  protected async closeSheet(): Promise<void> {
    // The figures have to reach the server before the close settles against them.
    const saved = await this.saveTyped(null);
    if (saved) this.confirmClose();
  }

  protected cancel(): void {
    this.confirm.confirmAction(() => this.api.cancelCount(this.openCountId()!), {
      header: this.t('vaultCount.cancel'),
      message: this.t('vaultCount.confirmCancel'),
      successMessage: this.t('vaultCount.cancelled'),
      acceptLabel: this.t('vaultCount.cancel'),
      acceptSeverity: 'danger',
      onSuccess: () => {
        this.openSheet.reload();
        this.history.reload();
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

  /**
   * A command, so `lastValueFrom` and never a resource: a resource aborts its in-flight load when its
   * injection context dies, and a navigation mid-save would cancel the write with the drawer left in
   * a state nobody can see.
   */
  private async run(
    call: () => Observable<unknown>,
    successKey: string | null,
    after: () => void,
  ): Promise<boolean> {
    this.busy.set(true);

    try {
      await lastValueFrom(call());
      if (successKey) this.toast.success(this.t(successKey));
      after();
      return true;
    } catch {
      // Swallowed on purpose: the error toast is the interceptor's job, and an unhandled rejection
      // out of a (click) handler reaches nothing that would show it.
      return false;
    } finally {
      // Re-enabled on the failing path too, or a 409 leaves the screen permanently disabled.
      this.busy.set(false);
    }
  }
}
