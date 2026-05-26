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
  label: string;
  value: T;
}
