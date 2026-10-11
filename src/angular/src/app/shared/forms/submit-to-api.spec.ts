import { HttpContext, HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { form } from '@angular/forms/signals';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { of, throwError } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { submitForBody, submitToApi } from './submit-to-api';

/** A purchase-shaped form: a plain field, a nested one and a row, so every kind of path is walked. */
function purchaseForm() {
  const model = signal({
    supplier: '',
    address: { city: '' },
    lines: [{ grams: null as number | null }],
  });

  return TestBed.runInInjectionContext(() => form(model));
}

/** The server's 400 for refused fields: a dictionary of JSON path to messages. */
const refused = (errors: Record<string, string[]>) =>
  throwError(() => new HttpErrorResponse({ status: 400, error: { errors } }));

describe('submitForBody', () => {
  it('hands back what the server answered, and no failure', async () => {
    const sent = await submitForBody(purchaseForm(), () => of(42));

    expect(sent.failure).toBeUndefined();
    expect(sent.body).toBe(42);
  });

  it('builds the request under the token that leaves field messages to the form', async () => {
    let context: HttpContext | undefined;

    await submitForBody(purchaseForm(), (options) => {
      context = options.context;
      return of(null);
    });

    expect(context?.get(SUPPRESS_ERRORS)).toBe('fields');
  });

  it('puts each refused field’s message on that field — plain, nested and a row’s', async () => {
    const purchase = purchaseForm();

    const sent = await submitForBody(purchase, () =>
      refused({
        supplier: ['Pick a supplier.'],
        'address.city': ['Name the city.'],
        'lines[0].grams': ['Weigh it.', 'More than nothing.'],
      }),
    );

    expect(sent.body).toBeUndefined();
    expect(sent.failure).toEqual([
      { kind: 'server', message: 'Pick a supplier.', fieldTree: purchase.supplier },
      { kind: 'server', message: 'Name the city.', fieldTree: purchase.address.city },
      { kind: 'server', message: 'Weigh it.', fieldTree: purchase.lines[0].grams },
      { kind: 'server', message: 'More than nothing.', fieldTree: purchase.lines[0].grams },
    ]);
  });

  it('leaves a message that names no field for the form’s root, and says so in dev mode', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined);

    const sent = await submitForBody(purchaseForm(), () =>
      refused({ PasswordMismatch: ['Wrong password.'] }),
    );

    expect(sent.failure).toEqual([
      { kind: 'server', message: 'Wrong password.', fieldTree: undefined },
    ]);
    expect(warn).toHaveBeenCalledOnce();

    warn.mockRestore();
  });

  it.each([
    ['a refused business rule', new HttpErrorResponse({ status: 400, error: { detail: 'No.' } })],
    ['a conflict', new HttpErrorResponse({ status: 409, error: { detail: 'Taken.' } })],
    ['a server fault', new HttpErrorResponse({ status: 500 })],
    ['a dropped connection', new HttpErrorResponse({ status: 0 })],
  ])('fails with nothing for the form on %s, and offers it to the caller', async (_, error) => {
    const onUnhandled = vi.fn();

    const sent = await submitForBody(purchaseForm(), () => throwError(() => error), onUnhandled);

    // Empty, and still a failure: `if (sent.failure) return sent.failure` must stop the action.
    expect(sent.failure).toEqual([]);
    expect(Boolean(sent.failure)).toBe(true);
    expect(onUnhandled).toHaveBeenCalledExactlyOnceWith(error);
  });

  it('keeps a refused field away from the caller’s own handler', async () => {
    const onUnhandled = vi.fn();

    await submitForBody(purchaseForm(), () => refused({ supplier: ['Pick one.'] }), onUnhandled);

    expect(onUnhandled).not.toHaveBeenCalled();
  });
});

describe('submitToApi', () => {
  it('is nothing at all for a submit that went through — the read every action makes', async () => {
    expect(await submitToApi(purchaseForm(), () => of({ id: 7 }))).toBeUndefined();
  });

  it('is the same failure submitForBody reports', async () => {
    const purchase = purchaseForm();

    expect(await submitToApi(purchase, () => refused({ supplier: ['Pick one.'] }))).toEqual([
      { kind: 'server', message: 'Pick one.', fieldTree: purchase.supplier },
    ]);
    expect(
      await submitToApi(purchase, () => throwError(() => new HttpErrorResponse({ status: 500 }))),
    ).toEqual([]);
  });
});
