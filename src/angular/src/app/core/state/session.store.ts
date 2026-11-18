import { computed, signal, Service } from '@angular/core';
import type { UserProfileDto } from '@core/api/models';
import { AppRoles, type TenantModule } from '@core/constants';

/**
 * Session Store — single source of truth for authentication state.
 *
 * Architecture:
 * - AuthManager: manages tokens (access/refresh) and fetches the profile
 * - SessionStore: derives session state (identity, roles, plan modules) from that profile
 *
 * Everything here hangs off a single writable signal, `#user`. Nothing about a session is
 * stored twice, so login, logout and impersonation switches are one `set()` — there is no
 * second field left holding the previous user's data.
 */
@Service()
export class SessionStore {
  /** The only writable state in this store. */
  readonly #user = signal<UserProfileDto | null>(null);

  readonly user = this.#user.asReadonly();

  /**
   * Roles come straight off the profile rather than being stored beside it.
   * The backend already ships them on UserProfileDto, so a separate copy could only ever
   * disagree with it — deriving makes stale roles after a logout or impersonation switch
   * unrepresentable rather than merely unlikely.
   */
  readonly #roles = computed(() => this.#user()?.roles ?? []);

  /** Email is required by the Identity API, so its presence marks a fully loaded profile. */
  readonly isAuthenticated = computed(() => {
    const user = this.#user();
    return user !== null && !!user.email;
  });

