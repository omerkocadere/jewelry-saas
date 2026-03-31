import { Component, computed, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterOutlet } from '@angular/router';
import { injectT } from '@core/i18n';
import { ErrorStore } from '@core/ui';
import { Button } from 'primeng/button';
import { Dialog } from 'primeng/dialog';
import { InputText } from 'primeng/inputtext';
import { Toast } from 'primeng/toast';
import { filter } from 'rxjs';
import { ConfirmDialogHelper } from './core/services/confirm-dialog.helper';
import { GlobalDialogHelper } from './core/services/global-dialog.helper';
import { SessionStore } from './core/state';
import { DecorativeLine } from './shared/components/decorative-line/decorative-line';

const SEVERITY_COLOR_MAP: Record<string, string> = {
  error: 'text-red-500',
  warn: 'text-yellow-500',
  info: 'text-blue-500',
  success: 'text-green-500',
  help: 'text-purple-500',
};

const SEVERITY_ICON_MAP: Record<string, string> = {
  error: 'pi pi-times-circle',
  warn: 'pi pi-exclamation-circle',
  info: 'pi pi-info-circle',
  success: 'pi pi-check-circle',
  help: 'pi pi-question-circle',
};

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Button, Toast, Dialog, DecorativeLine, InputText],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  // Translation function
  protected readonly t = injectT();

  // Authentication check for layout
  readonly session = inject(SessionStore);

  // Global Dialog State
  readonly globalDialogHelper = inject(GlobalDialogHelper);

  // Global BlockUI State (for confirmation operations)
  readonly confirmDialogHelper = inject(ConfirmDialogHelper);

  readonly confirmationSeverityColor = computed(
    () => SEVERITY_COLOR_MAP[this.confirmDialogHelper.config()?.severity ?? ''] ?? 'text-slate-500',
  );

  readonly confirmationIcon = computed(() => {
    const cfg = this.confirmDialogHelper.config();
    return cfg?.icon ?? SEVERITY_ICON_MAP[cfg?.severity ?? ''] ?? 'pi pi-circle';
  });

  readonly globalDialogIcon = computed(
    () => SEVERITY_ICON_MAP[this.globalDialogHelper.severity() ?? ''] ?? 'pi pi-circle',
  );

  readonly globalDialogSeverityColor = computed(
    () => SEVERITY_COLOR_MAP[this.globalDialogHelper.severity() ?? ''] ?? 'text-slate-400',
  );

  // Private Injections
  private readonly router = inject(Router);
  private readonly errorStore = inject(ErrorStore);

  constructor() {
    // When the page changes (navigation starts), clear old errors
    // Global Navigation Listener
    this.router.events
      .pipe(
        // Only capture navigation START events
        filter((event) => event instanceof NavigationStart),
        takeUntilDestroyed(),
      )
      .subscribe((event) => {
        this.errorStore.clearErrors();
        // Optionally, you can also close the dialog:
        this.globalDialogHelper.close();
      });
  }
}
