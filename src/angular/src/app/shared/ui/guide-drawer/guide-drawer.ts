import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { injectT } from '@core/i18n';
import { CLOSE_BUTTON_PROPS, DrawerScrollBlocker, injectModalHistory } from '@core/ui';
import { ButtonDirective } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';

/**
 * The "?" in a screen's header — what this screen is for, read on demand.
 *
 * <p><b>A drawer rather than an onboarding tour.</b> Tours interrupt the one thing the user came to
 * do and get dismissed on the first run, taking their content with them; a drawer is still there in
 * six months when somebody finally asks what a figure means. Lifted out of `ai-studio-guide`, which
 * arrived at this shape first and keeps its own copy of it — the behaviour is shared here, the words
 * stay with each screen.</p>
 *
 * <p><b>Behaviour, not content.</b> The host projects its own sections, because there is no useful
 * abstraction over "what this screen does" — every attempt at one produces a page that restates its
 * own controls. What is worth sharing is the parts that are wrong when they differ: the trigger's
 * shape, full width on a phone, the back button closing it instead of leaving the screen, and the
 * page behind it not scrolling while it is open.</p>
 *
 * @example
 * ```html
 * <app-guide-drawer [title]="t('vaultPosition.guide.title')">
 *   <section>
 *     <h3 class="text-color mb-1 font-semibold">{{ t('vaultPosition.guide.costTitle') }}</h3>
 *     <p class="text-muted-color">{{ t('vaultPosition.guide.costBody') }}</p>
 *   </section>
 * </app-guide-drawer>
 * ```
 */
@Component({
  selector: 'app-guide-drawer',
  imports: [ButtonDirective, DrawerModule, DrawerScrollBlocker],
  templateUrl: './guide-drawer.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GuideDrawer {
  protected readonly t = injectT();
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;

  /** The drawer's heading, and what the trigger announces to a screen reader. */
  readonly title = input.required<string>();

  /**
   * Two-way, so a screen can open its own guide — the empty state of a page nobody has set up yet is
   * the one place worth pointing at it rather than waiting to be asked.
   */
  readonly visible = model(false);

  constructor() {
    // Back closes the drawer instead of leaving the screen behind it. Without this, a phone user
    // reading the guide taps back once and loses the page they were trying to understand.
    injectModalHistory(this.visible);
  }
}
