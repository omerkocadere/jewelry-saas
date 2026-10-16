/**
 * The plan modules, mirroring `TenantModules` in the backend Domain: the counter (`Core`, everything), the
 * online orders (`Marketplace`, ikas) and the order-tracking panel (`OrderTracking`, Sipariş Takip). A plan is
 * any combination. The generated client types a module as a bare `string`, so this list is what keeps
 * `SessionStore.canUseModule` and the plan editor honest.
 */
export const TENANT_MODULES = ['Core', 'Marketplace', 'OrderTracking'] as const;

export type TenantModule = (typeof TENANT_MODULES)[number];
