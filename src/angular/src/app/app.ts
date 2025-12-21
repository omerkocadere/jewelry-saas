import { Component, inject, signal } from '@angular/core';
import { NavigationStart, Router, RouterOutlet } from '@angular/router';
import { BlockUI } from 'primeng/blockui';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { ToastModule } from 'primeng/toast';
import { ConfirmationHelper } from './core/services/confirmation.helper';
import { SessionStore } from './core/state';
import { DialogStore } from './core/ui/dialog.store';
import { ErrorStore } from './core/ui/error.store';
import { DecorativeLine } from './shared/components/decorative-line/decorative-line';

@Component({
  selector: 'app-root',
  imports: [
    RouterOutlet,

    ButtonModule,
    ToastModule,
    ConfirmDialogModule,
    DialogModule,
    BlockUI,
    DecorativeLine,
    DialogModule,
    ConfirmDialogModule,
  ],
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
    this.router.events.subscribe((event) => {
      if (event instanceof NavigationStart) {
        this.errorStore.clearErrors();
        // Optionally, you can also close the dialog:
        // this.dialog.close();
      }
    });
  }
}
