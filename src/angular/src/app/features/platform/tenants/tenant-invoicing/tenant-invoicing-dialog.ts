import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { InvoicingMode, TenantInvoicingDto } from '@core/api/models';
import { TenantInvoicingService } from '@core/api/tenant-invoicing/tenant-invoicing.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper, runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { AppDialog, LoadError } from '@shared/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom, tap, type Observable } from 'rxjs';
import { PayFlexAccountDialog } from './payflex-account-dialog/payflex-account-dialog';
import { sellingWays } from './selling-ways';

/** Where a tenant's invoices can go, in the order the control offers them: least real first. */
const MODES: readonly InvoicingMode[] = ['Simulation', 'PayFlexTest', 'PayFlexLive'];

/**
 * A tenant's invoicing, set by the platform: where its invoices go (the demo, PayFlex's test environment,
 * live) and the PayFlex account behind them. The customer never sees either — the account is the tenant's
 * own at PayFlex, opened through Innova and handed to us, and whether its invoices are real is not the
 * tenant's to decide. The owner keeps the rule, the seller, the carrier and the automatic run.
 *
 * <p>A dialog over the tenants list, opened by a row's action like the list's other dialogs. The list mounts it
 * for one tenant and drops it once it has closed, so each opening reads the tenant afresh: the readiness shown
 * below depends on what the owner has saved since. Every change answers with the invoicing as the server now
 * has it, and the dialog takes that as its own: what the server kept is what is shown, never what was typed at
 * it.</p>
 */
@Component({
  selector: 'app-tenant-invoicing-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    DatePipe,
    FormsModule,
    LoadError,
    Message,
    PayFlexAccountDialog,
    SelectButton,
    Skeleton,
  ],
  templateUrl: './tenant-invoicing-dialog.html',
})
export class TenantInvoicingDialog {
  private readonly api = inject(TenantInvoicingService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly tenantId = input.required<number>();
  readonly tenantName = input.required<string>();

  /** The panel has finished animating out — the moment the list may let go of the tenant. */
  readonly closed = output<void>();

  /** Suppressed: the dialog draws its own load error, with its retry. */
  private readonly resource = rxResource({
    params: () => this.tenantId(),
    stream: ({ params: tenantId }) => this.api.getTenantInvoicing(tenantId, suppressErrors()),
  });

  protected readonly invoicing = valueOr(this.resource, null);
  protected readonly loadFailed = computed(() => !!this.resource.error());

  protected reload(): void {
    this.resource.reload();
  }

  /** What every command answers with: the tenant's invoicing as the server now has it. */
  protected readonly keep = (invoicing: TenantInvoicingDto) => this.resource.set(invoicing);

  /**
   * Whether an invoice can go out as things stand, one row for each way the tenant sells — a way it
   * does not sell by has no row, since its readiness is no concern of this tenant's. The answer is the
   * server's own (`canIssueCounter` / `canIssueOnline`); nothing here works it out.
   */
  protected readonly readiness = computed(() => {
    const invoicing = this.invoicing();
    if (!invoicing) return [];

    const ways = sellingWays(invoicing);
    return [
      ...(ways.counter ? [{ way: 'counter' as const, ready: invoicing.canIssueCounter }] : []),
      ...(ways.online ? [{ way: 'online' as const, ready: invoicing.canIssueOnline }] : []),
    ];
  });

  /**
   * The ways the tenant really sells that the saved account cannot number an e-Arşiv for. The server takes
   * an account with one e-Arşiv prefix — a tenant may only invoice one way through PayFlex — so one that sells
   * both ways can be saved with one the other cannot be invoiced by.
   */
  protected readonly unnumbered = computed<readonly ('counter' | 'online')[]>(() => {
    const invoicing = this.invoicing();
    const account = invoicing?.payFlexAccount;
    if (!invoicing || !account) return [];

    return [
      ...(invoicing.sellsAtCounter && !account.counterEArchivePrefix ? (['counter'] as const) : []),
      ...(invoicing.sellsOnline && !account.onlineEArchivePrefix ? (['online'] as const) : []),
    ];
  });

  // ── where invoices go ────────────────────────────────────────────────────

  /**
   * The three modes, each open while a change to it would be accepted — `selectableModes`, the answer
   * the server gives ahead of the tap: the demo always, a PayFlex mode with an account for its
   * environment, live only where this server issues real invoices. Which of those hold is not worked
   * out here again from the account and the server's switch.
   *
   * <p>The mode the tenant is in may itself be closed — a live tenant on a server that issues no live
   * invoices. It stays the one shown as picked; it only cannot be picked afresh.</p>
   */
  protected readonly modeOptions = computed(() => {
    const selectable = this.invoicing()?.selectableModes ?? [];

    return labelledOptions(this.t, MODES, 'tenantInvoicing.mode').map((option) => ({
      ...option,
      disabled: !selectable.includes(option.value),
    }));
  });

  /** The control's value: moved at once, put back if the admin thinks again or the server refuses. */
  protected readonly mode = linkedSignal<InvoicingMode>(
    () => this.invoicing()?.mode ?? 'Simulation',
  );
  protected readonly changingMode = signal(false);

  /**
   * At once — unless the tenant has automatic invoicing on, which a new mode switches off: that is asked
   * first, or the tenant's orders would quietly stop being invoiced.
   */
  protected changeMode(mode: InvoicingMode): void {
    const invoicing = this.invoicing();
    if (!invoicing || mode === invoicing.mode) return;

    const previous = invoicing.mode;
    this.mode.set(mode);
    const change = () =>
      this.api.changeTenantInvoicingMode(this.tenantId(), { mode }).pipe(tap(this.keep));

    if (!invoicing.autoIssueEnabled) {
      void this.applyMode(change, mode, previous);
      return;
    }

    this.confirm.confirmAction(change, {
      header: this.t('tenantInvoicing.mode.autoOff.title'),
      message: this.t('tenantInvoicing.mode.autoOff.message'),
      successMessage: this.t(`tenantInvoicing.mode.changed.${mode}`),
      severity: 'warn',
      acceptLabel: this.t('tenantInvoicing.mode.autoOff.accept'),
      acceptIcon: 'pi pi-arrow-right-arrow-left',
      onDismiss: () => this.mode.set(previous),
    });
  }

  private async applyMode(
    change: () => Observable<TenantInvoicingDto>,
    mode: InvoicingMode,
    previous: InvoicingMode,
  ): Promise<void> {
    const applied = await runBusy(
      this.changingMode,
      () => lastValueFrom(change()),
      () => this.toast.success(this.t(`tenantInvoicing.mode.changed.${mode}`)),
    );
    // Refused, and reported by the global interceptor: the control goes back to what the tenant still has.
    if (!applied) this.mode.set(previous);
  }

  // ── the PayFlex account ──────────────────────────────────────────────────

  /** The account's own dialog, above this one. */
  protected readonly accountOpen = signal(false);

  protected removeAccount(): void {
    this.confirm.confirmAction(
      () => this.api.removeTenantPayFlexAccount(this.tenantId()).pipe(tap(this.keep)),
      {
        header: this.t('tenantInvoicing.payflex.remove.title'),
        message: this.t('tenantInvoicing.payflex.remove.message'),
        successMessage: this.t('tenantInvoicing.payflex.remove.success'),
        severity: 'error',
        acceptLabel: this.t('common.remove'),
        acceptIcon: 'pi pi-times-circle',
        acceptSeverity: 'danger',
      },
    );
  }
}
