import { booleanAttribute, Component, computed, input } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { Card } from 'primeng/card';

/**
 * "There is nothing here" — the one place that sentence is drawn.
 *
 * <p>`docs/DESIGN-SYSTEM.md` has described two empty shapes for a long time, and every screen copied
 * them by hand. Sixteen copies drifted: three icon sizes, four paddings, and — the reason this exists
 * — a `/my-vault/manage` with no vaults that told the admin "Kasa bulunamadı" and gave them nothing to
 * press. A shape nobody owns is a shape nobody can fix in one place.</p>
 *
 * <p><b>{@link framed} is what the doc calls "does the user need a way out".</b> Off, it is the quiet
 * block that sits in a table's `#emptymessage` or under a list. On, it is the card a page becomes when
 * the page *is* this panel — bigger, centred, with room for a CTA.</p>
 *
 * <p>An explicit input rather than "is anything projected": Angular can only answer that by inspecting
 * the projected DOM, and a `@if` around the button leaves a comment node behind that reads as content.
 * The caller knows which shape it wants; asking is cheaper than guessing wrong.</p>
 *
 * @example
 * ```html
 * <app-empty-state framed icon="pi pi-inbox" [title]="t('vault.noneTitle')" [message]="t('vault.none')">
 *   <button pButton (click)="openCreate()"><i class="pi pi-plus"></i>{{ t('vault.create') }}</button>
 * </app-empty-state>
 * ```
 */
@Component({
  selector: 'app-empty-state',
  imports: [Card, NgTemplateOutlet],
  templateUrl: './empty-state.html',
})
export class EmptyState {
  /**
   * Names what ran out — `pi-images` for a library, `pi-star` for favourites. The default is the
   * design system's generic one.
   */
  readonly icon = input('pi pi-inbox');

  /** A headline above the message. Framed panels usually carry one; inline blocks rarely do. */
  readonly title = input<string>();

  readonly message = input.required<string>();

  /** The card shape, for a page that is nothing but this panel. See the class comment. */
  readonly framed = input(false, { transform: booleanAttribute });

  /**
   * The framed shape is a whole page and gets the air; the inline one sits between other content and
   * would push it apart.
   */
  protected readonly padding = computed(() => (this.framed() ? 'px-4 py-16' : 'py-12'));
}
