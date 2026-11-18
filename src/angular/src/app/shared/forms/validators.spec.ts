import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { form, max, min, type SchemaPath } from '@angular/forms/signals';
import { describe, expect, it } from 'vitest';
import { atLeast, atMost, newPassword } from './validators';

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

/**
 * The upper bound of a number box, as a rule that refuses — `atLeast` from the other end. What each
 * dialog's own spec sees through PrimeNG's box — a commission typed as 150 is not saved as 99,99 —
 * comes down to the last case here.
 */
describe('atMost', () => {
  it('refuses a figure over the bound with `max`’s own error, naming the bound', () => {
    const rate = amountUnder((path) => atMost(path, 99.99), 150);

    // The error `validation.max` already reads: its kind, and the figure its sentence states.
    expect(rate().errors()).toHaveLength(1);
    expect(rate().errors()[0]).toMatchObject({ kind: 'max', max: 99.99 });
  });

  it('takes the bound itself, and anything under it', () => {
    const rate = amountUnder((path) => atMost(path, 99.99), 99.99);
    expect(kindsOf(rate)).toEqual([]);

    rate().value.set(0);
    expect(kindsOf(rate)).toEqual([]);
  });

  it('says nothing about an empty box, which is `required`’s to refuse', () => {
    expect(kindsOf(amountUnder((path) => atMost(path, 99.99)))).toEqual([]);
  });

  it('reads a bound that depends on what the form is open on, each time it validates', () => {
    const ceiling = signal(100);
    const amount = amountUnder((path) => atMost(path, () => ceiling()), 150);
    expect(amount().errors()[0]).toMatchObject({ kind: 'max', max: 100 });

    ceiling.set(200);
    expect(kindsOf(amount)).toEqual([]);
  });

  it('hands the control no bound, where `max` hands it one', () => {
    // `[formField]` writes a field's `max` into any control that has a `max` input, and PrimeNG's
    // number box clamps to it. That is the whole difference between the two rules.
    expect(amountUnder((path) => max(path, 99.99))().max?.()).toBe(99.99);
    expect(amountUnder((path) => atMost(path, 99.99))().max).toBeUndefined();
  });
});

/**
 * A password being set: the server's rule (`PasswordRules`) on every form that sets one —
 * registration, a new user, a new tenant's admin, a SuperAdmin, an admin's reset and the profile's
 * own change. The ceiling is the login's, so no form sets a password nobody could sign in with.
 */
describe('newPassword', () => {
  function passwordOf(value: string) {
    const model = signal({ password: value });
    return TestBed.runInInjectionContext(() =>
      form(model, (path) => newPassword(path.password)),
    ).password;
  }

  const kinds = (value: string) =>
    passwordOf(value)()
      .errors()
      .map((error) => error.kind);

  it('takes six characters up to the 256 the login accepts', () => {
    expect(kinds('a'.repeat(6))).toEqual([]);
    expect(kinds('a'.repeat(256))).toEqual([]);
  });

  it('refuses one shorter than six, and one longer than the login accepts', () => {
    expect(kinds('a'.repeat(5))).toEqual(['minLength']);
    expect(kinds('a'.repeat(257))).toEqual(['maxLength']);
  });
});
