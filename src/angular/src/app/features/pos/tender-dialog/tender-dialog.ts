import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, min } from '@angular/forms/signals';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import type {
  BankAccountDto,
  CommissionBearer,
  DisplayCurrency,
  SettlementUnit,
  TenderKind,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { AppDialog } from '@shared/ui';
import {
  defaultPurity,
  needsCoin,
  ValuableNamer,
  valuableRefOf,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import {
  allowsInstalments,
  kindLabelKey,
  lineTotalOf,
  requiresBankAccount,
  tenderValuableKind,
  type DraftTender,
} from '../shared/sale-draft';
import { ValuableLineFields } from '../shared/valuable-line-fields/valuable-line-fields';
import { injectValuableQuote } from '../shared/valuable-quote';

/** The instalment counts a Turkish counter actually offers. */
const INSTALMENT_CHOICES = [1, 2, 3, 6, 9, 12] as const;

/**
 * Adds one line to what the till is taking in — notes, a card slip, a wire, or metal over the
 * counter.
 *
 * <p>The kind is the icon the seller pressed, so it is never asked again; the picker is left with
 * the one detail that kind still needs.</p>
 *
 * <p>Pricing, refreshing and the par-money rule live in {@link injectValuableQuote}, shared with the
 * sell side — they were duplicated here, and the copy had drifted: the sell dialog refreshed its
 * quote every fifteen seconds and this one never did, so a tender left open was booked at whatever
 * the rate was when it opened. What stays here is what a <i>tender</i> is: instalments, whose
 * commission it is, and which account a wire landed in.</p>
 */
@Component({
  selector: 'app-tender-dialog',
  imports: [
    AppDialog,
    FloatLabel,
    InputNumber,
    Select,
    SelectButton,
    SettlementPipe,
    ValuableLineFields,
    ValuablePicker,
    SIGNAL_FORM,
  ],
  templateUrl: './tender-dialog.html',
})
export class TenderDialog {
  // Read by the commission-rate input, which is this dialog's own field.
  protected readonly locale = inject(LOCALE_ID);
  private readonly bankAccounts = inject(BankAccountsService);
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly tenderKind = input.required<TenderKind>();
  readonly currency = input.required<DisplayCurrency>();
  readonly added = output<DraftTender>();

  protected readonly labelKey = kindLabelKey;

  /** The substance behind the instrument — a card slip and a banknote are both money. */
  protected readonly valuableKind = computed(() => tenderValuableKind(this.tenderKind()));

  protected readonly needsCard = computed(() => allowsInstalments(this.tenderKind()));
  protected readonly needsBank = computed(() => requiresBankAccount(this.tenderKind()));

  private readonly draft = linkedSignal({
    // Re-seeded on both, not only on open: pressing a different icon while the dialog is up has to
    // reset the karat and the price, or a scrap line silently becomes a coin line at scrap's price.
    source: () => ({ visible: this.visible(), kind: this.tenderKind() }),
    computation: () => ({
      currency: 'TRY' as SettlementUnit,
      // The kind is fixed by the icon the seller pressed, so it names the karat outright — a gram
      // altın tender opens on 24K, sterling on 925. See `defaultPurity`.
      purity: defaultPurity(this.valuableKind()),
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

  protected readonly tenderForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.quantity);
      requiredWhenTouched(path.unitPrice);

      min(path.quantity, 0.01);

      // Zero is allowed. A commission-free card and a gift are both real; negative would be a refund
      // smuggled into a tender line, where nothing reverses it.
      min(path.unitPrice, 0);
      maxLength(path.description, 500);

      // Gated on touched by `requiredWhen`: PrimeNG paints p-invalid straight from invalid(), so a
      // bare conditional validate turns the select red the moment the dialog opens on that shape.
      requiredWhen(path.goldCoinId, () => needsCoin(this.valuableKind()), 'coinRequired');
      requiredWhen(path.bankAccountId, () => this.needsBank(), 'bankAccountRequired');
    },
    {
      // No API call — this appends to the in-memory basket — but the action still has to live here:
      // `FormRoot` only runs the framework's `submit()`, which marks the whole tree touched before
      // checking validity, when a submission action is configured. A hand-rolled `(submit)` on the
      // form fires without ever touching the fields, so an empty required box never turns red. This
      // dialog had exactly that, and its required boxes stayed white.
      submission: { action: async () => this.addLine() },
    },
  );

  // The shop is buying: a tender is metal or money walking in.
  /**
   * The money the line itself is in, for a cash line — the banknote the customer is handing over,
   * which is not necessarily the one the fiş is written in.
   */
  protected readonly assetCurrency = computed(() => this.draft().currency);

  protected readonly quote = injectValuableQuote(
    {
      visible: this.visible,
      kind: this.valuableKind,
      currency: this.assetCurrency,
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Buy',
      quoteIn: this.currency,
    },
    {
      value: computed(() => this.draft().unitPrice),
      dirty: computed(() => this.tenderForm.unitPrice().dirty()),
      set: (unitPrice) => this.draft.update((draft) => ({ ...draft, unitPrice })),
    },
  );

  /** What the line comes to, so the seller sees it before they commit the row. */
  protected readonly lineAmount = computed(() => {
    const { quantity, unitPrice } = this.draft();

    return lineTotalOf(quantity, unitPrice);
  });

  // ── Options ──────────────────────────────────────────────────────────
  protected readonly instalmentOptions = INSTALMENT_CHOICES.map((value) => ({
    value,
    label: `${value}`,
  }));

  protected readonly bearerOptions = computed(() =>
    (['Store', 'Customer'] as const).map((value) => ({
      value,
      label: this.t(`sale.commissionBearer.${value}`),
    })),
  );

  private readonly accounts = rxResource({
    // Only the tender that names one asks for the list — a cash line should not pull the shop's
    // banking on every open.
    params: () => (this.needsBank() ? {} : undefined),
    stream: () => this.bankAccounts.getBankAccounts(),
  });

  /**
   * The shop's usable accounts, or nothing at all when the list could not be fetched.
   *
   * Read through `valueOr`, not `value() ?? []`: an errored resource throws from `value()`, and a
   * throw here happens inside change detection — so a failed `/api/BankAccounts` aborted the render
   * of the whole POS screen, mid-sale, instead of leaving one select empty.
   */
  private readonly accountList = valueOr<BankAccountDto[], BankAccountDto[]>(this.accounts, []);

  protected readonly accountOptions = computed(() =>
    this.accountList()
      .filter((a) => a.isActive)
      .map((a) => ({ value: a.id, label: a.name })),
  );

  private addLine(): undefined {
    const draft = this.draft();
    if (draft.quantity === null || draft.unitPrice === null) return undefined;

    const kind = this.valuableKind();
    const card = this.needsCard();

    const asset: ValuableRef = valuableRefOf(kind, draft);

    this.added.emit({
      tenderKind: this.tenderKind(),
      currency: asset.currency,
      purity: asset.purity,
      goldCoinId: asset.goldCoinId,
      quantity: draft.quantity,
      unitPrice: draft.unitPrice,
      instalments: card ? draft.instalments : null,
      commissionRate: card ? draft.commissionRate : null,
      commissionBearer: card && draft.commissionRate !== null ? draft.commissionBearer : null,
      bankAccountId: this.needsBank() ? draft.bankAccountId : null,
      description: draft.description || null,
      label: this.namer.label(asset),
    });

    this.visible.set(false);
    return undefined;
  }
}
