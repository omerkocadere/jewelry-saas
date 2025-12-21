import { effect, inject, Injectable, signal, untracked } from '@angular/core';
import { CategoryDto, Client, StoreDto, TenantCategorySettingDto } from '@core/api/api-client';
import { SessionStore } from '@core/state/session.store';
import { forkJoin, Observable, of, tap } from 'rxjs';

/**
 * Centralized service for managing reference/lookup data with caching.
 * Handles categories, stores, and other static/semi-static data.
 *
 * **Non-blocking Preload**: Data starts loading in APP_INITIALIZER (background).
 * **Reactive Login**: Automatically preloads protected data when user logs in.
 * **Caching**: Data is cached in memory until clearCache() is called.
 * **Usage**: Read signals directly - check loading state if needed.
 */
@Injectable({ providedIn: 'root' })
export class LookupDataService {
  private readonly api = inject(Client);
  private readonly sessionStore = inject(SessionStore);

  // Categories state
  private readonly _categories = signal<CategoryDto[]>([]);
  private readonly _categoriesLoading = signal(false);

  // Stores state
  private readonly _stores = signal<StoreDto[]>([]);
  private readonly _storesLoading = signal(false);

  // Tenant category settings state (profit margins)
  private readonly _tenantCategorySettings = signal<TenantCategorySettingDto[]>([]);
  private readonly _tenantCategorySettingsLoading = signal(false);

  // Public readonly signals (Angular best practice - no side effects in computed)
  readonly categories = this._categories.asReadonly();
  readonly categoriesLoading = this._categoriesLoading.asReadonly();

  readonly stores = this._stores.asReadonly();
  readonly storesLoading = this._storesLoading.asReadonly();

  readonly tenantCategorySettings = this._tenantCategorySettings.asReadonly();
  readonly tenantCategorySettingsLoading = this._tenantCategorySettingsLoading.asReadonly();

  constructor() {
    // ✅ Reactive preload: When user logs in, automatically load protected data
    // Effect watches isAuthenticated() signal and triggers preload when true
    //
    // WHY untracked()?
    // preloadAll() → loadStores() → _storesLoading.set(true)
    // Without untracked(), signal mutations inside subscribe() would re-trigger effect → INFINITE LOOP!
    //
    // Cache prevents duplicate HTTP calls:
    // - Session restore: effect triggers → cache hit → returns of(data) → no HTTP
    // - Fresh login: effect triggers → cache miss → HTTP call → cache filled
    effect(() => {
      if (this.sessionStore.isAuthenticated()) {
        untracked(() => {
          this.preloadAll().subscribe();
        });
      }
    });
  }

  /**
   * Load categories from API. Uses cache if already loaded.
   * Normally called via APP_INITIALIZER - manual call not needed.
   * @param forceRefresh - Bypass cache and reload from API
   */
  loadCategories(forceRefresh = false): Observable<CategoryDto[]> {
    // Return cached data if available
    if (!forceRefresh && this._categories().length > 0) {
      return of(this._categories());
    }

    this._categoriesLoading.set(true);

    return this.api.getCategories().pipe(
      tap({
        next: (data) => {
          this._categories.set(data);
          this._categoriesLoading.set(false);
        },
        error: () => {
          this._categoriesLoading.set(false);
        },
      })
    );
  }

  /**
   * Load stores from API. Uses cache if already loaded.
   * Normally called via APP_INITIALIZER - manual call not needed.
   * @param forceRefresh - Bypass cache and reload from API
   */
  loadStores(forceRefresh = false): Observable<StoreDto[]> {
    // Return cached data if available
    if (!forceRefresh && this._stores().length > 0) {
      return of(this._stores());
    }

    this._storesLoading.set(true);

    return this.api.getStores().pipe(
      tap({
        next: (data) => {
          this._stores.set(data);
          this._storesLoading.set(false);
        },
        error: () => {
          this._storesLoading.set(false);
        },
      })
    );
  }

  /**
   * Load tenant-specific category profit margin settings from API.
   * Uses cache if already loaded. Normally called via APP_INITIALIZER.
   * @param forceRefresh - Bypass cache and reload from API
   */
  loadTenantCategorySettings(forceRefresh = false): Observable<TenantCategorySettingDto[]> {
    // Return cached data if available
    if (!forceRefresh && this._tenantCategorySettings().length > 0) {
      return of(this._tenantCategorySettings());
    }

    this._tenantCategorySettingsLoading.set(true);

    return this.api.getTenantCategorySettings().pipe(
      tap({
        next: (data) => {
          this._tenantCategorySettings.set(data);
          this._tenantCategorySettingsLoading.set(false);
        },
        error: () => {
          this._tenantCategorySettingsLoading.set(false);
        },
      })
    );
  }

  /**
   * Preload all reference data in background.
   * Called automatically in APP_INITIALIZER (non-blocking).
   */
  preloadAll(): Observable<{
    categories: CategoryDto[];
    stores: StoreDto[];
    tenantCategorySettings: TenantCategorySettingDto[];
  }> {
    return forkJoin({
      categories: this.loadCategories(),
      stores: this.loadStores(),
      tenantCategorySettings: this.loadTenantCategorySettings(),
    });
  }

  /**
   * Clear all cached data. Useful for logout or data refresh scenarios.
   */
  clearCache() {
    this._categories.set([]);
    this._stores.set([]);
    this._tenantCategorySettings.set([]);
  }

  /**
   * Get category by ID from cache
   */
  getCategoryById(id: number): CategoryDto | undefined {
    return this._categories().find((c) => c.id === id);
  }

  /**
   * Get store by ID from cache
   */
  getStoreById(id: number): StoreDto | undefined {
    return this._stores().find((s) => s.id === id);
  }

  /**
   * Get tenant-specific profit margin for a category.
   * Returns null if no tenant override exists (use category default instead).
   */
  getTenantCategoryMargin(categoryId: number): number | null {
    const setting = this._tenantCategorySettings().find((s) => s.categoryId === categoryId);
    return setting?.profitMargin ?? null;
  }
}
