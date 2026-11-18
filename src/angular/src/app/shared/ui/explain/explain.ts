import { Component, computed, input, viewChild } from '@angular/core';
import { injectT } from '@core/i18n';
import { Popover } from 'primeng/popover';
import { closePopoverOnEscape } from './popover-escape';

/**
 * The "?" beside a figure — what this number is, in two sentences.
 *
 * <p><b>Not a tooltip.</b> `pTooltip` opens on hover, and the jeweler this app is built for is holding
 * a phone: there is no hover, so the explanation would simply never appear on the screen that needs it
 * most. A popover opens on tap, closes on escape, keeps focus inside itself, and puts
 * `aria-expanded` on the trigger — all of which PrimeNG already does.</p>
 *
 * <p><b>Text comes from i18n, never from the call site.</b> One {@link key} resolves to
 * `{key}.title` and `{key}.body`, so a screen cannot quietly ship a Turkish sentence a German user
 * will read. It also keeps the call site to one line, which is what makes it cheap enough to put
 * beside every figure that has ever confused someone. A rule with a number the tenant sets takes that
 * number through {@link params} — the words stay in i18n, only the figure comes from the call site.</p>
 *
 * <p>For "what is this whole screen for", use `app-guide-drawer` instead — a popover holding six
 * paragraphs is a drawer that forgot what it was.</p>
 *
 * @example
 * ```html
 * Kalan birimi <app-explain key="sale.help.residualUnit" />
 * ```
 */
@Component({
  selector: 'app-explain',
  imports: [Popover],
  templateUrl: './explain.html',
})
export class Explain {
  protected readonly t = injectT();

  /** The i18n prefix. `{key}.title` names the figure; `{key}.body` explains it. */
  readonly key = input.required<string>();

  /** The figures the words name (`{{days}}`), for a rule the tenant sets — "en fazla 10 gün arayla". */
  readonly params = input<Record<string, unknown>>();

  protected readonly title = computed(() => this.t(`${this.key()}.title`, this.params()));
  protected readonly body = computed(() => this.t(`${this.key()}.body`, this.params()));

  /**
   * What a screen reader announces on the trigger.
   *
   * <p>Built from the title rather than a bare "help", because a page carrying nine of these would
   * otherwise offer nine identical buttons and no way to tell which figure each one belongs to.</p>
   */
  protected readonly ariaLabel = computed(() => `${this.title()} — ${this.t('common.help')}`);

  private readonly popover = viewChild.required(Popover);

  /**
   * Escape closes the help, and only the help: the drawer or dialog it sits in also listens for the key
   * ({@link closePopoverOnEscape}).
   */
  constructor() {
    closePopoverOnEscape(this.popover);
  }
}
