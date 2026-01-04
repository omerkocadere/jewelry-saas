import { Injectable, computed, signal } from '@angular/core';
import { ProblemDetails } from '../api/api-client';

@Injectable({
  providedIn: 'root',
})
export class ErrorStore {
  // ============ STATE ============
  readonly #validationErrors = signal<string[]>([]);

  // ============ COMPUTED / READONLY ============
  readonly validationErrors = this.#validationErrors.asReadonly();

  readonly formattedErrorList = computed(() => {
    const errors = this.#validationErrors();
    if (errors.length === 0) return '';
    if (errors.length === 1) return errors[0];
    return errors.map((e) => `- ${e}`).join('\n');
  });

  readonly hasErrors = computed(() => this.#validationErrors().length > 0);

  // ============ ACTIONS ============
  clearErrors(): void {
    this.#validationErrors.set([]);
  }

  /**
   * Set errors from already parsed error body (e.g., from Blob parsing in interceptor).
   * Parses top-level 'errors' property which can be:
   * - Array format: [{ code, description, type }] (custom ValidationError)
   * - Dictionary format: { "FieldName": ["Error 1"] } (.NET ModelState)
   * Accepts Partial to handle incomplete error responses gracefully.
   */
  setFromParsed(parsed: Partial<ProblemDetails>): void {
    const messages = this.parseProblemDetails(parsed);
    this.#validationErrors.set(messages);
  }

  // ============ INTERNAL LOGIC ============

  /**
   * Main orchestrator for error parsing.
   * Parses top-level 'errors' property from ProblemDetails.
   */
  private parseProblemDetails(problemDetails: Partial<ProblemDetails>): string[] {
    if (!problemDetails || typeof problemDetails !== 'object') {
      return ['An unknown error occurred.'];
    }

    // 1. Try parsing Extensions['errors'] array - custom ValidationError format
    const extensionErrors = this.tryParseExtensionErrors(problemDetails);
    if (extensionErrors.length > 0) return extensionErrors;

    // 2. Try parsing .NET Identity format (Dictionary) - fallback for non-custom errors
    const dictErrors = this.tryParseDictionaryErrors(problemDetails);
    if (dictErrors.length > 0) return dictErrors;

    // 3. Fallback to detail or title
    return [this.getFallbackMessage(problemDetails)];
  }

  // Handles format: { errors: [{ code, description, type }] }
  private tryParseExtensionErrors(problemDetails: Partial<ProblemDetails>): string[] {
    const errors = (problemDetails as any)?.errors;
    if (!Array.isArray(errors)) {
      return [];
    }

    return errors
      .map((err: any) => err.description || err.code)
      .filter((msg): msg is string => !!msg);
  }

  // Handles format: { "FieldName": ["Error 1", "Error 2"] } - .NET ModelState
  private tryParseDictionaryErrors(problemDetails: Partial<ProblemDetails>): string[] {
    const errors = (problemDetails as any)?.errors;
    if (!errors || Array.isArray(errors) || typeof errors !== 'object') {
      return [];
    }

    return Object.values(errors)
      .filter((val): val is string[] => Array.isArray(val))
      .flat();
  }

  // Determines the final fallback message
  private getFallbackMessage(problemDetails: Partial<ProblemDetails>): string {
    return problemDetails.detail || problemDetails.title || 'An unexpected error occurred.';
  }
}
