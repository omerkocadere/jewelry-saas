import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { VaultSummaryDto } from '@core/api/models';
import { RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { VaultMovementDialog } from '../vault-movement-dialog/vault-movement-dialog';
import { GoldCoinCatalog, kindIcon, ValuableNamer } from '@shared/valuables/valuable';

/**
 * ⭐ "Kasamda ne var" — every drawer this user works, and what is in each.
 *
 * The one screen in this phase that exists *because* of the phone. A jeweler at the counter with a
 * customer waiting needs one number — how much fine gold is in the drawer — and needs it without
 * scrolling, tapping through, or waiting on a second request. So the list arrives with its contents
 * already in it, the fine-gold total is the largest thing on each card, and the button that records
 * a movement sits on the card rather than behind it.
 *
 * There is no table variant. On a desk the same cards simply sit in a grid: a drawer's contents are
 * a handful of unlike rows — pieces, grams, lira — and a table of them would need a column per unit,
 * which is a table with one number per column and nothing to sort by.
 */
@Component({
  selector: 'app-my-vault',
  imports: [
    CurrencyPipe,
    DecimalPipe,
    RouterLink,
    ButtonDirective,
    Skeleton,
    EmptyState,
    LoadError,
    PageHeader,
    VaultMovementDialog,
  ],
  templateUrl: './my-vault.html',
})
export class MyVault {
  private readonly api = inject(VaultsService);
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  // Injected but not read here: the drawer names its coins through ValuableNamer, and the catalog
  // has to be in flight before the first card paints or every coin row renders as "unknown" and
  // then flips.
  private readonly catalog = inject(GoldCoinCatalog);

  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getMyVaults(),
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

  protected readonly isEmpty = computed(
    () => !this.isLoading() && !this.isError() && this.vaults().length === 0,
  );

  protected readonly icon = kindIcon;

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

  /** True when the drawer holds nothing at all — a new drawer, or one that has been emptied. */
  protected isDrawerEmpty(vault: VaultSummaryDto): boolean {
    return vault.balances.length === 0 && vault.cashByCurrency.length === 0;
  }
}
