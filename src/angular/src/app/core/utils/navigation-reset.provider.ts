import { EnvironmentProviders, inject, provideAppInitializer } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router } from '@angular/router';
import { ErrorStore } from '@core/state';
import { GlobalDialogHelper } from '@core/ui';
import { filter } from 'rxjs';

/**
 * Clears page-scoped UI state whenever a navigation begins.
 *
 * Validation errors and the global dialog both describe the page being left, so they are cleared on
 * `NavigationStart` — before the incoming route renders, so nothing bleeds across the change. The
 * confirm dialog is deliberately left alone: its operation may already be in flight.
 *
 * Only genuinely app-wide state belongs here — a component's own view state resets from its own
 * declaration, not from this list.
 *
 * Lives as an environment provider rather than in the root component: it is app-wide navigation
 * wiring, not view logic, and neither store it touches is otherwise needed by a component.
 */
export function provideNavigationReset(): EnvironmentProviders {
  return provideAppInitializer(() => {
    const errorStore = inject(ErrorStore);
    const globalDialog = inject(GlobalDialogHelper);

    inject(Router)
      .events.pipe(
        filter((event) => event instanceof NavigationStart),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        errorStore.clearErrors();
        globalDialog.close();
      });
  });
}
