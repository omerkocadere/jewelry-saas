import { HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
  viewChild,
} from '@angular/core';
import { form, maxLength, min } from '@angular/forms/signals';
import type {
  DisplayCurrency,
  Karat,
  RecordVaultMovementCommand,
  SettlementUnit,
  ValuableKind,
  VaultMovementType,
  VaultSummaryDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { isPriceableCurrency, SettlementPipe } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { isRateRefusal, PureGoldRate } from '@shared/valuables/pure-gold-rate/pure-gold-rate';
import { injectQuantityInput, needsCoin, valuableRefOf } from '@shared/valuables/valuable';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import { injectValuableQuote } from '@shared/valuables/valuable-quote';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';

/**
 * What a person may record against a drawer by hand. Everything else — a tender, a transfer, a count
 * adjustment — is the consequence of a document, and the backend refuses one typed straight in.
 * Offering it here would be an option that only ever produces an error.
 */
const RECORDABLE_TYPES: VaultMovementType[] = [
  'OpeningBalance',
  'Deposit',
  'Withdrawal',
  'Expense',
];

/**
 * The two that add to a drawer, and so the two that have to say what the valuable cost.
 *
 * <p>Kept as a list rather than derived from a sign, because the sign lives in the domain and the
 * screen has no business restating it: `VaultMovementTypeExtensions.NaturalSign` is the one owner,
 * and the backend validator asks it. This is the same two names, spelled once.</p>
 */
const ARRIVALS: VaultMovementType[] = ['OpeningBalance', 'Deposit'];

/**
 * Record one movement against a drawer: what it started with, something put in, something taken out,
 * or something the shop spent.
 *
 * <p>The quantity is always a positive magnitude — direction comes from what kind of movement it is,
 * never from a minus sign. That is the drawer's own rule, and it is enforced here because a sign
 * typed into a box is the easiest way to invent metal that is not there.</p>
 *
 * <p><b>An arrival also says what it was worth</b>, and for a long time it did not. The command has
 * carried the field since it was written and the handler asks the drawer for "today's rate, and what
 * was paid is what it cost" — but this screen sent null, so the drawer took in metal it could not
 * value. One unpriced arrival marks the whole position for that valuable incomplete, and from then on
 * every payout out of it books no profit at all: twenty grams of hurda typed in by hand cost a shop
 * every profit figure it would ever have quoted on 22 ayar. Nothing on screen said so, because
 * nothing on screen had asked.</p>
 */
@Component({
  selector: 'app-vault-movement-dialog',
  imports: [
    AppDialog,
    DatePicker,
    FloatLabel,
    InputNumber,
    PureGoldRate,
    Select,
    SettlementPipe,
    Textarea,
    ValuablePicker,
    SIGNAL_FORM,
  ],
  templateUrl: './vault-movement-dialog.html',
})
export class VaultMovementDialog {
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(VaultsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  /** What the shop keeps its books in — the money a declared value is read as. */
  protected readonly currency = inject(LookupData).preferredCurrency;

  readonly visible = model.required<boolean>();
  readonly vault = input<VaultSummaryDto | null>(null);
  readonly recorded = output<void>();

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      movementType: 'Deposit' as VaultMovementType,
      kind: 'Cash' as ValuableKind,
      currency: 'TRY' as SettlementUnit,
      purity: '22K' as Karat,
      goldCoinId: null as number | null,
      quantity: null as number | null,
      unitValue: null as number | null,
      occurredAt: new Date(),
      description: '',
    }),
  });

  protected readonly kind = computed(() => this.draft().kind);

  /**
   * Whether this movement has to say what the valuable <i>cost</i>.
   *
   * <p><b>Something that is not money, arriving.</b> Money's quantity <i>is</i> its value, so asking
   * would be asking the counter to retype a figure it has already given — the drawer fills it in.
   * Something leaving is relieved at an average the drawer already holds, in has, and needs no
   * <i>value</i> typed in; asking there would invite a second opinion on a cost the shop has already
   * settled, which is the one thing this whole design removes.</p>
   *
   * <p>What is left is the single case where only a person knows the answer and the ledger has
   * nothing to derive it from. <b>This is a question about a value, not about a rate</b> — a cash
   * movement of any kind still needs the has-gram rate to seal what it fetched or what it cost in
   * has, even on a departure this never asks about. See `needsRate`.</p>
   */
  protected readonly needsValue = computed(
    () => this.kind() !== 'Cash' && ARRIVALS.includes(this.draft().movementType),
  );

  /**
   * Whether this movement will be sealed at a has-gram rate at all — true once the write, if it can
   * succeed, would carry a `ValuationCurrency`. That holds at seal time, not on every render before
   * it: a non-cash arrival with `unitValue` still blank sends `valuationCurrency: null` today (`total`
   * needs both `unitValue` and `quantity`), even while this already reads `true` — `unitValue` is
   * `requiredWhen` exactly this condition, so the two agree by the time a submit can go through.
   *
   * <p><b>Cash always prices itself</b> — `VaultMovement.Create` gives every cash movement a
   * `ValuationCurrency` of its own currency, regardless of direction, so a cash `Deposit` (the
   * dialog's own default draft) and a cash `Withdrawal`/`Expense` alike need the rate. A non-cash
   * arrival gets a `ValuationCurrency` the moment `needsValue()` is answered — the shop's own
   * currency, the same one `unitValue` is typed in. A non-cash departure has neither: see
   * `needsValue`'s own docblock for why it asks for no figure, cost or rate, at all.</p>
   */
  protected readonly needsRate = computed(() => this.kind() === 'Cash' || this.needsValue());

  /**
   * The rate's own currency, narrowed to what `PureGoldRate`'s feed can actually quote — `null` when
   * `needsRate()` is false, or when the movement's own currency is one `DisplayCurrency` does not
   * cover (sterling; a metal-priced cash movement does not exist, so that is the only case here).
   *
   * <p>Cash is valued in its own currency (`draft().currency`) — the same currency `valuableRefOf`
   * already puts on the command's own `currency` field, since a cash movement's `ValuationCurrency`
   * is its asset's currency by domain rule, not anything this command names explicitly
   * (`valuationCurrency` is sent `null` for cash below — `total` never fires for it, since
   * `needsValue()` never does). A non-cash arrival is valued in the shop's preferred currency
   * (`this.currency()`), which the command <i>does</i> send, as `valuationCurrency`, the moment it has
   * a `total` to attach it to. Same resulting figure in both cases; a different expression carries
   * it.</p>
   */
  protected readonly rateCurrency = computed<DisplayCurrency | null>(() => {
    if (!this.needsRate()) return null;

    const unit = this.kind() === 'Cash' ? this.draft().currency : this.currency();
    return isPriceableCurrency(unit) ? unit : null;
  });

  /** Whether `<app-pure-gold-rate>` is actually on screen right now — what `rateSatisfied` gates on. */
  protected readonly showsRate = computed(() => this.rateCurrency() !== null);

  /**
   * The has-gram rate somebody at the counter typed for this movement, and nothing else — `null`
   * whenever the feed was answering, which is nearly always. Written by `PureGoldRate`, which never
   * puts the feed's own figure here: the server reads this in the feed's silence and stamps whatever
   * it finds `Entered`, so a figure nobody chose must never reach it.
   *
   * <p>Reset on every open, the same way `draft` is: this dialog's component instance outlives any
   * one movement, and a rate typed for the last one must never carry forward and look like a fresh
   * answer for this one.</p>
   */
  protected readonly enteredPureGoldRate = linkedSignal({
    source: this.visible,
    computation: () => null as number | null,
  });

  /**
   * Whether the rate control holds the figure the write needs. Reported by `PureGoldRate` rather than
   * derived here: only it can see whether the feed answered, and three dialogs re-deriving that from
   * a typed value alone is how a healthy screen came to send the feed's own number back.
   *
   * <p>Reset on every open with the field itself — the control is destroyed with the dialog, so
   * nothing would push a fresh `false` into a stale `true`.</p>
   */
  protected readonly rateReported = linkedSignal({
    source: this.visible,
    computation: () => false,
  });

  /**
   * Whether the rate question, if this movement even asks one, has been answered — true with nothing
   * to answer at all. Mirrors the same refusal the backend would give (`ArrivalNotCosted`, or a
   * departure that silently books no realized kâr), so the seller is stopped by a disabled Kaydet
   * rather than a 409 whose message says to wait for the rate to come back.
   */
  protected readonly rateSatisfied = computed(() => !this.showsRate() || this.rateReported());

  /**
   * The rate control, so a refusal it can lift is sent straight back to the feed.
   *
   * <p>It sits behind an `@if (showsRate())`, so this is genuinely empty on a movement that asks no
   * rate question — read through `?.` rather than asserted.</p>
   */
  private readonly rateControl = viewChild(PureGoldRate);

  /**
   * Re-asks the feed when the write was refused because nothing could price the line.
   *
   * <p>`rateSatisfied` above covers the dialog that opens into an outage. This covers the other
   * order, which nothing did: the quote is fetched when the currency changes and at no other time,
   * so a dialog opened while the feed was healthy keeps its quiet read-out through an outage that
   * starts afterwards. The counter saves, the server refuses, and the retry meets the identical
   * screen with no field on it. Driven by the refusal rather than by a clock, for the reason
   * `PureGoldRate.refresh` gives — the save is the only moment the answer changes anything.</p>
   */
  private refreshRateOn(error: unknown): void {
    if (isRateRefusal((error as HttpErrorResponse | undefined)?.error?.code)) {
      this.rateControl()?.refresh();
    }
  }

  /**
   * Per gram for anything weighed, per piece for sarrafiye — the same unit the quantity box above it
   * is counting in, so the two read as one sentence.
   */
  protected readonly unitValueLabel = computed(() =>
    this.t(needsCoin(this.kind()) ? 'vault.unitValuePerPiece' : 'vault.unitValuePerGram'),
  );

  /**
   * Everything the quantity box needs — currency mode for money, a plain number for anything weighed
   * or counted.
   *
   * Shared with the sale dialog, because a drawer entry and a sale line are the same box asking the
   * same question about the same substance.
   */
  protected readonly quantityInput = injectQuantityInput(this.kind, () => this.draft().currency);

  protected readonly typeOptions = computed(() =>
    RECORDABLE_TYPES.map((value) => ({ value, label: this.t(`vault.movementType.${value}`) })),
  );

  /**
   * What the whole arrival is worth at the unit figure on screen — the number that reaches the
   * drawer as its cost.
   *
   * <p>Shown rather than typed. A jeweler weighs and argues per gram, and a total box beside a
   * quantity box is two places to say one thing: the moment they disagree, one of them is a cost
   * nobody meant.</p>
   */
  protected readonly totalValue = computed(() => {
    const { unitValue, quantity } = this.draft();

    if (unitValue === null || quantity === null) return null;

    return Math.round(unitValue * quantity * 100) / 100;
  });

  protected readonly movementForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.quantity);

      // A positive magnitude only. A zero movement moves nothing and adds a line to the drawer's
      // history; a negative one is direction smuggled into the sign.
      min(path.quantity, 0.01);
      maxLength(path.description, 500);

      // A coin has to be named. Without this the command carries a null id, the backend rejects it,
      // and the counter reads a server error instead of a field it can fix.
      //
      // Gated on touched by `requiredWhen`: PrimeNG paints p-invalid straight from invalid(), so a
      // bare conditional validate turns the select red the moment the dialog opens on a coin.
      requiredWhen(path.goldCoinId, () => needsCoin(this.kind()), 'coinRequired');

      // See `needsValue`. The backend refuses the same shape — this is what turns that refusal into
      // a field the counter can fix instead of a server error it cannot read.
      requiredWhen(path.unitValue, () => this.needsValue(), 'valueRequired');

      // Free is a real answer — stock inherited, a piece settled at nothing. Below nothing is not:
      // the position would carry the difference as invented profit the moment the metal left.
      min(path.unitValue, 0);
    },
    {
      submission: {
        action: async (field) => {
          const vault = this.vault();
          if (!vault) return undefined;

          const draft = this.draft();

          // Read once: what reaches the drawer and what the screen asked for must be the same
          // decision, or a movement lands priced in a currency its own value was never read in.
          const total = this.needsValue() ? this.totalValue() : null;

          const command: RecordVaultMovementCommand = {
            vaultId: vault.id,
            ...valuableRefOf(draft.kind, draft),
            quantity: draft.quantity ?? 0,
            movementType: draft.movementType,
            // Only a count adjustment goes both ways, and a count adjustment does not arrive here.
            direction: null,
            unitPrice: total === null ? null : draft.unitValue,
            amount: total,
            // Money for cash is filled in by the drawer itself — its quantity is its value, and a
            // currency named here would be the screen's opinion about a tautology.
            valuationCurrency: total === null ? null : this.currency(),
            occurredAt: draft.occurredAt.toISOString(),
            description: draft.description || null,
            enteredPureGoldRate: this.enteredPureGoldRate(),
          };

          const failure = await submitToApi(
            field,
            (o) => this.api.recordMovement(vault.id, command, o),
            (error) => this.refreshRateOn(error),
          );

          if (failure) return failure;

          this.toast.success(this.t('vault.movementRecorded'));
          this.visible.set(false);
          this.recorded.emit();
          return undefined;
        },
      },
    },
  );

  /**
   * The shop's own figure for this valuable, filled in while nobody has typed over it and offered as
   * a button once somebody has.
   *
   * <p>Asked only where a value is wanted: cash and every departure send no request at all. `Buy`
   * because a drawer arrival is the shop taking something in, and what it would pay is the figure it
   * carries the metal at — the same side the counter's own tender lines are quoted on.</p>
   */
  protected readonly quote = injectValuableQuote(
    {
      visible: computed(() => this.visible() && this.needsValue()),
      kind: this.kind,
      currency: computed(() => this.draft().currency),
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Buy',
      quoteIn: this.currency,
    },
    {
      value: computed(() => this.draft().unitValue),
      dirty: computed(() => this.movementForm.unitValue().dirty()),
      set: (unitValue) => this.draft.update((draft) => ({ ...draft, unitValue })),
    },
  );

  /**
   * Puts the shop's own figure back after somebody has typed over it.
   *
   * <p>Written through the field rather than the draft so the box on screen reflects it: while
   * nothing has been typed the quote is already keeping the field at this number, and this is the
   * only way back to it afterwards.</p>
   */
  protected useStandard(unitValue: number): void {
    this.movementForm.unitValue().value.set(unitValue);
  }
}
