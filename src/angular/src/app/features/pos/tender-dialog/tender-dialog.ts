import { Component, computed, effect, inject, input, linkedSignal, model, output, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, min, maxLength } from '@angular/forms/signals';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import type { BankAccountDto, CommissionBearer, DisplayCurrency, Karat, SettlementUnit, TenderKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import { SETTLEMENT_UNITS } from '@shared/valuables/settlement';
import { GOLD_KARATS, GoldCoinCatalog, isCountedInPieces, SILVER_KARATS, ValuableNamer } from '@shared/valuables/valuable';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import type { DraftTender } from '../shared/sale-draft';
import { allowsInstalments, requiresBankAccount, tenderValuableKind } from '../shared/sale-draft';

/** The currencies cash can be. A metal unit is not a banknote. */
const CASH_CURRENCIES = SETTLEMENT_UNITS.filter((u) => u !== 'PureGoldGram' && u !== 'PureSilverGram');

/** What a Turkish POS actually offers. Anything longer is typed as a plain number by the operator. */
const INSTALMENT_CHOICES = [1, 3, 6, 9, 12] as const;

/**
 * Adds one line to the tender basket — what the customer is handing over.
 *
 * <p>The tender kind arrives from the icon the seller pressed, so this dialog never asks it again;
 * it asks only what that kind still needs. At 375 px every question skipped is a question the
 * jeweler does not answer with a customer waiting.</p>
 *
 * <p><b>The live rate pre-fills the price and nothing more.</b> "Sana doları 41'den alayım" is the
 * whole reason the field is editable — the quote is a starting point, and once the seller has typed
 * over it a newly-arrived rate must not overwrite their number.</p>
 */
@Component({
  selector: 'app-tender-dialog',
  imports: [AppDialog, FloatLabel, InputNumber, Select, SelectButton, SIGNAL_FORM],
  templateUrl: './tender-dialog.html',
})
export class TenderDialog {
  private readonly valuations = inject(ValuationsService);
  private readonly bankAccounts = inject(BankAccountsService);
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly tenderKind = input.required<TenderKind>();
  readonly currency = input.required<DisplayCurrency>();
  readonly added = output<DraftTender>();

  protected readonly valuableKind = computed(() => tenderValuableKind(this.tenderKind()));

  protected readonly needsCurrency = computed(() => this.valuableKind() === 'Cash');
  protected readonly needsCoin = computed(() => this.valuableKind() === 'GoldCoin');
  protected readonly needsPurity = computed(() => !this.needsCurrency() && !this.needsCoin());
  protected readonly needsCard = computed(() => allowsInstalments(this.tenderKind()));
  protected readonly needsBank = computed(() => requiresBankAccount(this.tenderKind()));

  private readonly draft = linkedSignal({
    // Re-seeded on both, not only on open: pressing a different icon while the dialog is up has to
    // reset the karat and the price, or a scrap line silently becomes a coin line at scrap's price.
    source: () => ({ visible: this.visible(), kind: this.tenderKind() }),
    computation: () => ({
      currency: 'TRY' as SettlementUnit,
      purity: (this.valuableKind() === 'ScrapSilver' ? '925' : '22K') as Karat,
      goldCoinId: null as number | null,
      quantity: null as number | null,
      unitPrice: null as number | null,
      instalments: 1 as number | null,
      commissionRate: null as number | null,
      commissionBearer: 'Store' as CommissionBearer | null,
      bankAccountId: null as number | null,
      description: '',
    }),
  });

  // ── The live quote ───────────────────────────────────────────────────
  //
  // <p><b>Only the fields that identify the valuable.</b> Reading the whole draft here is a feedback
  // loop, not merely a waste: `draft` is a new object on every edit, the effect below writes the
  // quoted price into it, and that write would re-trigger this resource, which writes again. It also
  // costs a request per keystroke of a gram weight. `equal` stops the propagation when the valuable
  // itself has not changed.</p>
  //
  // <p>Asked for one unit, not the quantity on screen: the field the seller reads is the unit
  // price.</p>
  private readonly quoted = computed(
    () => {
      const { currency, purity, goldCoinId } = this.draft();

      return { kind: this.valuableKind(), currency, purity, goldCoinId };
    },
    {
      equal: (a, b) =>
        a.kind === b.kind && a.currency === b.currency && a.purity === b.purity && a.goldCoinId === b.goldCoinId,
    },
  );

  private readonly quote = rxResource({
    params: () => {
      // The POS screen keeps this component mounted so the dialog can open instantly; a closed one
      // must still ask for nothing.
      if (!this.visible()) return undefined;

      const { kind, currency, purity, goldCoinId } = this.quoted();

      // A coin nobody has picked yet has no price. Returning undefined is what keeps the request from
      // going out at all — a null parameter is a valid value and would be sent.
      if (kind === 'GoldCoin' && goldCoinId === null) return undefined;

      return {
        Kind: kind,
        Currency: kind === 'Cash' ? currency : undefined,
        // Numeric on the query string. Query binding goes through `Enum.TryParse`, not the JSON
        // converter, so it wants "22" where every response body says "22K" — see `Karat.cs`.
        Purity: kind === 'Cash' || kind === 'GoldCoin' ? undefined : toKaratQueryValue(purity),
        GoldCoinId: kind === 'GoldCoin' ? (goldCoinId ?? undefined) : undefined,
        Quantity: 1,
        // The shop is buying: a tender is metal or money walking in.
        Side: 'Buy' as const,
        QuoteIn: this.currency(),
      };
    },
    stream: ({ params }) => this.valuations.valueValuable(params),
  });

  /** Null when nothing quotes this valuable — sterling, or a rate feed that is down. */
  protected readonly quotedRate = computed(() => this.quote.value()?.rateUsed ?? null);

  protected readonly isQuoting = computed(() => this.quote.isLoading());

  constructor() {
    // The quote fills the price only while the seller has not touched it. Without the dirty check a
    // rate arriving a second late would wipe the number they just negotiated.
    effect(() => {
      const suggested = this.quote.value()?.unitPrice;
      if (suggested === undefined || suggested === 0) return;

      untracked(() => {
        if (this.tenderForm.unitPrice().dirty()) return;
        this.draft.update((draft) => ({ ...draft, unitPrice: suggested }));
      });
    });
  }

  // ── Options ──────────────────────────────────────────────────────────
  protected readonly currencyOptions = computed(() =>
    CASH_CURRENCIES.map((value) => ({ value, label: this.t(`settlementUnit.${value}`) })),
  );

  protected readonly purityOptions = computed(() => {
    const karats = this.valuableKind() === 'ScrapSilver' ? SILVER_KARATS : GOLD_KARATS;

    return karats.map((value) => ({ value, label: value }));
  });

  // selectableCoins, not coins: a retired coin must still resolve its name on an existing line, but
  // offering it here would book a new one against a price nobody quotes.
  protected readonly coinOptions = computed(() =>
    this.catalog.selectableCoins().map((coin) => ({ value: coin.id, label: this.t(`goldCoin.${coin.code}`) })),
  );

  protected readonly instalmentOptions = INSTALMENT_CHOICES.map((value) => ({ value, label: `${value}` }));

  protected readonly bearerOptions = computed(() =>
    (['Store', 'Customer'] as const).map((value) => ({ value, label: this.t(`sale.commissionBearer.${value}`) })),
  );

  private readonly accounts = rxResource({
    // Only the tender that names one asks for the list — a cash line should not pull the shop's
    // banking on every open.
    params: () => (this.needsBank() ? {} : undefined),
    stream: () => this.bankAccounts.getBankAccounts(),
  });

  protected readonly accountOptions = computed(() =>
    (this.accounts.value() ?? [])
      .filter((a: BankAccountDto) => a.isActive)
      .map((a: BankAccountDto) => ({ value: a.id, label: a.name })),
  );

  /** Pieces for a coin, grams for anything weighed, money for cash. */
  protected readonly quantityLabel = computed(() => {
    if (this.needsCurrency()) return this.t('valuable.amount');

    return isCountedInPieces(this.valuableKind()) ? this.t('valuable.pieces') : this.t('valuable.grams');
  });

  protected readonly quantityFractionDigits = computed(() => (isCountedInPieces(this.valuableKind()) ? 0 : 2));

  /** What the line comes to, so the seller sees it before they commit the row. */
  protected readonly lineAmount = computed(() => {
    const { quantity, unitPrice } = this.draft();

    return quantity !== null && unitPrice !== null ? Math.round(quantity * unitPrice * 100) / 100 : 0;
  });

  protected readonly tenderForm = form(this.draft, (path) => {
    requiredWhenTouched(path.quantity);
    requiredWhenTouched(path.unitPrice);

    min(path.quantity, 0.01);

    // Zero is allowed. A commission-free card and a gift are both real; negative would be a refund
    // smuggled into a tender line, where nothing reverses it.
    min(path.unitPrice, 0);
    maxLength(path.description, 500);

    // Gated on touched by `requiredWhen`: PrimeNG paints p-invalid straight from invalid(), so a
    // bare conditional validate turns the select red the moment the dialog opens on that shape.
    requiredWhen(path.goldCoinId, () => this.needsCoin(), 'coinRequired');
    requiredWhen(path.bankAccountId, () => this.needsBank(), 'bankAccountRequired');
  });

  protected submit(): void {
    const draft = this.draft();
    if (draft.quantity === null || draft.unitPrice === null) return;

    const kind = this.valuableKind();
    const card = this.needsCard();

    const currency = kind === 'Cash' ? draft.currency : null;
    const purity = kind === 'Cash' || kind === 'GoldCoin' ? null : draft.purity;
    const goldCoinId = kind === 'GoldCoin' ? draft.goldCoinId : null;

    this.added.emit({
      tenderKind: this.tenderKind(),
      currency,
      purity,
      goldCoinId,
      quantity: draft.quantity,
      unitPrice: draft.unitPrice,
      instalments: card ? draft.instalments : null,
      commissionRate: card ? draft.commissionRate : null,
      commissionBearer: card && draft.commissionRate !== null ? draft.commissionBearer : null,
      bankAccountId: this.needsBank() ? draft.bankAccountId : null,
      description: draft.description || null,
      label: this.namer.label({ kind, currency, purity, goldCoinId, assetKey: '' }),
    });

    this.visible.set(false);
  }
}
