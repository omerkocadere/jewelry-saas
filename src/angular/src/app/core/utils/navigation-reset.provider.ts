import { EnvironmentProviders, inject, provideAppInitializer } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router } from '@angular/router';
import { GlobalDialogHelper } from '@core/ui';
import { filter } from 'rxjs';

/**
 * Closes the global dialog whenever a navigation begins.
 *
 * The dialog describes the page being left, so it is closed on `NavigationStart` — before the
 * incoming route renders, so nothing bleeds across the change. The confirm dialog is deliberately
 * left alone: its operation may already be in flight.
 *
 * Only genuinely app-wide state belongs here — a component's own view state resets from its own
 * declaration, not from this list. Form validation errors are not app-wide: they live on the form
 * that produced them and go away with it.
 *
 * Lives as an environment provider rather than in the root component: it is app-wide navigation
 * wiring, not view logic.
 */
export function provideNavigationReset(): EnvironmentProviders {
  return provideAppInitializer(() => {
    const globalDialog = inject(GlobalDialogHelper);

    inject(Router)
      .events.pipe(
        filter((event) => event instanceof NavigationStart),
        takeUntilDestroyed(),
      )
      .subscribe(() => globalDialog.close());
  });
}
