import { computed, linkedSignal, type Signal } from '@angular/core';

/**
 * The narrow slice of `Resource` this file needs: something with a value and a way to ask whether
 * reading it is safe.
 *
 * <p>Structural rather than Angular's `Resource<T>` so the generic stays simple — `hasValue()`
 * carries a `this`-typed overload that does not resolve against an unbound `T`, and fighting that
 * would buy nothing. Every `resource()`, `rxResource()` and `httpResource()` satisfies this.</p>
 */
interface ReadableResource<T> {
  hasValue(): boolean;
  readonly value: Signal<T | undefined>;
}

/** {@link ReadableResource}, and whether a load is in flight. */
interface LoadingResource<T> extends ReadableResource<T> {
  readonly isLoading: Signal<boolean>;
}

/**
 * A resource's value once it has one, and `fallback` while it is loading or has failed.
 *
 * ```ts
 * protected readonly accounts = valueOr(this.resource, []);
 * protected readonly sale = valueOr(this.resource, null);
 * ```
 *
 * <p><b>`resource.value()` throws while the resource is in an error state.</b> Not "returns
 * undefined" — Angular 22's `ResourceImpl` raises `ResourceValueError` from inside the value
 * computed the moment the stream resolves to an error, so `value() ?? []` never reaches its `??`:
 * the fallback that looks like the whole point of the line is dead code. It is `hasValue()` that
 * checks the error state first and is therefore safe to call.</p>
 *
 * <p><b>Why this exists rather than the ternary written out per site.</b> It was written out per
 * site — forty-odd times, with the same paragraph of explanation copied into five of them — and
 * sixteen of those sites had quietly used `?? []` instead. A read from inside a template computed
 * throws during change detection, which aborts the render of the whole view rather than one cell:
 * a failed `/api/BankAccounts` took down the POS screen mid-sale, with a basket on it. The guard
 * has to be the shortest thing to write, or it keeps being the thing that gets forgotten.</p>
 *
 * <p>Loading and failed deliberately give the same answer. A screen that needs to tell them apart
 * has `isLoading()` and `status()` for exactly that, and every one of them already shows a skeleton
 * or the error panel off those — see the `LoadError` shape in `docs/platform/DESIGN-SYSTEM.md`.</p>
 */
export function valueOr<T, F>(source: ReadableResource<T>, fallback: F): Signal<T | F> {
  return computed(() => {
    if (!source.hasValue()) return fallback;

    const value = source.value();

    // `hasValue()` already rules this out; the check is what lets the signature promise `T | F`
    // rather than leaking `undefined` into every caller's type.
    return value === undefined ? fallback : value;
  });
}

/**
 * A menu badge's count, held through the moments its resource has none of its own.
 *
 * <p>Falling back to 0 would make one failed re-count — a 502 from a restarting backend, a dropped connection —
 * silently erase the badge until some later event happens to reload it. A count that is briefly stale beats a count
 * that is wrong. (Not {@link heldValue}: that one lets go of its value on a failure, which is exactly what a badge
 * must not do.)</p>
 *
 * <p>"Not counted" is a definite 0 rather than an unknown, so the held value cannot outlive the session that produced
 * it: on logout `allowed` goes false and the count drops at once, instead of being carried into the next user's first
 * paint.</p>
 */
export function heldCount(
  allowed: () => boolean,
  counted: ReadableResource<number>,
): Signal<number> {
  return linkedSignal<number | null, number>({
    source: () => {
      if (!allowed()) return 0;
      if (!counted.hasValue()) return null;
      const count = counted.value();
      return count === undefined ? null : count;
    },
    computation: (count, previous) => count ?? previous?.value ?? 0,
  });
}

/**
 * A resource's last value, held through the next load — so what is on screen (rows, a record count,
 * the figures beside a picker) stays put for the length of a request instead of blanking and
 * snapping back. `undefined` before the first answer, while idle, and after a failure: those mean
 * "there is nothing", not "the next one is coming".
 *
 * <p><b>Why the resource cannot hold it itself.</b> A params change drops the stream outright —
 * `status` goes to `'loading'` with no value carried over, so `value()` reads `undefined` for the
 * whole request. Only `ResourceRef.reload()` gives `'reloading'`, the one status that keeps the
 * value, and a screen whose question changes never gets there.</p>
 *
 * <p>Hoist it to a field, like {@link valueOr}: it builds a `linkedSignal`, and one built inside a
 * computed would start from nothing on every evaluation.</p>
 */
export function heldValue<T>(source: LoadingResource<T>): Signal<T | undefined> {
  return linkedSignal<{ loading: boolean; value: T | undefined }, T | undefined>({
    source: () => ({
      loading: source.isLoading(),
      value: source.hasValue() ? source.value() : undefined,
    }),
    computation: ({ loading, value }, previous) => (loading ? previous?.value : value),
  }).asReadonly();
}
