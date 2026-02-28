import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Translation, TranslocoLoader } from '@jsverse/transloco';
import { Observable } from 'rxjs';

/**
 * Loads translation JSON files from /assets/i18n/{lang}.json.
 * Files are static assets — no backend dependency, CDN-cacheable, offline-friendly.
 */
@Injectable({ providedIn: 'root' })
export class TranslocoHttpLoader implements TranslocoLoader {
  private readonly http = inject(HttpClient);

  // Explicit return type satisfies the TranslocoLoader interface contract
  // and prevents silent regressions if the method body is refactored.
  getTranslation(lang: string): Observable<Translation> {
    return this.http.get<Translation>(`/assets/i18n/${lang}.json`);
  }
}
