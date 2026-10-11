import { HttpContext, HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { isDevMode } from '@angular/core';
import { FieldTree, TreeValidationResult, ValidationError } from '@angular/forms/signals';
import { apiProblem } from '@core/interceptors/error/http-utils';
import { suppressErrors } from '@core/interceptors';
import { lastValueFrom, Observable } from 'rxjs';

/**
 * How a submit ended, in one read: a `failure` to hand back to the form, or the `body` the server
 * answered with. Never both — testing `failure` is what makes `body` the response's own type.
 *
 * <p>`failure` is a list even when it holds nothing: an empty one is still a failure, and still
 * truthy. See {@link submitForBody} for when the form has no message to show.</p>
 */
export type Submitted<R> =
  | {
      readonly failure: readonly ValidationError.WithOptionalFieldTree[];
      readonly body?: undefined;
    }
  | { readonly failure?: undefined; readonly body: R };

/**
 * Sends a form to the API and turns a failed response into form errors.
 *
 * The two sides describe a failure differently. The backend sends a dictionary of
 * field name to messages:
 *
 *     { "errors": { "email": ["..."], "address.city": ["..."] } }
 *
 * Signal Forms wants a flat list, where every error names the field it belongs to:
 *
 *     [ { message: "...", fieldTree: form.email },
 *       { message: "...", fieldTree: form.address.city } ]
 *
 * This function converts the first shape into the second. Use it inside a submit action:
 *
 * ```ts
 * submission: {
 *   action: async (field) => {
 *     const failure = await submitToApi(field, (o) => this.api.createStore(command, o));
 *     if (failure) return failure;
 *
 *     this.toast.success(this.t('storeForm.createSuccess'));
 *     return undefined;
 *   },
 * }
 * ```
 *
 * It returns errors rather than throwing them, so callers never need a try/catch.
 *
 * An action that needs what the server answered — a new record's id, the settings as saved — calls
 * {@link submitForBody} instead. This is that call with the answer left behind.
 *
 * `onUnhandled` is the escape hatch for a caller that can act on a failure this function decides the
 * *form* has nothing to say about — a refusal the screen can recover from rather than merely report.
 * The below-cost refusal on marking a piece sold is the case: it carries the losing lines, and the
 * dialog turns them into a confirmation the seller can accept. Swallowed here, every retry failed
 * identically.
 *
 * `call` is a factory rather than a ready-made Observable because the request has to carry
 * `SUPPRESS_ERRORS` set to `'fields'`, and an `HttpContext` can only be set while the request is
 * being built. Without it the global interceptor would toast the same messages this function is
 * about to put on the fields. Only that toast is silenced — a 500 or a dropped connection still gets
 * its dialog, which is where the server's `detail` reaches the user.
 */
export async function submitToApi<T>(
  form: FieldTree<T>,
  call: (options: { context: HttpContext }) => Observable<unknown>,
  onUnhandled?: (error: unknown) => void,
): Promise<TreeValidationResult> {
  try {
    // The generated client returns an Observable; a submit action needs a Promise.
    await lastValueFrom(call(suppressErrors('fields')));
    return undefined;
  } catch (error) {
    return failureOf(form, error, onUnhandled);
  }
}

/**
 * {@link submitToApi}, for a submit action that goes on to use the response: the id a create
 * answers with, the record a save hands back.
 *
 * ```ts
 * const sent = await submitForBody(field, (o) => this.api.startQrScan(command, o));
 * if (sent.failure) return sent.failure;
 *
 * await this.router.navigate(['/inventory/qr-scan', sent.body]);
 * ```
 *
 * <p>One result rather than the failure alone, because the body cannot ride on the failure's own
 * return: a submit that succeeded is `undefined` there, and that is the read every action makes.
 * Four actions used to get at the body anyway, with a `tap` writing it to a `let` on the way past —
 * a value that was still `undefined` to the compiler on the line that used it.</p>
 *
 * <p>Its own `try`, beside {@link submitToApi}'s, rather than one built on the other: a wrapper
 * settles a turn of the microtask queue later than what it wraps, and a form's errors would reach
 * the screen a pass later for it. What the two share is what a failure becomes — {@link failureOf}.</p>
 */
export async function submitForBody<T, R>(
  form: FieldTree<T>,
  call: (options: { context: HttpContext }) => Observable<R>,
  onUnhandled?: (error: unknown) => void,
): Promise<Submitted<R>> {
  try {
    return { body: await lastValueFrom(call(suppressErrors('fields'))) };
  } catch (error) {
    return { failure: failureOf(form, error, onUnhandled) };
  }
}

/** What a failed submit hands the form: one error per refused field, or none at all. */
function failureOf<T>(
  form: FieldTree<T>,
  error: unknown,
  onUnhandled?: (error: unknown) => void,
): ValidationError.WithOptionalFieldTree[] {
  const fieldErrors = fieldErrorsOf(error);

  // Not a validation failure — a 500, a 409, or a lost connection. The interceptor already shows
  // those in a toast or a dialog, so the form has nothing to add. Empty and not a message on
  // purpose: an error on the form makes it invalid, and `submit()` skips the action while the form
  // is invalid, so the next press of Save would do nothing at all. Callers still see failure —
  // `[]` is truthy, so `if (failure) return failure` stops before the success toast.
  // "The form has nothing to add" is not "nobody does": the screen may be able to put the refusal
  // right where the form cannot.
  if (!fieldErrors) {
    onUnhandled?.(error);
    return [];
  }

  // One error per message. The backend already translated them, so `message` is shown as it
  // arrived. An error with no `fieldTree` goes to the form root, which is why every form here
  // ends with `<app-field-error [field]="form" />` — without it those messages are invisible.
  return Object.entries(fieldErrors).flatMap(([path, texts]) =>
    texts.map((message) => ({ kind: 'server', message, fieldTree: fieldAt(form, path) })),
  );
}

/**
 * Reads the field errors out of a failed request, or returns undefined when the failure
 * was something else. A 400 without an `errors` dictionary is a rejected business rule,
 * not a field problem.
 */
function fieldErrorsOf(error: unknown): Record<string, string[]> | undefined {
  if (!(error instanceof HttpErrorResponse) || error.status !== HttpStatusCode.BadRequest) {
    return undefined;
  }

  return apiProblem(error)?.errors;
}

/**
 * Finds `form.address.city` from the backend's `"address.city"`, and `form.images[0].file` from
 * `"images[0].file"`. An index is its own segment, because `RuleForEach` names rows that way.
 *
 * The spelling matches because `CustomResults` camel-cases the validator's property path segment by
 * segment before sending it. A name that finds no field returns undefined and the message goes to
 * the form root — correct for the Identity endpoints, which key their dictionary by
 * `IdentityError.Code` (`PasswordMismatch` is not a field and never will be), and a sign that the
 * two sides have drifted for anything else. Dev mode logs it either way, so drift is not silent.
 */
function fieldAt<T>(form: FieldTree<T>, path: string): FieldTree<unknown> | undefined {
  let node: unknown = form;

  // "images[0].file" → ["images", "0", "file"]
  for (const segment of path.split(/[.[\]]/).filter(Boolean)) {
    // A FieldTree is a proxy whose `get` returns undefined for a key it does not have.
    node = (node as Record<string, unknown>)[segment];

    if (node === undefined) {
      if (isDevMode()) {
        console.warn(`[submitToApi] No form field named "${path}" — its message goes to the form.`);
      }
      return undefined;
    }
  }

  return node as FieldTree<unknown>;
}
