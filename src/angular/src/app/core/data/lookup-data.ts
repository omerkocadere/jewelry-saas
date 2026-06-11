import { computed, inject, Injectable, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import {
  CategoryDto,
  PricingMode,
  ProductsClient,
  SettingsClient,
  StoreDto,
  StoresClient,
  TenantCategorySettingsClient,
  UserProfileDto,
  UserSearchDto,
  UsersClient,
  type DisplayCurrency,
} from '@core/api/api-client';
import { SessionStore } from '@core/state/session.store';
import { TranslocoService } from '@jsverse/transloco';
import { map, of } from 'rxjs';

/**
 * Centralized service for managing reference/lookup data.
 * Uses rxResource (Angular v21) for reactive data loading.
 *
 * **Reactive Loading**: Data loads automatically when user authenticates.
 * **Built-in Caching**: rxResource caches values until params change.
 * **Usage**: Read computed signals directly - check loading state if needed.
 */
@Injectable({ providedIn: 'root' })
export class LookupData {
  private readonly productsClient = inject(ProductsClient);
  private readonly storesClient = inject(StoresClient);
  private readonly settingsClient = inject(SettingsClient);
  private readonly tenantCategorySettingsClient = inject(TenantCategorySettingsClient);
  private readonly usersClient = inject(UsersClient);
  private readonly sessionStore = inject(SessionStore);
  private readonly translocoService = inject(TranslocoService);

  // Tracks active language — categories must reload when language changes (they're localized server-side)
  private readonly activeLang = toSignal(this.translocoService.langChanges$, {
    initialValue: this.translocoService.getActiveLang(),
  });

  // Refresh trigger for manual reloads
  private readonly refreshTrigger = signal(0);

  // rxResource for categories - reloads when authenticated or language changes (server-side localization).
  // userId is included so all resources automatically refetch when impersonation starts or ends
  // (isAuthenticated stays true during impersonation, so it alone is not a sufficient trigger).
  private readonly categoriesResource = rxResource({
    params: () => ({
      isAuth: this.sessionStore.isAuthenticated(),
      userId: this.sessionStore.user()?.id,
      refresh: this.refreshTrigger(),
      lang: this.activeLang(),
    }),
    stream: ({ params }) => {
      if (!params.isAuth) {
        return of([]);
      }
      return this.productsClient.getCategories();
    },
  });

  // rxResource for stores - loads when authenticated.
  // userId causes a refetch when impersonation changes identity, ensuring the new
  // tenant-scoped store list replaces the previous one immediately.
  private readonly storesResource = rxResource({
    params: () => ({
      isAuth: this.sessionStore.isAuthenticated(),
      userId: this.sessionStore.user()?.id,
      refresh: this.refreshTrigger(),
    }),
    stream: ({ params }) => {
      if (!params.isAuth) {
        return of([]);
      }
      return this.storesClient.getStores();
    },
  });

  // rxResource for tenant settings (currency, label defaults) - loads when authenticated
  private readonly tenantSettingsResource = rxResource({
    params: () => ({
      isAuth: this.sessionStore.isAuthenticated(),
      userId: this.sessionStore.user()?.id,
      refresh: this.refreshTrigger(),
    }),
    stream: ({ params }) => {
      if (!params.isAuth) {
        return of(null);
      }
      return this.settingsClient.getSettings();
    },
  });

  // rxResource for users - loads when authenticated.
  // Only roles with store-management capability preload tenant users.
  // SuperAdmin uses on-demand search/autocomplete instead of eager prefetch.
  private readonly usersResource = rxResource({
    params: () => ({
      isAuth: this.sessionStore.isAuthenticated(),
      userId: this.sessionStore.user()?.id,
      canManageStore: this.sessionStore.canManageStore(),
      refresh: this.refreshTrigger(),
    }),
    stream: ({ params }) => {
      if (!params.isAuth) {
        return of<UserSearchDto[]>([]);
      }

      if (params.canManageStore) {
        return this.usersClient
          .getUsersByTenant(0)
          .pipe(
            map((users: UserProfileDto[]) =>
              users.map((u) => ({ id: u.id, fullName: u.fullName })),
            ),
          );
      }

      return of<UserSearchDto[]>([]);
    },
  });

  // rxResource for tenant category settings - loads when authenticated AND user is admin
  // Backend requires TenantAdminOrSuperAdmin policy.
  private readonly tenantCategorySettingsResource = rxResource({
    params: () => ({
      isAdmin: this.sessionStore.isAnyAdmin(),
      userId: this.sessionStore.user()?.id,
      refresh: this.refreshTrigger(),
    }),
    stream: ({ params }) => {
      if (!params.isAdmin) {
        return of([]);
      }
      return this.tenantCategorySettingsClient.getTenantCategorySettings();
    },
  });

  // Public readonly computed signals (Angular best practice)
  readonly preferredCurrency = computed<DisplayCurrency>(
    () => this.tenantSettingsResource.value()?.preferredCurrency ?? 'TRY',
  );
  readonly allowPublicProducts = computed<boolean>(
    () => this.tenantSettingsResource.value()?.allowPublicProducts ?? true,
  );

  readonly categories = computed(() =>
    this.categoriesResource.hasValue() ? this.categoriesResource.value() : [],
  );
  readonly categoriesLoading = computed(() => this.categoriesResource.isLoading());

  readonly stores = computed(() =>
    this.storesResource.hasValue() ? this.storesResource.value() : [],
  );
  readonly storesLoading = computed(() => this.storesResource.isLoading());

  readonly users = computed(() =>
    this.usersResource.hasValue() ? this.usersResource.value() : [],
  );
  readonly usersLoading = computed(() => this.usersResource.isLoading());

  readonly tenantCategorySettings = computed(() =>
    this.tenantCategorySettingsResource.hasValue()
      ? this.tenantCategorySettingsResource.value()
      : [],
  );
  readonly tenantCategorySettingsLoading = computed(() =>
    this.tenantCategorySettingsResource.isLoading(),
  );

  /**
   * Force refresh all lookup data.
   * Triggers rxResource to reload by incrementing refresh signal.
   */
  refresh(): void {
    this.refreshTrigger.update((v) => v + 1);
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
