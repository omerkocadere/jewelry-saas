import { Component, computed, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterOutlet } from '@angular/router';
import { injectT } from '@core/i18n';
import { NotificationManager } from '@core/services/notification-manager';
import { ErrorStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { Button } from 'primeng/button';
import { Dialog } from 'primeng/dialog';
import { InputText } from 'primeng/inputtext';
import { Toast } from 'primeng/toast';
import { filter } from 'rxjs';
import { SessionStore } from './core/state';
import { GlobalDialogHelper } from './core/ui/global-dialog.helper';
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

// Resolve a severity to its Tailwind color / PrimeNG icon, falling back when the
// severity is missing or unmapped. Shared by the confirm dialog and global dialog.
const severityColor = (severity: string | undefined, fallback: string): string =>
  SEVERITY_COLOR_MAP[severity ?? ''] ?? fallback;
const severityIcon = (severity: string | undefined, fallback = 'pi pi-circle'): string =>
  SEVERITY_ICON_MAP[severity ?? ''] ?? fallback;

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

  readonly confirmationSeverityColor = computed(() =>
    severityColor(this.confirmDialogHelper.config()?.severity, 'text-slate-500'),
  );

  readonly confirmationIcon = computed(() => {
    const cfg = this.confirmDialogHelper.config();
    // An explicit icon on the config wins; otherwise derive it from the severity.
    return cfg?.icon ?? severityIcon(cfg?.severity);
  });

  readonly globalDialogIcon = computed(() => severityIcon(this.globalDialogHelper.severity()));

  readonly globalDialogSeverityColor = computed(() =>
    severityColor(this.globalDialogHelper.severity(), 'text-slate-400'),
  );

  // Private Injections
  private readonly router = inject(Router);
  private readonly errorStore = inject(ErrorStore);

  constructor() {
    // Eagerly construct the notification manager so the SSE stream connects as soon
    // as the user authenticates, regardless of which layout mode (compact/normal) is
    // active. Injected purely for its side effect — no reference is kept.
    inject(NotificationManager);

    // When the page changes (navigation starts), clear old errors
    // Global Navigation Listener
    this.router.events
      .pipe(
        // Only capture navigation START events
        filter((event) => event instanceof NavigationStart),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.errorStore.clearErrors();
        // Optionally, you can also close the dialog:
        this.globalDialogHelper.close();
      });
  }
}
