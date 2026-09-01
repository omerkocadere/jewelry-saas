import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, numberAttribute } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { GetMovementsParams, VaultMovementDto } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { InfiniteScroll, TableState } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, GuideDrawer, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog, kindIcon, ValuableNamer } from '@shared/valuables/valuable';

/**
 * One drawer's history, newest first.
 *
 * A running list with one signed quantity column rather than separate in and out columns: this is
 * the shop looking at what happened, not a document handed to anyone, and a phone has room for one
 * number per row. The word beside it carries the direction — colour never does that alone.
 */
@Component({
  selector: 'app-vault-movements',
  imports: [
    GuideDrawer,
    DatePipe,
    EmptyState,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    PageHeader,
  ],
  providers: [TableState],
  templateUrl: './vault-movements.html',
})
export class VaultMovements {
  private readonly api = inject(VaultsService);
  private readonly catalog = inject(GoldCoinCatalog);
  protected readonly namer = inject(ValuableNamer);
  protected readonly movements = inject(TableState<VaultMovementDto>);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  private readonly vaultResource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getVaultSummary(params.id),
  });

  protected readonly vault = valueOr(this.vaultResource, null);

  protected readonly isLoading = computed(
    () => this.vaultResource.isLoading() || this.catalog.isLoading(),
  );

  protected readonly icon = kindIcon;

  constructor() {
    // Always accumulating: a drawer's history reads as one list on every screen size, and a
    // paginator would page the history rather than the page, which nobody expects here.
    this.movements.withInfiniteScroll().connectSource({
      criteria: computed(() => ({ vaultId: this.id() })),
      params: (_, page): GetMovementsParams => ({ ...page }),
      // Suppressed because the template renders the failure inline — otherwise one failed page
      // reaches the user twice. The header's summary fetch is NOT suppressed: it has no inline
      // error state, so the toast is its only report.
      fetch: (params) => this.api.getMovements(this.id(), params, suppressErrors()),
    });
  }

  protected quantityClass(quantity: number): string {
    return quantity > 0 ? 'text-accent-success' : 'text-accent-error';
  }

  /**
   * The quantity with an explicit sign: `+5 adet`, `−12.400,00 ₺`.
   *
   * A sign rather than a word beside it. Direction is already what most movement types mean — a
   * "Çıkış" row labelled "Çıkış" twice is a stutter — but it cannot be left to colour alone, which
   * never carries meaning by itself. A leading sign is text, reads at a glance, and stays correct
   * for the one type whose name does not imply a direction: a count adjustment.
   */
  protected signedQuantity(movement: VaultMovementDto): string {
    const magnitude = this.namer.quantity(movement.asset, Math.abs(movement.quantity));

    // U+2212 MINUS SIGN, not a hyphen: it aligns with the digits in a tabular-nums column.
    return `${movement.quantity > 0 ? '+' : '−'}${magnitude}`;
  }
}
