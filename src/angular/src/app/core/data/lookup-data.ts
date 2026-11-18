import { computed, inject, Service, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import type {
  CategoryDto,
  DisplayCurrency,
  PricingMode,
  StoreDto,
  TenantSettingsDto,
  UserProfileDto,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SettingsService } from '@core/api/settings/settings.service';
import { StoresService } from '@core/api/stores/stores.service';
import { TenantCategorySettingsService } from '@core/api/tenant-category-settings/tenant-category-settings.service';
import { UsersService } from '@core/api/users/users.service';
import { SessionStore } from '@core/state/session.store';
import { TranslocoService } from '@jsverse/transloco';

/**
 * Centralized service for managing reference/lookup data.
 * Uses rxResource for reactive data loading.
 *
 * **Reactive Loading**: Data loads automatically when user authenticates.
 * **Built-in Caching**: rxResource caches values until params change.
 * **Usage**: Read computed signals directly - check loading state if needed.
 */
@Service()
export class LookupData {
  private readonly productsClient = inject(ProductsService);
  private readonly storesClient = inject(StoresService);
  private readonly settingsClient = inject(SettingsService);
  private readonly tenantCategorySettingsClient = inject(TenantCategorySettingsService);
  private readonly usersClient = inject(UsersService);
  private readonly sessionStore = inject(SessionStore);
  private readonly translocoService = inject(TranslocoService);

  // Tracks active language — categories must reload when language changes (they're localized server-side)
  private readonly activeLang = toSignal(this.translocoService.langChanges$, {
    initialValue: this.translocoService.getActiveLang(),
  });

  // Refresh trigger for manual reloads
  private readonly refreshTrigger = signal(0);

  /**
   * The id, not `user()`. `setUser` writes a fresh profile object on every `getProfile`, so reading
   * the profile in `params` would reload all five lookups on each one — after saving your own name,
   * and in every other tab on a cross-tab broadcast. A `computed` holding a number does not.
   */
  readonly #userId = computed(() => this.sessionStore.user()?.id);

  /**
   * Params shared by every lookup below. `userId` is here so they all refetch when impersonation
   * starts or ends — `isAuthenticated()` stays true across that switch. Each gate stays at its own
   * call site, because only `undefined` params leave a resource idle.
   */
  #shared() {
    return { userId: this.#userId(), refresh: this.refreshTrigger() };
  }

  /**
   * Categories, settings and margins belong to the counter — the `Core` module — and its endpoints
   * refuse a plan without it. A tenant that bought only the online orders would otherwise start every
   * session on three 403s, each one an error toast. Stores and users are the account's, open on
   * every plan.
   */
  readonly #counter = computed(
    () => this.sessionStore.isAuthenticated() && this.sessionStore.canUseModule('Core'),
  );

  // Categories are localized server-side, so they also reload when the language changes.
  private readonly categoriesResource = rxResource({
    params: () => (this.#counter() ? { ...this.#shared(), lang: this.activeLang() } : undefined),
    stream: () => this.productsClient.getCategories(),
  });

  private readonly storesResource = rxResource({
    params: () => (this.sessionStore.isAuthenticated() ? this.#shared() : undefined),
    stream: () => this.storesClient.getStores(),
  });

  // Tenant settings: currency, label defaults.
  private readonly tenantSettingsResource = rxResource({
    params: () => (this.#counter() ? this.#shared() : undefined),
    stream: () => this.settingsClient.getSettings(),
  });

  // Only roles with store-management capability preload tenant users.
  // SuperAdmin uses on-demand search/autocomplete instead of eager prefetch.
  private readonly usersResource = rxResource({
    params: () =>
      this.sessionStore.isAuthenticated() && this.sessionStore.canManageStore()
        ? this.#shared()
        : undefined,
    // includeDeleted, because this list is what every "filter by user" dropdown reads, and a leaver
    // who entered half the catalogue has to stay selectable. The one consumer that wants live
    // accounts only — the user-management grid, whose rows offer Edit and Reset password — filters
    // them out itself. A second resource would just be the same GET twice.
    stream: () => this.usersClient.getUsersByTenant(0, { includeDeleted: true }),
  });

  // Backend requires the TenantAdminOrSuperAdmin policy, so non-admins never ask.
  private readonly tenantCategorySettingsResource = rxResource({
    params: () => (this.sessionStore.isAnyAdmin() && this.#counter() ? this.#shared() : undefined),
    stream: () => this.tenantCategorySettingsClient.getTenantCategorySettings(),
  });

  // `hasValue()` guard on every read: `value()` throws on an errored resource. It is also a type
  // predicate, which is why each one names its resource directly instead of going through a shared
  // helper — passing the resource as an argument loses the narrowing and needs a cast.

  /** The tenant's settings row — currency, public-product toggle, label defaults. */
  readonly tenantSettings = computed(() =>
    this.tenantSettingsResource.hasValue() ? this.tenantSettingsResource.value() : null,
  );
  readonly categories = computed(() =>
    this.categoriesResource.hasValue() ? this.categoriesResource.value() : [],
  );
  readonly stores = computed(() =>
    this.storesResource.hasValue() ? this.storesResource.value() : [],
  );
  /**
   * The tenant's users, whole — **including soft-deleted accounts**, each flagged `isDeleted`.
   * Filter dropdowns want them (see the resource above); anything that acts on a user must not.
   *
   * This used to be narrowed to `{ id, fullName }` here, which bought nothing — the endpoint sends
   * the full profile either way — and cost the user-management screen a second identical GET for the
   * rest of each row.
   */
  readonly users = computed<UserProfileDto[]>(() =>
    this.usersResource.hasValue() ? this.usersResource.value() : [],
  );
  readonly tenantCategorySettings = computed(() =>
    this.tenantCategorySettingsResource.hasValue()
      ? this.tenantCategorySettingsResource.value()
      : [],
  );

  // `isLoading` is already a signal — aliased, not re-wrapped in a computed.
  readonly tenantSettingsLoading = this.tenantSettingsResource.isLoading;
  readonly categoriesLoading = this.categoriesResource.isLoading;
  readonly storesLoading = this.storesResource.isLoading;
  readonly usersLoading = this.usersResource.isLoading;
  readonly tenantCategorySettingsLoading = this.tenantCategorySettingsResource.isLoading;

  readonly preferredCurrency = computed<DisplayCurrency>(
    () => this.tenantSettings()?.preferredCurrency ?? 'TRY',
  );
  readonly allowPublicProducts = computed<boolean>(
    () => this.tenantSettings()?.allowPublicProducts ?? true,
  );
  /** Whether the tenant's price screens show kurlar — off until the owner accepts the legal notice. */
  readonly showCurrenciesOnPriceScreens = computed<boolean>(
    () => this.tenantSettings()?.showCurrenciesOnPriceScreens ?? false,
  );

  /**
   * Force refresh all lookup data.
   * Triggers rxResource to reload by incrementing refresh signal.
   */
  refresh(): void {
    this.refreshTrigger.update((v) => v + 1);
  }

  /**
   * Reload the user list alone, after a screen creates, edits or deletes one. `refresh()` would
   * refetch all five lookups for a change that touched exactly this one.
   */
  refreshUsers(): void {
    this.usersResource.reload();
  }

  /** The same, for the store list — see {@link refreshUsers}. */
  refreshStores(): void {
    this.storesResource.reload();
  }

  /**
   * Apply a partial settings save to the cached row, so callers that write one field do not have
   * to refetch the whole lookup set.
   */
  patchTenantSettings(patch: Partial<TenantSettingsDto>): void {
    if (this.tenantSettingsResource.hasValue()) {
      this.tenantSettingsResource.value.update((s) => ({ ...s, ...patch }));
    }
  }

  /**
   * Get category by ID from current data
   */
  getCategoryById(id: number): CategoryDto | undefined {
    return this.categories().find((c) => c.id === id);
  }

  /**
   * Get store by ID from current data
   */
  getStoreById(id: number): StoreDto | undefined {
    return this.stores().find((s) => s.id === id);
  }

  /**
   * Get tenant-specific profit margin for a category.
   * Returns null if no tenant override exists (use category default instead).
   */
  getTenantCategoryMargin(categoryId: number): number | null {
    const setting = this.tenantCategorySettings().find((s) => s.categoryId === categoryId);
    return setting?.profitMargin ?? null;
  }

  /**
   * Get the default pricing mode for a category from tenant settings.
   * Returns 'GramBased' if no setting exists.
   */
  getTenantCategoryDefaultPricingMode(categoryId: number): PricingMode {
    const setting = this.tenantCategorySettings().find((s) => s.categoryId === categoryId);
    return setting?.defaultPricingMode ?? 'GramBased';
  }
}
