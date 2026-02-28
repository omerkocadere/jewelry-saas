import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { LanguageService } from './language.service';

/**
 * Attaches an `Accept-Language` header to every outgoing HTTP request.
 *
 * The backend uses this header to:
 *  - Return FluentValidation error messages in the user's language.
 *  - Return domain error messages in the user's language (Phase 3/5).
 *  - Produce locale-aware content in future API responses.
 *
 * Registered BEFORE authInterceptor so that even unauthenticated requests
 * (login, registration, public endpoints) carry the correct language.
 */
export const languageInterceptor: HttpInterceptorFn = (req, next) => {
  // currentLang() reads the signal — always reflects the latest selection.
  const lang = inject(LanguageService).currentLang();
  return next(
    req.clone({
      setHeaders: { 'Accept-Language': lang },
    }),
  );
};
