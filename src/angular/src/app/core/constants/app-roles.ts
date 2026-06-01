/**
 * Application role name constants.
 * Use these everywhere a role string is required — never inline magic strings.
 * Must stay in sync with Roles.cs in the backend Domain layer.
 */
export const AppRoles = {
  SuperAdmin: 'SuperAdmin',
  TenantAdmin: 'TenantAdmin',
  StoreStaff: 'StoreStaff',
  StockOfficer: 'StockOfficer',
} as const;

/** Union type of all valid role name values. */
export type AppRole = (typeof AppRoles)[keyof typeof AppRoles];
