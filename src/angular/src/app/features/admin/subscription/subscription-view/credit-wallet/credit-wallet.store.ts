import { computed, inject, signal, Service, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { AiStudioCreditsService } from '@core/api/ai-studio-credits/ai-studio-credits.service';
import type { CreditPackageDto } from '@core/api/models';
import { SessionStore } from '@core/state';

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
@Service({ autoProvided: false })
export class CreditWalletStore {
  private readonly client = inject(AiStudioCreditsService);
  private readonly sessionStore = inject(SessionStore);

  /**
   * The host's tenant signal, wired once by {@link connectTenant} and read through from then on.
   *
   * Not a writable `tenantId` the host pushes into: that made the host mirror one signal into
   * another every time its input changed, which is the shape Angular asks you to replace with a
   * derivation — *"If you find yourself copying data from one signal to another with an effect…
   * use `computed()` or `linkedSignal()` instead."* Routing it through an RxJS subscription
   * instead of an `effect` changes the machinery, not the anti-pattern. Connecting the signal
   * itself is the same move `TableState.connectSource({ criteria })` makes elsewhere in this app.
   */
  private readonly tenantSource = signal<Signal<number | undefined> | null>(null);

  /** Call once from the host's field initializer or constructor, passing its `tenantId` input. */
  connectTenant(source: Signal<number | undefined>): void {
    this.tenantSource.set(source);
  }

  /** Undefined ⇒ not connected yet, or a SuperAdmin with no tenant selected — both ask nothing. */
  readonly tenantId = computed(() => this.tenantSource()?.());

  // SuperAdmin without a selected tenant cannot query; a TenantAdmin always resolves to 0 (own tenant).
  readonly resolvedTenantId = computed(() =>
    this.sessionStore.isSuperAdmin() ? this.tenantId() : 0,
  );

  /**
   * Whether this session has a wallet to read. Credits buy AI Studio renders, and AI Studio is part of
   * the counter — the `Core` module — whose endpoints refuse a plan without it. A tenant that bought only
   * the online orders has no wallet, and asking would only collect 403s. Always true for a SuperAdmin,
   * who passes the module gate and may be looking at any tenant's wallet.
   */
  readonly available = computed(() => this.sessionStore.canUseModule('Core'));

  // undefined ⇒ SuperAdmin with no tenant picked, or no wallet on this plan: stay idle, ask nothing.
  private readonly balanceResource = rxResource({
    params: () => (this.available() ? this.resolvedTenantId() : undefined),
    stream: ({ params: tenantId }) => this.client.getBalance(tenantId),
  });

  // hasValue() guard: reading value() of an errored resource THROWS (ResourceValueError).
  readonly balance = computed(() =>
    this.balanceResource.hasValue() ? this.balanceResource.value() : null,
  );
  readonly balanceLoading = computed(() => this.balanceResource.isLoading());

  reload(): void {
    this.balanceResource.reload();
  }

  /**
   * The credit package catalog — read by both the price list ({@link CreditPackages}, shown to
   * non-SuperAdmins) and the SuperAdmin top-up dropdown ({@link CreditWallet}). One owner so the
   * same screen never fires `getPackages` twice (frontend.md § "Lookup data has one owner").
   *
   * Global, not tenant-scoped, so unlike {@link balance} its only gate is {@link available}.
   */
  private readonly packagesResource = rxResource({
    params: () => (this.available() ? true : undefined),
    stream: () => this.client.getPackages({ activeOnly: true }),
  });

  // hasValue() guard: reading value() of an errored resource THROWS (ResourceValueError) and this computed
  // is read during template render — see ai-studio.store.ts's scenes/channels for the same pattern.
  readonly packages = computed<CreditPackageDto[]>(() =>
    this.packagesResource.hasValue() ? this.packagesResource.value() : [],
  );
}
