import { TENANT_MODULES, type TenantModule } from '@core/constants';

/**
 * A plan's `TenantModules` as the wire carries it. System.Text.Json writes a `[Flags]` enum as its
 * names, comma-separated ("Core, Marketplace"), and zero as the name of zero: "None". The generated
 * client types the field a bare `string`, so this file is the one place that spelling is known.
 */
const NONE = 'None';

/** The module names in a flags string. "None" is the absence of modules, not one of them. */
export function modulesOf(flags: string): string[] {
  return flags
    .split(',')
    .map((m) => m.trim())
    .filter((m) => m.length > 0 && m !== NONE);
}

/** One checkbox per module this screen knows, ticked where the plan has it. */
export function moduleBoxes(flags: string): Record<TenantModule, boolean> {
  const enabled = new Set(modulesOf(flags));
  return Object.fromEntries(TENANT_MODULES.map((m) => [m, enabled.has(m)])) as Record<
    TenantModule,
    boolean
  >;
}

/**
 * Flags the server sent that this screen has no box for — carried through an edit, so saving a plan
 * from an outdated screen cannot silently strip a module added since.
 */
export function unknownModules(flags: string): string[] {
  const known = new Set<string>(TENANT_MODULES);
  return modulesOf(flags).filter((m) => !known.has(m));
}

/**
 * The flags string for the ticked boxes and whatever is carried.
 *
 * <p>Nothing ticked is "None", never an empty string. An empty string is not a `TenantModules` value
 * at all: the request failed in model binding, before the validator, and the dialog heard nothing.
 * "None" binds, reaches `NotEqual(TenantModules.None)`, and comes back as a sentence on the form.</p>
 */
export function flagsOf(
  boxes: Record<TenantModule, boolean>,
  carried: readonly string[] = [],
): string {
  return [...TENANT_MODULES.filter((m) => boxes[m]), ...carried].join(', ') || NONE;
}
