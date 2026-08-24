import { HttpContext } from '@angular/common/http';
import { computed, inject, Service } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { AiStudioDirectionsService } from '@core/api/ai-studio-directions/ai-studio-directions.service';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { TranslocoService } from '@jsverse/transloco';

/**
 * The active creative-direction catalog, loaded once and shared by every AI Studio surface (the create page's
 * tile grid, the library's filter dropdown). Root-provided rather than component-scoped: it is one small
 * tenant-independent list, so fetching it per component meant a fresh round trip on every hop between create
 * and library.
 *
 * `displayName` is localized server-side, so the resource re-runs on a language change — the same trigger
 * `LookupData` uses for its categories. Without it, hoisting out of component scope would strand stale names.
 *
 * Every read goes through `hasValue()`: reading `value()` of an ERRORED resource THROWS (ResourceValueError),
 * and these signals are evaluated during template render, so one failed request would take the whole page down
 * with it (seen live: a 403 on the balance call froze every control on the create page).
 */
@Service()
export class AiStudioDirectionCatalog {
  private readonly client = inject(AiStudioDirectionsService);
  private readonly transloco = inject(TranslocoService);

  private readonly activeLang = toSignal(this.transloco.langChanges$, {
    initialValue: this.transloco.getActiveLang(),
  });

  // The flat creative-direction tile grid — the server's sortOrder IS the layout. The toast is suppressed
  // because consumers surface a failure inline off `error` (frontend.md § API & Errors) — without it the
  // same failure would hit the user twice, as a global toast and as the inline message.
  private readonly resource = rxResource({
    params: () => ({ lang: this.activeLang() }),
    stream: () =>
      this.client.getDirections(
        { activeOnly: true },
        { context: new HttpContext().set(SUPPRESS_ERRORS, 'all') },
      ),
  });

  readonly directions = computed(() => (this.resource.hasValue() ? this.resource.value() : []));
  readonly loading = computed(() => this.resource.isLoading());
  readonly error = computed(() => this.resource.error() != null);

  /** Re-fetches after a failed load — every screen that renders {@link error} offers the retry. */
  reload(): void {
    this.resource.reload();
  }
}
