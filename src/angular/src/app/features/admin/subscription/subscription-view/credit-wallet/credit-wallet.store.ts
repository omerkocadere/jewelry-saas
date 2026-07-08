import { computed, inject, Injectable, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { AiStudioCreditsClient } from '@core/api/api-client';
import { SessionStore } from '@core/state';
import { of } from 'rxjs';

/**
 * Component-scoped store for a single tenant's AI Studio credit wallet.
 *
 * Provided at the subscription-view level so the Overview balance card and the AI+ tab
 * (purchase form + ledger) share one source of truth: a purchase recorded in the AI+ tab
 * instantly refreshes the Overview balance.
 *
 * Tenant resolution mirrors the subscription view: SuperAdmin sets an explicit tenant id;
 * a TenantAdmin uses 0, which the backend resolves to their own tenant from auth claims.
 */
@Injectable()
export class CreditWalletStore {
  private readonly client = inject(AiStudioCreditsClient);
  private readonly sessionStore = inject(SessionStore);

  /** Set by the host component from its tenantId input. Undefined ⇒ SuperAdmin with no tenant selected. */
  readonly tenantId = signal<number | undefined>(undefined);

  // SuperAdmin without a selected tenant cannot query; a TenantAdmin always resolves to 0 (own tenant).
  readonly resolvedTenantId = computed(() =>
    this.sessionStore.isSuperAdmin() ? this.tenantId() : 0,
  );

  private readonly balanceResource = rxResource({
    params: () => ({ tenantId: this.resolvedTenantId() }),
    stream: ({ params }) =>
      params.tenantId == null ? of(null) : this.client.getBalance(params.tenantId),
  });

  // hasValue() guard: reading value() of an errored resource THROWS (ResourceValueError).
  readonly balance = computed(() => (this.balanceResource.hasValue() ? this.balanceResource.value() : null));
  readonly balanceLoading = computed(() => this.balanceResource.isLoading());

  reload(): void {
    this.balanceResource.reload();
  }
}
