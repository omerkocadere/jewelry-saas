import { Component, computed, inject, input } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import type { VaultAssetRowDto, VaultAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { EmptyState } from '@shared/ui';
import { ValuableNamer, kindIcon, kindTone } from '@shared/valuables/valuable';
import { Card } from 'primeng/card';
import { registersHeld, type RegisterFigure } from '../register-figures';

/**
 * One drawer line with every decision already made — the shape the template prints straight.
 *
 * <p>The held rows and the in-transit rows are the same line drawn twice, differing only in the
 * glyph, so they are one projection and one template. They had been two copies of nineteen lines of
 * markup calling `namer.label()`, `namer.quantity()`, `icon()` and `tone()` from the template — four
 * calls per row, each re-run on every change-detection pass for figures that only move when the
 * payload does.</p>
 */
interface AssetRow {
  readonly key: string;
  readonly label: string;
  readonly quantity: string;
  readonly icon: string;
  readonly tone: string;

  /**
   * The one metal figure this row has, or none.
   *
   * <p>Silver holds no fine gold and gold no fine silver, so each row prints the one figure it has.
   * A nought under the other heading would read as worthless rather than as metal this column does
   * not measure.</p>
   */
  readonly fine: RegisterFigure | null;
}

/**
 * What the drawers hold — the metal, the money, and whatever is walking between two counters.
 *
 * <p><b>Every row is the has the shop counts it at</b>, not the metal assayed inside it: the tenant's own
 * has çarpanı for a çeyrek and its has milyemi for hurda, off the same board the Kasa card, a transfer and
 * a fiş read. The spread between that and the hallmark is the shop's margin rather than a cost, which is
 * why these figures stay visible to every role while the shelf's has does not.</p>
 *
 * <p><b>Money is a list of its own, never a row beside the grams.</b> Printed in the same column as
 * a metal figure it invites the one addition this whole screen refuses: lira and grams share no
 * scale, and neither do lira and dollars.</p>
 *
 * <p><b>In-transit gets its own block rather than being folded into the matching drawer row.</b>
 * A pending transfer is in the totals because the shop owns it, and on separate rows because it is
 * in no drawer: added to the row, the screen would print 25 gr where the çekmece card prints 20 and
 * neither figure would be wrong.</p>
 */
@Component({
  selector: 'app-vault-assets',
  imports: [EmptyState, FineGramPipe, SettlementPipe, Card, NgTemplateOutlet],
  templateUrl: './vault-assets.html',
})
export class VaultAssets {
  protected readonly t = injectT();
  private readonly namer = inject(ValuableNamer);

  readonly vault = input.required<VaultAssetsDto>();

  /** The has the drawers add up to, one line per register they hold. */
  protected readonly registers = computed(() =>
    registersHeld(this.vault().fineGoldGrams, this.vault().fineSilverGrams),
  );

  protected readonly held = computed(() =>
    this.vault().rows.map((row) =>
      this.toRow(row, kindIcon(row.asset.kind), kindTone(row.asset.kind)),
    ),
  );

  /** Drawn only when a transfer is actually in flight, which is far from every day. */
  protected readonly inTransit = computed(() =>
    this.vault().inTransit.map((row) => this.toRow(row, 'pi-arrows-h', 'text-muted-color')),
  );

  protected readonly isEmpty = computed(() => vaultIsEmpty(this.vault()));

  private toRow(row: VaultAssetRowDto, icon: string, tone: string): AssetRow {
    return {
      key: row.asset.assetKey,
      label: this.namer.label(row.asset),
      quantity: this.namer.quantity(row.asset, row.quantity),
      icon,
      tone,
      fine: fineFigureOf(row),
    };
  }
}

/** The row's own metal: gold if it holds any, else silver, else nothing — see {@link AssetRow.fine}. */
function fineFigureOf(row: VaultAssetRowDto): AssetRow['fine'] {
  return registersHeld(row.fineGoldGrams, row.fineSilverGrams)[0] ?? null;
}

/**
 * Nothing in the drawers — held, in flight, or in cash.
 *
 * Exported because the parent screen asks the same question with the shelves added, and a second
 * spelling of it there means the next thing a drawer can hold gets remembered in one file and not the
 * other.
 */
export function vaultIsEmpty(vault: VaultAssetsDto): boolean {
  return vault.rows.length === 0 && vault.inTransit.length === 0 && vault.cash.length === 0;
}
