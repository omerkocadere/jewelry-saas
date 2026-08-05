/**
 * A generic label–value pair used in select/multiselect option lists.
 *
 * @example
 * const options: LabeledOption<MyEnum>[] = [
 *   { label: 'Active', value: 'Active' },
 *   { label: 'Passive', value: 'Passive' },
 * ];
 */
export interface LabeledOption<T> {
  readonly label: string;
  readonly value: T;
}

/**
 * A {@link LabeledOption} that also names a flag asset under `assets/flags/` (`tr` → `tr.png`, with
 * `tr@2x.png` for the 2× srcset). Both flagged pickers — language and display currency — declared
 * this shape separately before; one name keeps the asset convention in a single place.
 */
export interface FlagOption<T> extends LabeledOption<T> {
  readonly flagCode: string;
}
