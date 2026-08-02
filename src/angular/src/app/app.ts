import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, GlobalDialogHelper } from '@core/ui';
// Deep import, not the `@shared/ui` barrel. This is the root component, so whatever the barrel drags
// in lands in the *initial* bundle. Measured: routing a single import through the barrel took main
// from 254 kB to 374 kB raw (42.8 → 62.3 kB transfer) — the re-exported cards and panels pull PrimeNG
// table/chart machinery that nothing on the first paint uses. Lazy features can use the barrel.
import { AlertDialog } from '@shared/ui/alert-dialog/alert-dialog';
import { AutoFocus } from 'primeng/autofocus';
import { ButtonDirective } from 'primeng/button';
import { InputText } from 'primeng/inputtext';
import { Toast } from 'primeng/toast';

/**
 * Root component — a pure view host. It owns no app-wide wiring: eager service construction and the
 * navigation-time state reset are environment providers in `app.config.ts`, so they run at bootstrap
 * regardless of what is rendered and stay testable without mounting a component.
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, AutoFocus, ButtonDirective, Toast, AlertDialog, InputText],
  templateUrl: './app.html',
})
export class App {
  protected readonly t = injectT();

  // The two global overlays render here rather than in a layout, because every feature reaches them
  // through the helper and only the root component is mounted on every route, authenticated or not.
  // Injected directly rather than through CoreContext: this component *hosts* the overlays (and
  // CoreContext does not expose GlobalDialogHelper at all) — the CoreContext rule is for consumers.
  protected readonly globalDialogHelper = inject(GlobalDialogHelper);
  protected readonly confirmDialogHelper = inject(ConfirmDialogHelper);
}
