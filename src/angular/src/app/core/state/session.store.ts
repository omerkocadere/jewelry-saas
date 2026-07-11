import { Injectable, computed, linkedSignal, signal } from '@angular/core';
import { UserProfileDto } from '@core/api/api-client';
import { AppRoles } from '@core/constants';

/**
 * Session Store - Single source of truth for authentication state
 *
 * Architecture:
 * - AuthService: Manages tokens (access/refresh)
 * - SessionStore: Manages auth state (user info, roles, permissions)
 *
 * isAuthenticated Logic:
 * - User info must be loaded (not null)
 * - Email must exist (required field from Identity API)
 *
 * UserProfileDto contains: id, email, firstName, lastName, fullName, tenantName, roles, isEmailConfirmed
 *
 * linkedSignal usage:
 * - #roles and #permissions are linkedSignals derived from #user.
 *   They automatically reset to [] whenever #user changes (login/logout/impersonation),
 *   preventing stale role/permission state. They remain independently writable via
 *   setRoles() / setPermissions() after setUser() is called.
 * - isTenantAdmin and isSuperAdmin are computed signals derived from #roles.
 *   They auto-recompute when roles change and are usable as reactive signals in templates,
 *   unlike plain method calls.
 */
@Injectable({
  providedIn: 'root',
})
export class SessionStore {
  // Private state
  readonly #user = signal<UserProfileDto | null>(null);

  /**
   * linkedSignal: automatically resets to [] whenever #user changes.
   * This prevents stale role/permission state after logout or impersonation switches.
   * setRoles() / setPermissions() can still write new values after setUser() is called.
   *
   * Uses source/computation form to make the reactive dependency on #user explicit
   * (avoids the non-idiomatic comma-expression pattern and ESLint no-sequences violations).
   */
  readonly #roles = linkedSignal<UserProfileDto | null, string[]>({
    source: this.#user,
    computation: () => [],
  });
  readonly #permissions = linkedSignal<UserProfileDto | null, string[]>({
    source: this.#user,
    computation: () => [],
  });

  // Public readonly signals
  readonly user = this.#user.asReadonly();
  readonly roles = this.#roles.asReadonly();
  readonly permissions = this.#permissions.asReadonly();

  // Computed state
  readonly isAuthenticated = computed(() => {
    const user = this.#user();
    return user !== null && !!user.email;
  });

  /**
   * Role-based computed state.
   * Auto-recomputes from #roles whenever roles change (e.g. after login or impersonation).
   * Call syntax is identical to the former methods: isTenantAdmin() / isSuperAdmin().
   * These are also reactive in templates — Angular CD tracks them as true signal reads.
   */
  readonly isTenantAdmin = computed(() => this.#roles().includes(AppRoles.TenantAdmin));
  readonly isSuperAdmin = computed(() => this.#roles().includes(AppRoles.SuperAdmin));
  readonly isStoreStaff = computed(() => this.#roles().includes(AppRoles.StoreStaff));
  readonly isStockOfficer = computed(() => this.#roles().includes(AppRoles.StockOfficer));

  /** True for TenantAdmin or SuperAdmin — used for admin-only UI guards. */
  readonly isAnyAdmin = computed(() => this.isTenantAdmin() || this.isSuperAdmin());

  /** TenantAdmin or StockOfficer — can manage store inventory, create/edit/delete products, and initiate transfers. Use canEditProduct() for store-specific checks. */
  readonly canManageStore = computed(() => this.isTenantAdmin() || this.isStockOfficer());

  /**
   * Whether the current user can edit/delete a specific product.
   * - TenantAdmin: always true
   * - StockOfficer: true only for products belonging to their own store
   * - StoreStaff / unauthenticated: always false
   */
  canEditProduct(productStoreId: number | undefined): boolean {
    return this.isAnyAdmin() || (this.isStockOfficer() && productStoreId === this.storeId());
  }

  /**
   * Whether the current user can mark a specific product as sold or available.
   * All three tenant roles can do this, but store-scoped roles only for their own store.
   * - TenantAdmin: always true
   * - StockOfficer / StoreStaff: true only for products belonging to their own store
   */
  canMarkSold(productStoreId: number | undefined): boolean {
    return (
      this.isAnyAdmin() ||
      ((this.isStockOfficer() || this.isStoreStaff()) && productStoreId === this.storeId())
    );
  }

  /**
   * Store assignment for store-scoped roles (StoreStaff, StockOfficer).
   * Null for TenantAdmin, SuperAdmin, and unauthenticated users.
   */
  readonly storeId = computed(() => (this.#user()?.['storeId'] as number | null) ?? null);

  /**
   * Modules enabled by the tenant's plan (e.g. 'Rfid', 'AiStudio') — mirrors the backend's
   * ModuleGateBehaviour truth, so menu gating can never disagree with command gating.
   * Empty for SuperAdmin (no tenant) and tenants without a plan.
   */
  readonly enabledModules = computed(() => this.#user()?.enabledModules ?? []);

  /** Whether the tenant's plan includes the given module. Backend enforces regardless — this is UX gating only. */
  hasModule(module: 'Core' | 'Rfid' | 'Ecommerce' | 'EInvoice' | 'Accounting' | 'AiStudio'): boolean {
    return this.enabledModules().includes(module);
  }

  /**
   * True when the current session is an impersonation (SuperAdmin acting as this user).
   * Derived directly from the backend profile — no client-side state management needed.
   */
  readonly isImpersonating = computed(() => this.#user()?.isImpersonating ?? false);

  /**
   * Get user initials for avatar badge
   * Returns first letter of firstName + first letter of lastName
   * Returns null if both names are empty
   */
  readonly userInitials = computed(() => {
    const user = this.#user();
    if (!user) return null;

    const first = user.firstName;
    const last = user.lastName;

    if (!first && !last) return null;

    const firstInitial = first ? first.charAt(0).toUpperCase() : '';
    const lastInitial = last ? last.charAt(0).toUpperCase() : '';

    return `${firstInitial}${lastInitial}`.trim() || null;
  });

  // State mutations
  setUser(user: UserProfileDto): void {
    this.#user.set(user);
    // #roles and #permissions automatically reset to [] via linkedSignal dependency on #user.
    // Call setRoles() and setPermissions() after this to populate the new session values.
  }

  setRoles(roles: string[]): void {
    this.#roles.set(roles);
  }

  setPermissions(permissions: string[]): void {
    this.#permissions.set(permissions);
  }

  clearSession(): void {
    // Setting #user to null cascades through linkedSignals:
    // #roles → [], #permissions → [], isTenantAdmin → false, isSuperAdmin → false
    this.#user.set(null);
  }

  // Role checks
  hasRole(role: string): boolean {
    return this.#roles().includes(role);
  }

  hasAnyRole(roles: string[]): boolean {
    const userRoles = this.#roles();
    return roles.some((role) => userRoles.includes(role));
  }

  hasAllRoles(roles: string[]): boolean {
    const userRoles = this.#roles();
    return roles.every((role) => userRoles.includes(role));
  }

  // Permission checks
  hasPermission(permission: string): boolean {
    return this.#permissions().includes(permission);
  }

  hasAnyPermission(permissions: string[]): boolean {
    const userPermissions = this.#permissions();
    return permissions.some((p) => userPermissions.includes(p));
  }

  hasAllPermissions(permissions: string[]): boolean {
    const userPermissions = this.#permissions();
    return permissions.every((p) => userPermissions.includes(p));
  }
}
