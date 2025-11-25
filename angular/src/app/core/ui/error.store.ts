import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, signal } from '@angular/core';
import { ProblemDetails } from '../models';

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

  setFromResponse(error: HttpErrorResponse): void {
    const messages = this.parseErrorResponse(error);
    this.#validationErrors.set(messages);
  }

  // ============ INTERNAL LOGIC (Refactored) ============

  /**
   * Main orchestrator for error parsing.
   * Cognitive Complexity is low because it delegates logic to helpers.
   */
  private parseErrorResponse(error: HttpErrorResponse): string[] {
    // 1. Fail-safe for non-object errors
    if (!error.error || typeof error.error !== 'object') {
      return [error.message || 'An unknown error occurred.'];
    }

    const problemDetails = error.error as ProblemDetails;

    // 2. Try parsing .NET Identity format (Dictionary)
    const dictErrors = this.tryParseDictionaryErrors(problemDetails.errors);
    if (dictErrors.length > 0) return dictErrors;

    // 3. Try parsing Custom Array format
    const arrayErrors = this.tryParseArrayErrors(problemDetails.errors);
    if (arrayErrors.length > 0) return arrayErrors;

    // 4. Fallback
    return [this.getFallbackMessage(problemDetails, error)];
  }

  // Handles format: { "FieldName": ["Error 1", "Error 2"] }
  private tryParseDictionaryErrors(errors: unknown): string[] {
    if (!errors || Array.isArray(errors) || typeof errors !== 'object') {
      return [];
    }

    // Modern functional approach: Flatten the values directly
    return Object.values(errors)
      .filter((val): val is string[] => Array.isArray(val))
      .flat();
  }

  // Handles format: [{ code: "Auth.Invalid", description: "Bad pass" }]
  private tryParseArrayErrors(errors: unknown): string[] {
    if (!Array.isArray(errors)) {
      return [];
    }

    return errors
      .map((err) => err.description || err.code || err.message)
      .filter((msg): msg is string => !!msg);
  }

  // Determines the final fallback message
  private getFallbackMessage(
    problemDetails: ProblemDetails,
    originalError: HttpErrorResponse
  ): string {
    return (
      problemDetails.detail ||
      problemDetails.title ||
      originalError.message ||
      'An unexpected error occurred.'
    );
  }
}
