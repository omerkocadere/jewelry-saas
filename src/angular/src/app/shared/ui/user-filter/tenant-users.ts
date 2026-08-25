import { computed, inject, Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { UserSearchDto } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { LookupData } from '@core/data/lookup-data';
import { SessionStore } from '@core/state';
import { valueOr } from '@core/utils/resource-value';
import { map } from 'rxjs';

/** What `<app-user-filter>` needs to decide between its two widgets. */
export interface TenantUsers {
  /** The pickable users, or empty when no list is known yet. */
  readonly users: Signal<UserSearchDto[]>;
  /** True once a list exists — the multi-select is only meaningful then. */
  readonly showMultiSelect: Signal<boolean>;
  /**
   * False when the role has **no** way to name a user, so the filter must not be rendered at all.
   *
   * Both endpoints that can list users are closed to `StoreStaff` — `Users/search` is
   * `SuperAdminPolicy` and `Users/tenant/{id}` is `CanManageStoreOrSuperAdminPolicy` — so for that
   * role a "filter by user" field can only ever be an empty box that 403s or returns nothing.
   */
  readonly available: Signal<boolean>;
}

/**
 * The user list a filter can offer, from whichever of the two sources applies.
 *
 * `LookupData` preloads the session's own tenant users, but **only for `canManageStore()` roles**
 * (`lookup-data.ts`: "Only roles with store-management capability preload tenant users"). Everyone
 * else — SuperAdmin, and StoreStaff — has no list until a tenant is named, and then it is fetched
 * here. That one predicate decides both the source and the widget, which is why it is written once:
 * product-list and product-trash each had their own copy and the two had already drifted to
 * `!isSuperAdmin()` and `isTenantAdmin()`, so a StoreStaff got an empty multi-select on one screen
 * and a StockOfficer got the autocomplete on the other despite having a full list.
 *
 * Call once per screen — each call owns a resource — and pass the result to every `<app-user-filter>`.
 */
export function injectTenantUsers(selectedTenantId: Signal<number | null>): TenantUsers {
  const session = inject(SessionStore);
  const lookup = inject(LookupData);
  const usersClient = inject(UsersService);

  // `?? undefined` matters: only `undefined` leaves a resource idle, `null` is a real param.
  const resource = rxResource({
    params: () => (session.canManageStore() ? undefined : (selectedTenantId() ?? undefined)),
    stream: ({ params: tenantId }) =>
      usersClient
        // includeDeleted: a departed colleague still has products to their name, so their rows have
        // to stay filterable. The option is marked in the dropdown rather than hidden.
        .getUsersByTenant(tenantId, { includeDeleted: true })
        .pipe(
          map((users): UserSearchDto[] =>
            users.map(({ id, fullName, isDeleted }) => ({ id, fullName, isDeleted })),
          ),
        ),
  });

  const showMultiSelect = computed(() => session.canManageStore() || selectedTenantId() !== null);

  // Hoisted rather than built inside the computed below: `valueOr` creates a computed, and creating
  // one per evaluation would throw away its cache on every read.
  const searched = valueOr(resource, []);

  return {
    users: computed(() => {
      if (session.canManageStore()) return lookup.users();
      return searched();
    }),
    showMultiSelect,
    // The autocomplete is the SuperAdmin's widget and only theirs: it searches `Users/search`,
    // which no other role may call. Anyone left over — StoreStaff — gets neither widget.
    available: computed(() => showMultiSelect() || session.isSuperAdmin()),
  };
}
