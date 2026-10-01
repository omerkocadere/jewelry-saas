/**
 * The plan modules, mirroring `TenantModules` in the backend Domain: the counter (`Core`, everything) and the
 * online orders (`Marketplace`, ikas). A plan is one or both. The generated client types a module as a bare
 * `string`, so this list is what keeps `SessionStore.canUseModule` and the plan editor honest.
 */
export const TENANT_MODULES = ['Core', 'Marketplace'] as const;

export type TenantModule = (typeof TENANT_MODULES)[number];
