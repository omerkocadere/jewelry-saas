import { Component, computed, inject, input } from '@angular/core';
import { ImpersonationManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
// `pButton` only — `ButtonModule` would drag `Button`/`ButtonLabel`/`ButtonIcon` into the eager
// bundle alongside it, and this badge renders inside AppShell.
import { ButtonDirective } from 'primeng/button';
import { Tooltip } from 'primeng/tooltip';

/**
 * "You are viewing another tenant's account" warning, shown while a SuperAdmin
 * impersonates a tenant user.
 *
 * AppShell renders it in two places — the topbar, and the sidebar footer in compact
 * mode. Those two were a verbatim copy of each other down to the `[dt]` token
 * overrides, which is why this is a component rather than markup in the shell.
 *
 * Division of labour: the caller decides *whether* it shows (it has the
 * `isImpersonating()` signal already, to lay out the space around it) and supplies the
 * outer spacing via a `class` on the element; the chrome and content live here.
 */
@Component({
  selector: 'app-impersonation-badge',
  imports: [ButtonDirective, Tooltip],
  templateUrl: './impersonation-badge.html',
  host: {
    // All of the badge's own chrome lives here. Callers add only placement — margin,
    // shadow, max-width — so the two mounts can't drift apart again.
    //
    // Surface, border and text all derive from one accent token. This was a numbered stop — a fixed
    // tone — so it stayed a bright cream box in the middle of a dark screen. `accent-warn-surface` /
    // `accent-warn-surface-edge` instead: the tinted-panel pair already holds the right stop per
    // scheme, so it reads as a warning over either surface without a second colour to keep in step.
    class:
      'flex items-center gap-2 px-2.5 py-2 rounded-xl bg-accent-warn-surface border border-accent-warn-surface-edge overflow-hidden',
  },
})
export class ImpersonationBadge {
  /**
   * When false the tenant name and the exit button are dropped, collapsing the badge to
   * just its eye icon. Used by the collapsed sidebar rail, where nothing else fits.
   */
  readonly showDetails = input(true);

  /** Side the exit button's tooltip opens on — away from the edge the badge is pinned to. */
  readonly tooltipPosition = input<'top' | 'bottom'>('top');

  protected readonly impersonation = inject(ImpersonationManager);
  protected readonly t = injectT();

  private readonly session = inject(SessionStore);

  /** Rendered as the badge's text and, when collapsed, as the icon's tooltip. */
  protected readonly viewingAsLabel = computed(() =>
    this.t('app.viewingAsTenant', { tenantName: this.session.user()?.tenantName ?? '' }),
  );

  /** Full name of the SuperAdmin who started the impersonation, or null when unknown. */
  protected readonly impersonatorName = computed(
    () => this.session.user()?.impersonatorName ?? null,
  );
}
