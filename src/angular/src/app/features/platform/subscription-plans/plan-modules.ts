import { TENANT_MODULES, type TenantModule } from '@core/constants';

/**
 * A plan's modules between the wire and the editor's boxes. The wire carries one name per module
 * (`["Core", "Marketplace"]`); the editor shows one box per module this screen knows.
 */

const KNOWN: readonly string[] = TENANT_MODULES;

/** One checkbox per module this screen knows, ticked where the plan has it. */
export function moduleBoxes(modules: readonly string[]): Record<TenantModule, boolean> {
  return Object.fromEntries(TENANT_MODULES.map((m) => [m, modules.includes(m)])) as Record<
    TenantModule,
    boolean
  >;
}

/**
 * Modules the server sent that this screen has no box for — carried through an edit, so saving a plan
 * from an outdated screen cannot silently strip a module added since.
 */
export function unknownModules(modules: readonly string[]): string[] {
  return modules.filter((m) => !KNOWN.includes(m));
}

/**
 * The ticked boxes and whatever is carried. Nothing ticked is an empty list, which the server refuses
 * with a sentence that lands under the boxes.
 */
export function selectedModules(
  boxes: Record<TenantModule, boolean>,
  carried: readonly string[] = [],
): string[] {
  return [...TENANT_MODULES.filter((m) => boxes[m]), ...carried];
}
