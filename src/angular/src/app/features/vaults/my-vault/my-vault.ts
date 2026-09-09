import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { VaultRailTakingsDto, VaultSummaryDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { RailTakings } from '@features/pos/shared/rail-takings/rail-takings';
import { EmptyState, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { VaultContents } from '@shared/valuables/vault-contents/vault-contents';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Skeleton } from 'primeng/skeleton';
import { VaultMovementDialog } from '../vault-movement-dialog/vault-movement-dialog';

/**
 * ⭐ "Kasamda ne var" — every drawer this user works, and what is in each.
 *
 * <p>The one screen in this phase that exists *because* of the phone. A jeweler at the counter with a
 * customer waiting needs one number — how much fine gold is in the drawer — and needs it without
 * scrolling, tapping through, or waiting on a second request. So the list arrives with its contents
 * already in it, and the button that records a movement sits on the card rather than behind it.</p>
 *
 * <p>There is no table variant. On a desk the same cards simply sit in a grid: a drawer's contents are
 * a handful of unlike rows — pieces, grams, lira — and a table of them would need a column per unit,
 * which is a table with one number per column and nothing to sort by.</p>
 *
 * <p>The contents themselves are {@link VaultContents}, shared with the POS counter. This screen owns
 * only the frame around them: which drawers, their names, and the way in to a movement.</p>
 *
 * <p><b>Holdings are not the whole day.</b> Card and havale money never reaches a `VaultMovement` — it
 * is at the bank — so a screen showing only what is in the çekmece said nothing at all about a card
 * sale that had just happened at this counter. {@link RailTakings} carries that, and this screen asks
 * for every drawer's rails <b>in one request</b>: the block used to own a resource per card, so six
 * drawers meant six summary calls and each of those ran three aggregates.</p>
 */
@Component({
  selector: 'app-my-vault',
  imports: [
    RouterLink,
    ButtonDirective,
    Skeleton,
    EmptyState,
    GuideDrawer,
    LoadError,
    PageHeader,
    RailTakings,
    VaultContents,
    VaultMovementDialog,
    Card,
  ],
  templateUrl: './my-vault.html',
})
export class MyVault {
  private readonly api = inject(VaultsService);
  private readonly salesApi = inject(SalesService);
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

  // `hasValue()`, not `value() ?? []`: in Angular 22 `value()` THROWS while the resource is in an
  // error state, so `??` never runs and the throw aborts change detection — the screen freezes on its
  // skeleton and the error panel never renders.
  protected readonly vaults = computed<VaultSummaryDto[]>(() =>
    this.resource.hasValue() ? this.resource.value() : [],
  );

  protected readonly isLoading = computed(
    () => this.resource.isLoading() || this.catalog.isLoading(),
  );

  protected readonly isError = computed(() => this.resource.status() === 'error');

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

  /**
   * The rails keyed by drawer, so a card reads its own slice without scanning the list.
   *
   * <p>A `Map` rather than a `find` per card: the lookup is in a template binding, so it runs for
   * every card on every change-detection pass, and building it once per answer is what keeps that
   * O(1). Drawers that took nothing on the rails are simply absent — the server omits them, and the
   * block leaves those cards entirely.</p>
   */
  private readonly railsByVault = computed(() => {
    const takings = this.railsResource.hasValue() ? this.railsResource.value() : [];

    return new Map(takings.map((row) => [row.vaultId, row]));
  });

  protected railsFor(vaultId: number): VaultRailTakingsDto | null {
    return this.railsByVault().get(vaultId) ?? null;
  }

  protected readonly railsFailed = computed(() => this.railsResource.status() === 'error');

  protected readonly isEmpty = computed(
    () => !this.isLoading() && !this.isError() && this.vaults().length === 0,
  );

  /**
   * Whether to offer the way out of an empty screen.
   *
   * `isTenantAdmin`, not `isAnyAdmin`: `/my-vault/manage` sits behind `adminGuard`, which reads
   * exactly this role. A SuperAdmin shown the button would be bounced to `/home`.
   */
  protected readonly isAdmin = inject(SessionStore).isTenantAdmin;

  protected reload(): void {
    this.resource.reload();
  }

  // ── Recording a movement ─────────────────────────────────────────────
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
