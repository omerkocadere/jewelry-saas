import { Component, computed, effect, inject, input, linkedSignal, model, output, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, min } from '@angular/forms/signals';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import type { DisplayCurrency, Karat, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import { SETTLEMENT_UNITS } from '@shared/valuables/settlement';
import {
  GOLD_KARATS,
  GoldCoinCatalog,
  isCountedInPieces,
  SILVER_KARATS,
  VALUABLE_KINDS,
  ValuableNamer,
} from '@shared/valuables/valuable';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import type { DraftItem } from '../shared/sale-draft';

const CASH_CURRENCIES = SETTLEMENT_UNITS.filter((u) => u !== 'PureGoldGram' && u !== 'PureSilverGram');

/**
 * Adds one unbarcoded line to the basket — a coin out of the drawer, a gram of bullion, or cash
 * handed back as change.
 *
 * <p>Barcoded stock does not come through here: it is scanned on the POS screen itself, which is how
 * a jeweler actually works. A dialog would put two taps between the scanner and the basket.</p>
 *
 * <p>The valuable is picked in two steps, kind then detail. One flat list of every currency, karat
 * and coin is a list nobody can hit with a thumb at 375 px — and it would offer 22-karat lira.</p>
 */
@Component({
  selector: 'app-item-dialog',
  imports: [AppDialog, FloatLabel, InputNumber, Select, SIGNAL_FORM],
  templateUrl: './item-dialog.html',
})
export class ItemDialog {
  private readonly valuations = inject(ValuationsService);
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly currency = input.required<DisplayCurrency>();
  readonly added = output<DraftItem>();

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      kind: 'GoldCoin' as ValuableKind,
      currency: 'TRY' as SettlementUnit,
      purity: '22K' as Karat,
      goldCoinId: null as number | null,
      quantity: null as number | null,
      unitPrice: null as number | null,
      description: '',
    }),
  });

  protected readonly kind = computed(() => this.draft().kind);
  protected readonly needsCurrency = computed(() => this.kind() === 'Cash');
  protected readonly needsCoin = computed(() => this.kind() === 'GoldCoin');
  protected readonly needsPurity = computed(() => !this.needsCurrency() && !this.needsCoin());

  // ── The live quote ───────────────────────────────────────────────────
  //
  // Only the fields that identify the valuable. Reading the whole draft is a feedback loop: it is a
  // new object on every edit, the effect below writes the quoted price into it, and that write would
  // re-trigger this resource, which writes again.
  private readonly quoted = computed(
    () => {
      const { kind, currency, purity, goldCoinId } = this.draft();

      return { kind, currency, purity, goldCoinId };
    },
    {
      equal: (a, b) =>
        a.kind === b.kind && a.currency === b.currency && a.purity === b.purity && a.goldCoinId === b.goldCoinId,
    },
  );

  private readonly quote = rxResource({
    params: () => {
      // Kept mounted by the POS screen so it opens instantly; a closed dialog asks for nothing.
      if (!this.visible()) return undefined;

      const { kind, currency, purity, goldCoinId } = this.quoted();

      if (kind === 'GoldCoin' && goldCoinId === null) return undefined;

      return {
        Kind: kind,
        Currency: kind === 'Cash' ? currency : undefined,
        // Numeric on the query string — `Enum.TryParse`, not the JSON converter. See `Karat.cs`.
        Purity: kind === 'Cash' || kind === 'GoldCoin' ? undefined : toKaratQueryValue(purity),
        GoldCoinId: kind === 'GoldCoin' ? (goldCoinId ?? undefined) : undefined,
        Quantity: 1,
        // The shop is selling: this line is leaving the drawer.
        Side: 'Sell' as const,
        QuoteIn: this.currency(),
      };
    },
    stream: ({ params }) => this.valuations.valueValuable(params),
  });

  protected readonly quotedRate = computed(() => this.quote.value()?.rateUsed ?? null);
  protected readonly isQuoting = computed(() => this.quote.isLoading());

  constructor() {
    // Fills the price only while the seller has not touched it — a rate arriving a second late must
    // not wipe a number they have already negotiated.
    effect(() => {
      const suggested = this.quote.value()?.unitPrice;
      if (suggested === undefined || suggested === 0) return;

      untracked(() => {
        if (this.itemForm.unitPrice().dirty()) return;
        this.draft.update((draft) => ({ ...draft, unitPrice: suggested }));
      });
    });
  }

  // ── Options ──────────────────────────────────────────────────────────
  protected readonly kindOptions = computed(() =>
    VALUABLE_KINDS.map((value) => ({ value, label: this.t(`valuable.kind.${value}`) })),
  );

  protected readonly currencyOptions = computed(() =>
    CASH_CURRENCIES.map((value) => ({ value, label: this.t(`settlementUnit.${value}`) })),
  );

  protected readonly purityOptions = computed(() => {
    const karats = this.kind() === 'ScrapSilver' ? SILVER_KARATS : GOLD_KARATS;

    return karats.map((value) => ({ value, label: value }));
  });

  protected readonly coinOptions = computed(() =>
    this.catalog.selectableCoins().map((coin) => ({ value: coin.id, label: this.t(`goldCoin.${coin.code}`) })),
  );

  protected readonly quantityLabel = computed(() => {
    if (this.needsCurrency()) return this.t('valuable.amount');

    return isCountedInPieces(this.kind()) ? this.t('valuable.pieces') : this.t('valuable.grams');
  });

  protected readonly quantityFractionDigits = computed(() => (isCountedInPieces(this.kind()) ? 0 : 2));

  protected readonly lineAmount = computed(() => {
    const { quantity, unitPrice } = this.draft();

    return quantity !== null && unitPrice !== null ? Math.round(quantity * unitPrice * 100) / 100 : 0;
  });

  protected readonly itemForm = form(this.draft, (path) => {
    requiredWhenTouched(path.quantity);
    requiredWhenTouched(path.unitPrice);

    min(path.quantity, 0.01);
    min(path.unitPrice, 0);
    maxLength(path.description, 500);

    // Gated on touched by `requiredWhen` — see its docblock; PrimeNG paints p-invalid from
    // invalid(), so a bare conditional validate reddens the select the moment the dialog opens.
    requiredWhen(path.goldCoinId, () => this.needsCoin(), 'coinRequired');
  });

  protected submit(): void {
    const draft = this.draft();
    if (draft.quantity === null || draft.unitPrice === null) return;

    const currency = draft.kind === 'Cash' ? draft.currency : null;
    const purity = draft.kind === 'Cash' || draft.kind === 'GoldCoin' ? null : draft.purity;
    const goldCoinId = draft.kind === 'GoldCoin' ? draft.goldCoinId : null;

    this.added.emit({
      productId: null,
      kind: draft.kind,
      currency,
      purity,
      goldCoinId,
      quantity: draft.quantity,
      unitPrice: draft.unitPrice,
      description: draft.description || null,
      label: this.namer.label({ kind: draft.kind, currency, purity, goldCoinId, assetKey: '' }),
    });

    this.visible.set(false);
  }
}
