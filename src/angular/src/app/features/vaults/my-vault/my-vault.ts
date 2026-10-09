import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { PureGoldRateQuoteDto, VaultRailTakingsDto, VaultSummaryDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { valueOr } from '@core/utils/resource-value';
import { RailTakings } from '@features/pos/shared/rail-takings/rail-takings';
import { RateLines } from '@shared/valuables/rate-lines/rate-lines';
import { EmptyState, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { VaultContents } from '@shared/valuables/vault-contents/vault-contents';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Skeleton } from 'primeng/skeleton';
import { VaultMovementDialog } from '../vault-movement-dialog/vault-movement-dialog';

/**
 * Kasa — every drawer this user works, and what is in each, measured in has.
 *
 * <p>The screen that exists <i>because</i> of the phone. A jeweler at the counter with a customer
 * waiting needs one number — how much has altın is in the drawer — and needs it without scrolling,
 * tapping through, or waiting on a second request. So the list arrives with its contents already
 * valued, and the way into a drawer's history and the way to record a movement both sit on its
 * card.</p>
 *
 * <p>There is no table variant. On a desk the same cards simply sit in a grid: a drawer's contents are
 * a handful of unlike rows — pieces, grams, lira — and they only line up once each is has, which the
 * card already does.</p>
 *
 * <p><b>Both card actions are on every card, for every role, and that is the server's rule rather
 * than a guess.</b> `GET /api/Vaults/mine` answers only the active drawers the caller is assigned
 * to (every one, for an admin), and reading a drawer's history and recording a movement against it
 * are allowed by exactly that assignment. A card on this screen is therefore one its reader may both
 * open and write to; a gate here would only restate the answer the list already is.</p>
 *
 * <p><b>Holdings are not the whole day.</b> Card and havale money never reaches a drawer — it is at
 * the bank — so {@link RailTakings} carries it, and this screen asks for every drawer's rails in one
 * request rather than one per card.</p>
 */
@Component({
  selector: 'app-my-vault',
  imports: [
    RouterLink,
    ButtonDirective,
    Card,
    Skeleton,
    EmptyState,
    GuideDrawer,
    LoadError,
    PageHeader,
    RailTakings,
    RateLines,
    VaultContents,
    VaultMovementDialog,
  ],
  templateUrl: './my-vault.html',
})
export class MyVault {
  private readonly api = inject(VaultsService);
  private readonly salesApi = inject(SalesService);
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();

  // Injected but not read here: the cards name their coins through `ValuableNamer`, and the catalog
  // has to be in flight before the first card paints or every coin row renders as "unknown" and
  // then flips.
  private readonly catalog = inject(GoldCoinCatalog);

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getMyVaults(suppressErrors()),
  });

  protected readonly vaults = valueOr(this.resource, [] as VaultSummaryDto[]);

  /**
   * What the cash on the cards was divided by, once for all of them: the rate is the shop's, so every
   * card that holds that currency carries the same quote. One line per currency, the newest reading.
   */
  protected readonly rates = computed(() => {
    const latest = new Map<string, PureGoldRateQuoteDto>();

    for (const rate of this.vaults().flatMap((vault) => vault.rates)) {
      const seen = latest.get(rate.currency);

      if (!seen || (rate.asOf ?? '') > (seen.asOf ?? '')) latest.set(rate.currency, rate);
    }

    return [...latest.values()];
  });

  /**
   * The first load, and only that. A refresh keeps the cards on screen — their figures are a moment
   * old, not wrong — and spins the refresh button instead of blanking the page to a skeleton.
   */
  protected readonly isFirstLoad = computed(
    () => (this.resource.isLoading() && !this.resource.hasValue()) || this.catalog.isLoading(),
  );

  protected readonly isRefreshing = this.resource.isLoading;

  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected readonly isEmpty = computed(
    () => this.resource.hasValue() && this.vaults().length === 0,
  );

  /**
   * Today's rails for every drawer at once.
   *
   * <p>Errors are suppressed rather than toasted: the rails are secondary to what this screen is for,
   * and a network blip while a jeweler checks a drawer must not throw red over the holdings that did
   * arrive. Each card says the summary is missing instead — see {@link RailTakings.failed}.</p>
   */
  private readonly railsResource = rxResource({
    params: () => ({}),
    stream: () => this.salesApi.getVaultRailTakings(suppressErrors()),
  });

  private readonly rails = valueOr(this.railsResource, [] as VaultRailTakingsDto[]);

  /**
   * The rails keyed by drawer, so a card reads its own slice without scanning the list — the lookup
   * is a template binding and runs for every card on every pass.
   */
  private readonly railsByVault = computed(
    () => new Map(this.rails().map((row) => [row.vaultId, row])),
  );

  protected railsFor(vaultId: number): VaultRailTakingsDto | null {
    return this.railsByVault().get(vaultId) ?? null;
  }

  protected readonly railsFailed = computed(() => this.railsResource.status() === 'error');

  /**
   * Whether to offer the way out of an empty screen.
   *
   * `isTenantAdmin`, not `isAnyAdmin`: `/my-vault/manage` sits behind `adminGuard`, which reads
   * exactly this role. A SuperAdmin shown the button would be bounced to `/home`.
   */
  protected readonly isAdmin = this.session.isTenantAdmin;

  /**
   * The guide's topics, in reading order.
   *
   * <p>The last one explains why the day's işlem kârı is not the change in the drawer's has — a
   * figure only the readers who see işlem kârı have, so it is left out for everyone else, as on the
   * day summary.</p>
   */
  protected readonly guideSections = computed(() =>
    this.session.canSeeEarnings()
      ? ['whatIsAVault', 'inHas', 'actions', 'vaultChange']
      : ['whatIsAVault', 'inHas', 'actions'],
  );

  /** Everything on the screen, again: the has figures move with the rate, the rails with the day. */
  protected reload(): void {
    this.resource.reload();
    this.railsResource.reload();
  }

  // ── Recording a movement ─────────────────────────────────────────────
  /** The words beside a drawer's two icons — only where a card has room for them. */
  protected readonly actionLabelsVisible = mediaQuerySignal(BREAKPOINT.atLeastLg);

  protected readonly dialogVisible = signal(false);
  protected readonly activeVault = signal<VaultSummaryDto | null>(null);

  protected openMovementDialog(vault: VaultSummaryDto): void {
    this.activeVault.set(vault);
    this.dialogVisible.set(true);
  }

  protected onMovementRecorded(): void {
    this.resource.reload();
  }
}
