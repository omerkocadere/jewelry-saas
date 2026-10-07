import { DatePipe } from '@angular/common';
import { Component, computed, inject, linkedSignal, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { InvoicingMode, TenantInvoicingDto, TenantSearchDto } from '@core/api/models';
import { TenantInvoicingService } from '@core/api/tenant-invoicing/tenant-invoicing.service';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper, runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, EntityAutocomplete, LoadError } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom, tap, type Observable } from 'rxjs';
import { PayFlexAccountDialog } from './payflex-account-dialog/payflex-account-dialog';
import { sellingWays } from './selling-ways';

/**
 * A tenant's invoicing, set by the platform: where its invoices go (the demo, PayFlex's test environment,
 * live) and the PayFlex account behind them. The customer never sees either — the account is the tenant's
 * own at PayFlex, opened through Innova and handed to us, and whether its invoices are real is not the
 * tenant's to decide. The owner keeps the rule, the seller, the carrier and the automatic run.
 *
 * <p>The tenant is picked here, or handed in by the list's row action ({@link tenant}). Every change
 * answers with the invoicing as the server now has it, and the screen takes that as its own: what the server
 * kept is what is shown, never what was typed at it.</p>
 */
@Component({
  selector: 'app-tenant-invoicing',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    EmptyState,
    EntityAutocomplete,
    FormsModule,
    LoadError,
    Message,
    PayFlexAccountDialog,
    SelectButton,
    Skeleton,
  ],
  templateUrl: './tenant-invoicing.html',
})
export class TenantInvoicing {
  private readonly api = inject(TenantInvoicingService);
  private readonly tenants = inject(TenantsService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  /** The tenant being set up — whole, so the picker can show its name however it was chosen. */
  readonly tenant = model<TenantSearchDto | null>(null);

  protected readonly searchTenants = (query?: string): Observable<TenantSearchDto[]> =>
    this.tenants.searchTenants({ TenantName: query });

  /** Suppressed: the screen draws its own load error, with its retry. */
  private readonly resource = rxResource({
    // Nothing is fetched until a tenant is picked: `undefined`, not `null`, is what holds a resource idle.
    params: () => this.tenant()?.id,
    stream: ({ params: tenantId }) => this.api.getTenantInvoicing(tenantId, suppressErrors()),
  });

  protected readonly invoicing = valueOr(this.resource, null);
  protected readonly loadFailed = computed(() => !!this.resource.error());

  protected reload(): void {
    this.resource.reload();
  }

  /** What every command answers with: the tenant's invoicing as the server now has it. */
  protected readonly keep = (invoicing: TenantInvoicingDto) => this.resource.set(invoicing);

  /** The ways the tenant sells, for the rows that are only about a way it sells. */
  protected readonly ways = computed(() => {
    const invoicing = this.invoicing();
    return invoicing ? sellingWays(invoicing) : { counter: false, online: false };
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
   * The three modes. A PayFlex one is open only with an account for its environment — the server would
   * refuse it otherwise — and live only where this server issues real invoices.
   */
  protected readonly modeOptions = computed(() => {
    const invoicing = this.invoicing();
    const environment = invoicing?.payFlexAccount?.environment;
    return [
      { value: 'Simulation', label: this.t('tenantInvoicing.mode.Simulation'), disabled: false },
      {
        value: 'PayFlexTest',
        label: this.t('tenantInvoicing.mode.PayFlexTest'),
        disabled: environment !== 'Test',
      },
      {
        value: 'PayFlexLive',
        label: this.t('tenantInvoicing.mode.PayFlexLive'),
        disabled: !invoicing?.liveAllowed || environment !== 'Live',
      },
    ];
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
    const tenant = this.tenant();
    if (!invoicing || !tenant || mode === invoicing.mode) return;

    const previous = invoicing.mode;
    this.mode.set(mode);
    const change = () =>
      this.api.changeTenantInvoicingMode(tenant.id, { mode }).pipe(tap(this.keep));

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

  protected readonly accountOpen = signal(false);

  protected removeAccount(): void {
    const tenant = this.tenant();
    if (!tenant) return;

    this.confirm.confirmAction(
      () => this.api.removeTenantPayFlexAccount(tenant.id).pipe(tap(this.keep)),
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
