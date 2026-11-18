import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { VaultSummaryDto } from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { CLOSE_BUTTON_PROPS, DrawerScrollBlocker, injectModalHistory } from '@core/ui';
import { VaultContents } from '@shared/valuables/vault-contents/vault-contents';
import { ButtonDirective } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { RailTakings } from '../rail-takings/rail-takings';

/**
 * "Kasada ne var" — the button, and the panel it opens over the counter.
 *
 * <p><b>An overlay, not a section of the page.</b> The first version was a `<details>` inside the sell
 * basket, which reads well on a demo drawer of two rows and badly on a real one: a tenant holding
 * fourteen minted coins, seven karats of scrap and three currencies expands to twenty-four rows, and
 * every one of them pushes the kind buttons and the basket further down a 375 px screen. A drawer
 * scrolls inside itself and displaces nothing, so the cost of looking does not grow with the drawer's
 * contents.</p>
 *
 * <p><b>It belongs to the vault, not to either basket.</b> Hung off the drawer selector at the top of
 * the counter rather than inside "Kasanın Sattığı", which is what it used to be: the two baskets are
 * deliberately mirror images of each other, and an extra row in one of them broke that symmetry to
 * say something that was never about the sell side in the first place.</p>
 *
 * <p>The trigger carries no figures. A headline on it would have to pick one number out of grams,
 * lira and pieces — none of which add up to the others — and any pick reads as "this is what is in
 * the drawer". The full answer is one tap away and needs no editing.</p>
 *
 * <p>Trigger and panel are one component because they are one control: a caller that had to own a
 * boolean, wire it to a button and remember `appScrollBlocker` would be three chances to get an
 * overlay subtly wrong.</p>
 */
@Component({
  selector: 'app-vault-contents-drawer',
  imports: [ButtonDirective, DrawerModule, DrawerScrollBlocker, RailTakings, VaultContents],
  templateUrl: './vault-contents-drawer.html',
  // `display: contents`, so the trigger is laid out by the caller's own flex row rather than by this
  // tag. The drawer itself renders through PrimeNG's overlay and is unaffected either way.
  host: { class: 'contents' },
})
export class VaultContentsDrawer {
  private readonly sales = inject(SalesService);
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;
  protected readonly t = injectT();

  /** The drawer being worked out of. Null while the counter is still deciding which one. */
  readonly vault = input.required<VaultSummaryDto | null>();

  protected readonly visible = signal(false);

  constructor() {
    // Back closes the panel instead of leaving the counter — the same rule every modal here follows.
    injectModalHistory(this.visible);
  }

  /**
   * Today's rails, asked for only once the panel is open.
   *
   * <p>The counter renders this component on every sale and the takings are behind a tap, so a
   * standing request would buy a query nobody asked for. `undefined` params is the one way to say
   * "fetch nothing yet" — `null` is a value, and the request would go out.</p>
   *
   * <p>Errors are suppressed: the panel is a glance at a drawer, and a blip must not throw red over a
   * sale in progress. {@link RailTakings.failed} says so in the block itself instead.</p>
   */
  private readonly railsResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.sales.getVaultRailTakings(suppressErrors()),
  });

  /**
   * This drawer's slice of the answer.
   *
   * <p>The endpoint answers for every drawer the user can reach, which is one request either way and
   * lets the Kasa screen draw its whole list from a single call. Here it costs a `find` over a handful of rows
   * — cheaper than a second endpoint for the same question asked one drawer at a time.</p>
   */
  protected readonly rails = computed(() => {
    const vaultId = this.vault()?.id;
    if (vaultId === undefined || !this.railsResource.hasValue()) return null;

    return this.railsResource.value().find((row) => row.vaultId === vaultId) ?? null;
  });

  protected readonly railsFailed = computed(() => this.railsResource.status() === 'error');
}
