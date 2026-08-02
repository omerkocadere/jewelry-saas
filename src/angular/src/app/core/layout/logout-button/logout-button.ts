import { booleanAttribute, Component, inject, input } from '@angular/core';
import { AuthManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';
import { Tooltip } from 'primeng/tooltip';

/**
 * The "log out" affordance, in both places AppShell offers it as a button: the mobile drawer's
 * footer and the normal sidebar's footer. (Compact mode offers it only through the avatar menu.)
 *
 * One component rather than the copies this replaces. They were the same button — `pButton`,
 * `severity="danger"`, `variant="text"`, `pi pi-sign-out` — and had already drifted: the drawer copy
 * had neither a tooltip nor an `aria-label`, so on the one shell reached by touch it announced as an
 * unlabelled button. This is the de-duplication `NavToggle` and `ImpersonationBadge` already got;
 * this button was simply left behind.
 */
@Component({
  selector: 'app-logout-button',
  imports: [ButtonDirective, Tooltip],
  templateUrl: './logout-button.html',
  // 'display: contents': callers size this button themselves, so the host must not sit between it
  // and their layout.
  host: { class: 'contents' },
})
export class LogoutButton {
  /**
   * Drop the label, keeping the full-width footer shape. The collapsed rail, which has the width for
   * the button but not for the word.
   *
   * Deliberately not PrimeNG's own `iconOnly`: that also imposes a fixed 2.5rem square, and PrimeNG's
   * CSS layer is ordered after Tailwind's utilities, so it would beat the `w-full` this needs.
   */
  readonly labelHidden = input(false, { transform: booleanAttribute });

  // Injected rather than emitted: logging out is not a decision the surrounding layout takes part
  // in, and AuthManager.logout() already owns the whole teardown (cross-tab broadcast, store resets,
  // redirect). An output would only make the call sites forward it verbatim.
  protected readonly auth = inject(AuthManager);
  protected readonly t = injectT();
}
