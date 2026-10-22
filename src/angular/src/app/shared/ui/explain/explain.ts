import { Component, computed, DOCUMENT, effect, inject, input, viewChild } from '@angular/core';
import { injectT } from '@core/i18n';
import { Popover } from 'primeng/popover';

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
 * beside every figure that has ever confused someone.</p>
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

  protected readonly title = computed(() => this.t(`${this.key()}.title`));
  protected readonly body = computed(() => this.t(`${this.key()}.body`));

  /**
   * What a screen reader announces on the trigger.
   *
   * <p>Built from the title rather than a bare "help", because a page carrying nine of these would
   * otherwise offer nine identical buttons and no way to tell which figure each one belongs to.</p>
   */
  protected readonly ariaLabel = computed(() => `${this.title()} — ${this.t('common.help')}`);

  private readonly popover = viewChild.required(Popover);

  /**
   * Escape closes the help, and only the help.
   *
   * <p>PrimeNG's popover listens for Escape on the document, and so do the drawer and the dialog this sits
   * in: one keypress would close the order the help was opened beside. While the help is open the key is
   * taken on the way down (capture phase, ahead of the document's own listeners) wherever the focus is — on
   * the trigger, inside the help, or on the page after a tap on its text. With it closed, Escape goes on to
   * whatever is behind, as it always did.</p>
   */
  constructor() {
    const document = inject(DOCUMENT);
    effect((onCleanup) => {
      const popover = this.popover();
      if (!popover.overlayVisible()) return;
      const closeOnEscape = (event: KeyboardEvent) => {
        if (event.key !== 'Escape') return;
        event.stopPropagation();
        popover.hide();
      };
      document.addEventListener('keydown', closeOnEscape, { capture: true });
      onCleanup(() => document.removeEventListener('keydown', closeOnEscape, { capture: true }));
    });
  }
}
