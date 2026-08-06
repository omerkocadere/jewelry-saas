import { HttpContext, HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { isDevMode } from '@angular/core';
import { FieldTree, TreeValidationResult } from '@angular/forms/signals';
import type { ApiProblem } from '@core/interceptors/error/http-utils';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { lastValueFrom, Observable } from 'rxjs';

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
 * `call` is a factory rather than a ready-made Observable because the request has to carry
 * `SUPPRESS_ERRORS` set to `'fields'`, and an `HttpContext` can only be set while the request is
 * being built. Without it the global interceptor would toast the same messages this function is
 * about to put on the fields. Only that toast is silenced — a 500 or a dropped connection still gets
 * its dialog, which is where the server's `detail` reaches the user.
 */
export async function submitToApi<T>(
  form: FieldTree<T>,
  call: (options: { context: HttpContext }) => Observable<unknown>,
): Promise<TreeValidationResult> {
  const options = { context: new HttpContext().set(SUPPRESS_ERRORS, 'fields') };

  try {
    // The generated client returns an Observable; a submit action needs a Promise.
    await lastValueFrom(call(options));
    return undefined;
  } catch (error) {
    const fieldErrors = fieldErrorsOf(error);

    // Not a validation failure — a 500, a 409, or a lost connection. The global error
    // interceptor already reports those, so the form only needs one neutral line.
    if (!fieldErrors) return { kind: 'requestFailed' };

    // One error per message. The backend already translated them, so `message` is shown as it
    // arrived. An error with no `fieldTree` goes to the form root, which is why every form here
    // ends with `<app-field-error [field]="form" />` — without it those messages are invisible.
    const messages = Object.entries(fieldErrors).flatMap(([path, texts]) =>
      texts.map((message) => ({ kind: 'server', message, fieldTree: fieldAt(form, path) })),
    );

    // A 400 carrying `errors: {}` would otherwise yield an empty array, which callers see as truthy
    // and return early on — so the submit stops with nothing shown at all: no message, no toast, no
    // dialog closing, just a button that appears to do nothing. Fall back to the neutral line.
    return messages.length > 0 ? messages : { kind: 'requestFailed' };
  }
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

  return (error.error as ApiProblem | null)?.errors;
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
