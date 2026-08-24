import { formatNumber } from '@angular/common';
import { inject, Injectable, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type {
  DisplayCurrency,
  GoldCoinDto,
  Karat,
  SettlementUnit,
  ValuableKind,
} from '@core/api/models';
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
  'SilverBar',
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

/**
 * Bar hallmarks the market quotes directly — `GRAM_ALTIN` / `AYAR_22` / `AYAR_14`. Mirrors
 * `KaratFineness.GoldBarKarats`. Narrower than {@link GOLD_KARATS}: scrap prices at any hallmark off
 * the shop's own milyem, but a bar has no honest price at 8K/10K/18K/21K — the market prints no quote
 * for one, and deriving it by fineness ratio was the exact bug this list exists to prevent.
 */
export const GOLD_BAR_KARATS: readonly Karat[] = ['14K', '22K', '24K'] as const;

/**
 * The one hallmark a silver bar exists at. Mirrors `KaratFineness.SilverBarKarats` — the provider
 * quotes a single silver instrument (`GUMUS_TL`, a gram of fine silver), so there is no 925 ingot to
 * price. Sterling reaches the counter as jewelry or as hurda, and both already have a home.
 */
export const SILVER_BAR_KARATS: readonly Karat[] = ['999'] as const;

/**
 * The karats a kind may be held at. {@link GOLD_KARATS} is the fallback — gold weighed against the
 * shop's own milyem prices at any hallmark; the kinds that can't are listed.
 */
const PURITY_OPTIONS_BY_KIND: Partial<Record<ValuableKind, readonly Karat[]>> = {
  ScrapSilver: SILVER_KARATS,
  GoldBar: GOLD_BAR_KARATS,
  SilverBar: SILVER_BAR_KARATS,
};

export function purityOptionsFor(kind: ValuableKind): readonly Karat[] {
  return PURITY_OPTIONS_BY_KIND[kind] ?? GOLD_KARATS;
}

/**
 * The karat a kind opens on: **fine metal**, which is 24K for anything gold and 925 for silver.
 *
 * Gold opens at the top of its own list rather than at the hallmark that walks in most often. 22K
 * would be right more of the time and wrong invisibly — a 14K chain booked at 22K looks exactly like
 * a 14K chain booked correctly, and the fiş is the only place it ever shows. Silver is 925 because
 * sterling is what a shop takes; 999 is bullion, and it is picked deliberately.
 *
 * Sits beside {@link PURITY_OPTIONS_BY_KIND} because every default has to be a member of its own
 * kind's option list — a kind added to one and not the other would open on a karat its own select
 * cannot show.
 */
const DEFAULT_PURITY_BY_KIND: Partial<Record<ValuableKind, Karat>> = {
  ScrapSilver: '925',
  SilverBar: '999',
};

export function defaultPurity(kind: ValuableKind): Karat {
  return DEFAULT_PURITY_BY_KIND[kind] ?? '24K';
}

/**
 * Which valuable — the kind plus the one discriminator that kind needs.
 *
 * Mirrors `Domain/Valuables/ValuableRef.cs`, and is `ValuableRefDto` without `assetKey`: the
 * server computes that key from these four, so a screen building a reference out of a form holds the
 * four and never the key. Exactly one discriminator is ever set — see {@link needsCurrency},
 * {@link needsCoin} and {@link needsPurity}.
 */
export interface ValuableRef {
  kind: ValuableKind;
  currency: SettlementUnit | null;
  purity: Karat | null;
  goldCoinId: number | null;
}

/**
 * True when two references name the same valuable.
 *
 * The server's `AssetKey` by other means. Comparing the four columns rather than rebuilding that
 * string here: the key's format (`SCRAP:22`, `COIN:7`) is a backend detail, and a copy of it in
 * TypeScript is a copy that can drift silently — two valuables would start comparing equal, and the
 * only place it would show is a drawer figure that is quietly wrong.
 */
export function isSameValuable(a: ValuableRef, b: ValuableRef): boolean {
  return (
    a.kind === b.kind &&
    a.currency === b.currency &&
    a.purity === b.purity &&
    a.goldCoinId === b.goldCoinId
  );
}

/**
 * How much of each valuable is on hand.
 *
 * <p>An interface rather than the drawer summary itself, so `shared/` keeps no opinion about vaults:
 * the POS counter builds one from its drawer less what the basket has already spoken for, and the
 * picker only ever asks "how many". A screen that counted something else could build one too.</p>
 */
export interface ValuableStock {
  /** On hand, in the kind's own unit — money, grams or pieces. Zero when there is none. */
  quantityOf(ref: ValuableRef): number;
}

/** The icon a kind gets, so a drawer reads at a glance on a phone. */
const KIND_ICONS: Record<ValuableKind, string> = {
  Cash: 'pi-money-bill',
  GoldCoin: 'pi-circle-fill',
  ScrapGold: 'pi-replay',
  GoldBar: 'pi-bookmark-fill',
  ScrapSilver: 'pi-replay',
  // A bar is a bar; the label says which metal. Two kinds sharing a shape is the point.
  SilverBar: 'pi-bookmark-fill',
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
  return kind !== 'Cash' && kind !== 'GoldCoin';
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
 * True when the valuable is money already denominated in the currency the document is quoted in — a
 * lira line on a lira fiş, which is most of them.
 *
 * There is no rate between a currency and itself. The backend says so outright
 * (`ValuationService.ValueCashAsync` returns `rate: 1`), so a unit price field here can only ever be
 * shown at 1 — and, being editable, could be typed at 1,05, booking 100 lira of cash as 105 lira of
 * value with nothing downstream to catch it. Asking the seller to confirm that a lira is a lira is
 * the cost even when they don't.
 */
export function isPricedAtPar(
  kind: ValuableKind,
  currency: SettlementUnit,
  quotedIn: DisplayCurrency,
): boolean {
  return needsCurrency(kind) && currency === quotedIn;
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
 *
 * Both methods take {@link ValuableRef}, not `ValuableRefDto`: they read the four discriminators and
 * never the server's `assetKey`, so a screen naming a valuable it has just built out of a form should
 * not have to invent one. A DTO still satisfies the narrower type.
 */
@Injectable({ providedIn: 'root' })
export class ValuableNamer {
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  label(asset: ValuableRef): string {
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
  quantity(asset: ValuableRef, quantity: number): string {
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
