import { formatNumber } from '@angular/common';
import { inject, Injectable, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type { GoldCoinDto, Karat, ValuableKind, ValuableRefDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { computed } from '@angular/core';

/**
 * The kinds a drawer holds, in the order the sales call listed them — scrap first, because it is
 * what walks in the door most.
 *
 * Mirrors `Domain/Valuables/ValuableKind.cs`. An explicit list rather than the generated enum object
 * so the order is ours rather than the compiler's.
 */
export const VALUABLE_KINDS: readonly ValuableKind[] = [
  'ScrapGold',
  'GoldCoin',
  'GoldBar',
  'Cash',
  'ScrapSilver',
] as const;

/** The karats each metal kind may be held at. Mirrors `KaratFineness.GoldKarats` / `SilverKarats`. */
export const GOLD_KARATS: readonly Karat[] = [
  '8K',
  '10K',
  '14K',
  '18K',
  '21K',
  '22K',
  '24K',
] as const;
export const SILVER_KARATS: readonly Karat[] = ['800', '835', '925', '999'] as const;

/** The icon a kind gets, so a drawer reads at a glance on a phone. */
const KIND_ICONS: Record<ValuableKind, string> = {
  Cash: 'pi-money-bill',
  GoldCoin: 'pi-circle-fill',
  ScrapGold: 'pi-replay',
  GoldBar: 'pi-bookmark-fill',
  ScrapSilver: 'pi-replay',
};

export function kindIcon(kind: ValuableKind): string {
  return KIND_ICONS[kind];
}

/** True when the kind is counted in pieces rather than weighed or counted as money. */
export function isCountedInPieces(kind: ValuableKind): boolean {
  return kind === 'GoldCoin';
}

/** True when the kind is weighed in grams. */
export function isWeighed(kind: ValuableKind): boolean {
  return kind === 'ScrapGold' || kind === 'GoldBar' || kind === 'ScrapSilver';
}

/**
 * Which second step a kind needs — exactly one of the three, always.
 *
 * Mirrors `ValuableRef.IsValid()`. Kept here rather than in each picker because a screen that got it
 * wrong would offer 22-karat lira, and the only thing that says so is a 400 after the seller has
 * filled the rest of the form in.
 */
export function needsCurrency(kind: ValuableKind): boolean {
  return kind === 'Cash';
}

export function needsCoin(kind: ValuableKind): boolean {
  return kind === 'GoldCoin';
}

export function needsPurity(kind: ValuableKind): boolean {
  return !needsCurrency(kind) && !needsCoin(kind);
}

/**
 * The minted-coin catalog, fetched once and shared.
 *
 * `providedIn: 'root'` rather than per-component: the drawer list, the drawer card and the movement
 * dialog all name coins, and three copies would be three requests for eight rows that change about
 * never. The backend caches it too — this is about the round trip, not the query.
 */
@Injectable({ providedIn: 'root' })
export class GoldCoinCatalog {
  private readonly api = inject(GoldCoinsService);

  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getGoldCoins(),
  });

  /**
   * Every coin, retired ones included — a drawer that holds one still has to name it.
   *
   * `hasValue()`, not `value() ?? []`: in Angular 22 `value()` THROWS while the resource is in an
   * error state, so `??` never runs. This catalog is injected by the POS counter, the drawer screens
   * and every picker — one failed catalog request would have thrown inside change detection and taken
   * all of them down together instead of degrading to unnamed coins.
   */
  readonly coins = computed<GoldCoinDto[]>(() =>
    this.resource.hasValue() ? this.resource.value() : [],
  );

  /**
   * The coins a picker may offer.
   *
   * Retired coins are dropped here and only here: offering one invites a drawer row for a coin whose
   * price nobody quotes, while filtering them out of {@link byId} would leave the shop's own metal
   * rendering as "unknown".
   */
  readonly selectableCoins = computed(() => this.coins().filter((c) => c.isActive));

  readonly byId = computed(() => new Map(this.coins().map((c) => [c.id, c])));

  readonly isLoading = computed(() => this.resource.isLoading());
}

/**
 * Names a valuable the way a jeweler says it: "Çeyrek", "22 ayar hurda", "TL".
 *
 * A method on an injectable rather than a pipe, because it needs both the translation function and
 * the coin catalog — and because the same string is wanted in aria-labels and dialog titles, where a
 * pipe cannot reach.
 */
@Injectable({ providedIn: 'root' })
export class ValuableNamer {
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  label(asset: ValuableRefDto): string {
    switch (asset.kind) {
      case 'Cash':
        return asset.currency
          ? this.t(`settlementUnit.${asset.currency}`)
          : this.t('valuable.kind.Cash');

      case 'GoldCoin': {
        const coin = asset.goldCoinId ? this.catalog.byId().get(asset.goldCoinId) : undefined;

        // Falls back to the key rather than to a made-up name: a coin missing from the catalog is
        // one the shop must be able to see is missing.
        return coin ? this.t(`goldCoin.${coin.code}`) : this.t('valuable.unknownCoin');
      }

      default:
        return asset.purity
          ? `${asset.purity} ${this.t(`valuable.kind.${asset.kind}`)}`
          : this.t(`valuable.kind.${asset.kind}`);
    }
  }

  /**
   * Formats a quantity in the unit its kind is actually counted in — money, grams or pieces.
   *
   * The one place that reads the kind. A component that guessed would print "5,00 gr" over five
   * çeyrek, or "12.400 adet" over the till, and neither looks wrong enough to be noticed.
   */
  quantity(asset: ValuableRefDto, quantity: number): string {
    if (asset.kind === 'Cash') {
      return new Intl.NumberFormat(this.locale, {
        style: 'currency',
        currency: asset.currency ?? 'TRY',
        currencyDisplay: 'narrowSymbol',
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      }).format(quantity);
    }

    if (isCountedInPieces(asset.kind)) {
      return `${formatNumber(quantity, this.locale, '1.0-0')} ${this.t('valuable.pieces')}`;
    }

    return `${formatNumber(quantity, this.locale, '1.2-2')} ${this.t('valuable.grams')}`;
  }
}
