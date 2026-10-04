import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { form, min, type SchemaPath } from '@angular/forms/signals';
import { describe, expect, it } from 'vitest';
import { atLeast } from './validators';

/** A form of one number box, under whatever rule `rule` puts on it. */
function amountUnder(
  rule: (path: SchemaPath<number | null>) => void,
  amount: number | null = null,
) {
  const model = signal({ amount });

  return TestBed.runInInjectionContext(() => form(model, (path) => rule(path.amount))).amount;
}

const kindsOf = (field: ReturnType<typeof amountUnder>) =>
  field()
    .errors()
    .map((error) => error.kind);

/**
 * The lower bound of a number box, as a rule that refuses. What each dialog's own spec sees through
 * PrimeNG's box — a typed 0 is not saved as 0,01 — comes down to the last case here: the bound is
 * the form's and is never handed to the control.
 */
describe('atLeast', () => {
  it('refuses a figure under the bound with `min`’s own error, naming the bound', () => {
    const amount = amountUnder((path) => atLeast(path, 0.01), 0);

    // The error `validation.min` already reads: its kind, and the figure its sentence states.
    expect(amount().errors()).toHaveLength(1);
    expect(amount().errors()[0]).toMatchObject({ kind: 'min', min: 0.01 });
  });

  it('takes the bound itself, and anything over it', () => {
    const amount = amountUnder((path) => atLeast(path, 0.01), 0.01);
    expect(kindsOf(amount)).toEqual([]);

    amount().value.set(250);
    expect(kindsOf(amount)).toEqual([]);
  });

  it('says nothing about an empty box, which is `required`’s to refuse', () => {
    expect(kindsOf(amountUnder((path) => atLeast(path, 0.01)))).toEqual([]);
  });

  it('reads a bound that depends on what the form is open on, each time it validates', () => {
    // A seller's floor under one piece's label, and another under the next.
    const floor = signal(19_109.82);
    const amount = amountUnder((path) => atLeast(path, () => floor()), 15_000);
    expect(amount().errors()[0]).toMatchObject({ kind: 'min', min: 19_109.82 });

    floor.set(14_000);
    expect(kindsOf(amount)).toEqual([]);
  });

  it('hands the control no bound, where `min` hands it one', () => {
    // `[formField]` writes a field's `min` into any control that has a `min` input, and PrimeNG's
    // number box clamps to it. That is the whole difference between the two rules.
    expect(amountUnder((path) => min(path, 0.01))().min?.()).toBe(0.01);
    expect(amountUnder((path) => atLeast(path, 0.01))().min).toBeUndefined();
  });
});
