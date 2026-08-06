import type { TagSeverity } from 'primeng/types/tag';
import { AppRoles } from './app-roles';

export interface RoleDisplay {
  role: string;
  labelKey: string;
  severity: TagSeverity;
}

/**
 * How a role is shown, in precedence order — a user holding two is displayed as the wider one. The
 * commands only ever assign a single role, so the ordering is defensive rather than live.
 *
 * Both user screens read this. They used to carry a table each — one an ordered array, the other a
 * pair of `if` chains — over two key namespaces whose translations were word-for-word identical in
 * all three languages. `SuperAdmin` is here because the platform-wide list needs it; a tenant's list
 * cannot contain one, so including it costs that screen nothing.
 */
export const ROLE_DISPLAY = [
  { role: AppRoles.SuperAdmin, labelKey: 'users.roleSuperAdmin', severity: 'danger' },
  { role: AppRoles.TenantAdmin, labelKey: 'users.roleAdmin', severity: 'warn' },
  { role: AppRoles.StockOfficer, labelKey: 'users.roleStockOfficer', severity: 'success' },
  { role: AppRoles.StoreStaff, labelKey: 'users.roleStoreStaff', severity: 'info' },
] as const satisfies readonly RoleDisplay[];

const UNKNOWN_ROLE: RoleDisplay = {
  role: '',
  labelKey: 'users.roleUnknown',
  severity: 'secondary',
};

/** The widest role a user holds, or a translated "unknown" for a role this table does not name. */
export function roleDisplayOf(roles: readonly string[]): RoleDisplay {
  return ROLE_DISPLAY.find((entry) => roles.includes(entry.role)) ?? UNKNOWN_ROLE;
}