  /**
   * Role-based state. These are signals rather than methods, so templates re-render when the
   * session changes — a plain method call would be read once and never tracked.
   */
  readonly isTenantAdmin = computed(() => this.#roles().includes(AppRoles.TenantAdmin));
  readonly isSuperAdmin = computed(() => this.#roles().includes(AppRoles.SuperAdmin));
  readonly isStoreStaff = computed(() => this.#roles().includes(AppRoles.StoreStaff));
  readonly isStockOfficer = computed(() => this.#roles().includes(AppRoles.StockOfficer));

  /** True for TenantAdmin or SuperAdmin — used for admin-only UI guards. */
  readonly isAnyAdmin = computed(() => this.isTenantAdmin() || this.isSuperAdmin());

  /**
   * Any of a tenant's own roles — TenantAdmin, StockOfficer or StoreStaff. Mirrors `AnyTenantRolePolicy`, so
   * a screen asks it before calling an endpoint that policy guards: a SuperAdmin, who has no tenant, is
   * refused there with a 403 the interceptor turns into "Erişim Engellendi".
   */
  readonly hasTenantRole = computed(
    () => this.isTenantAdmin() || this.isStockOfficer() || this.isStoreStaff(),
  );

  /** TenantAdmin or StockOfficer — can manage store inventory, create/edit/delete products, and initiate transfers. Use canEditProduct() for store-specific checks. */
  readonly canManageStore = computed(() => this.isTenantAdmin() || this.isStockOfficer());

  // ── What a role may see of the tenant's money ────────────────────────────────
  //
  // Mirrors `ICurrentUser.CanSeeProductCost` / `CanSeeEarnings` name for name. The server is the
  // boundary — these only decide whether a control is worth drawing — but a screen that hides a
  // different set from the one the server withholds shows blanks, and a blank is its own announcement
  // that something is being kept back.
  //
  // Deliberately not `canManageStore`, which they resemble: that one mirrors `CanManageStorePolicy`
  // and excludes SuperAdmin, who does see costs.

  /** What a piece cost: workmanship, margin, fixed cost, and the has figures derived from them. */
  readonly canSeeProductCost = computed(() => this.isAnyAdmin() || this.isStockOfficer());

  /** What the tenant made: a fiş's profit and the has value of each of its lines, the profit report. */
  readonly canSeeEarnings = this.isAnyAdmin;

  /**
   * Store assignment for store-scoped roles (StoreStaff, StockOfficer).
   * Null for TenantAdmin, SuperAdmin, and unauthenticated users.
   */
  readonly storeId = computed(() => this.#user()?.storeId ?? null);

  /**
   * Modules in the tenant's plan: `Core` (the counter — everything), `Marketplace` (the online orders)
   * and `OrderTracking` (the order panel). Empty for SuperAdmin, who has no tenant, and for a tenant
   * without a plan.
   */
  readonly enabledModules = computed(() => this.#user()?.enabledModules ?? []);

  /**
   * Whether the software enforces MASAK for this tenant. The platform can turn it off for one tenant; the "Uyum" row
   * then goes. False for SuperAdmin, who has no tenant.
   */
  readonly complianceEnabled = computed(() => this.#user()?.complianceEnabled ?? false);

  /**
   * Whether the owner has DHL's export on for this tenant — what the side menu's "Kargolar" row waits for. Rides the
   * profile, so the menu asks nothing of its own; {@link setDhlExportOn} moves it when the owner saves the switch.
   */
  readonly dhlExportOn = computed(() => this.#user()?.dhlExportOn ?? false);

  /**
   * Where this session starts: the first screen its plan opens. The counter's home when there is one;
   * a web shop on the order panel starts on its orders; a tenant that bought only the online orders on
   * them; a session with none — no plan yet — on its profile, which every account reaches.
   */
  readonly landingPath = computed(() =>
    this.canUseModule('Core')
      ? '/home'
      : this.canUseModule('OrderTracking')
        ? '/order-tracking'
        : this.canUseModule('Marketplace')
          ? '/marketplace/ikas'
          : '/profile',
  );

  /**
   * True when the current session is an impersonation (SuperAdmin acting as this user).
   * Derived directly from the backend profile — no client-side state management needed.
   */
  readonly isImpersonating = computed(() => this.#user()?.isImpersonating ?? false);

  /**
   * Initials for the avatar badge: first letter of firstName + first letter of lastName.
   * Null when there is no user, or the user has neither name.
   */
  readonly userInitials = computed(() => {
    const user = this.#user();
    if (!user) return null;

    // trim() so a whitespace-only name yields null rather than a blank badge.
    const initials = `${user.firstName.charAt(0)}${user.lastName.charAt(0)}`.trim();
    return initials.toUpperCase() || null;
  });

  /**
   * Whether the current user can edit/delete a specific product.
   * - TenantAdmin / SuperAdmin: always true
   * - StockOfficer: true only for products belonging to their own store
   * - StoreStaff / unauthenticated: always false
   */
  canEditProduct(productStoreId: number | undefined): boolean {
    return this.isAnyAdmin() || (this.isStockOfficer() && productStoreId === this.storeId());
  }

  /**
   * Whether the current user can mark a specific product as sold or available.
   * All three tenant roles can do this, but store-scoped roles only for their own store.
   * - TenantAdmin / SuperAdmin: always true
   * - StockOfficer / StoreStaff: true only for products belonging to their own store
   */
  canMarkSold(productStoreId: number | undefined): boolean {
    return (
      this.isAnyAdmin() ||
      ((this.isStockOfficer() || this.isStoreStaff()) && productStoreId === this.storeId())
    );
  }

  /**
   * Whether the server's module gate lets this session into a module's screens — the mirror of
   * `ModuleGateEndpointFilter`, which passes a request with no tenant and otherwise asks the plan. So
   * a platform admin is always let through, and a tenant only into what its plan includes.
   *
   * UX only — the menu locks and the route guards read it; the endpoint group is the boundary.
   */
  canUseModule(module: TenantModule): boolean {
    return this.isSuperAdmin() || this.enabledModules().includes(module);
  }

  /** Sets the active session. Every derived signal above follows from this one write. */
  setUser(user: UserProfileDto): void {
    this.#user.set(user);
  }

  /**
   * The DHL switch was saved on this tab: the profile says so from now on, without reading it again. Another user's
   * menu follows at their next profile read, as a plan change does.
   */
  setDhlExportOn(on: boolean): void {
    this.#user.update((user) => (user ? { ...user, dhlExportOn: on } : user));
  }

  /** Clears the session. Roles, modules and store assignment fall away with the profile. */
  clearSession(): void {
    this.#user.set(null);
  }
}
