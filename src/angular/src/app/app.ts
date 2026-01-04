import { CommonModule } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterOutlet } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { ToastModule } from 'primeng/toast';
import { ConfirmationHelper } from './core/services/confirmation.helper';
import { SessionStore } from './core/state';
import { DialogStore } from './core/ui/dialog.store';
import { DecorativeLine } from './shared/components/decorative-line/decorative-line';
import { ErrorStore } from '@core/ui';
import { filter } from 'rxjs';

@Component({
  selector: 'app-root',
  imports: [CommonModule, RouterOutlet, ButtonModule, ToastModule, DialogModule, DecorativeLine],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  protected readonly title = signal('angular');
  // Authentication check for layout
  readonly session = inject(SessionStore);

  // Global Dialog State
  readonly dialog = inject(DialogStore);

  // Global BlockUI State (for confirmation operations)
  readonly confirmationHelper = inject(ConfirmationHelper);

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
        takeUntilDestroyed()
      )
      .subscribe((event) => {
        this.errorStore.clearErrors();
        // Optionally, you can also close the dialog:
        // this.dialog.close();
      });
  }
}
