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
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, min, validate } from '@angular/forms/signals';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CurrentAccountEntryType,
  DisplayCurrency,
  LedgerDirection,
  PostCurrentAccountEntryCommand,
  SettlementUnit,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { isMetalUnit, settlementUnitOptions } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { isRateRefusal, PureGoldRate } from '@shared/valuables/pure-gold-rate/pure-gold-rate';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';

/**
 * What a person may post by hand. A sale or a purchase is a consequence of a document — the backend
 * refuses one typed straight onto the ledger, and offering it here would be an option that only
 * ever produces an error.
 */
const POSTABLE_TYPES: CurrentAccountEntryType[] = [
  'Collection',
  'Payment',
  'Adjustment',
  'OpeningBalance',
];

/** The two that genuinely go either way, and so must be told which. */
const TWO_WAY_TYPES = new Set<CurrentAccountEntryType>(['Adjustment', 'OpeningBalance']);

/**
 * Post one movement to a customer's current account: money over the counter, money out, a
 * correction, or the balance a customer walked in with.
 *
 * The amount is always a positive magnitude — direction comes from what kind of movement it is,
 * never from a minus sign. That is the ledger's own rule, and it is here because a sign typed into
 * a box is the single easiest way to reverse a balance in silence.
 */
@Component({
  selector: 'app-collection-dialog',
  imports: [
    AppDialog,
    DatePicker,
    FloatLabel,
    InputNumber,
    PureGoldRate,
    Select,
    Textarea,
    SIGNAL_FORM,
  ],
  templateUrl: './collection-dialog.html',
})
export class CollectionDialog {
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(CurrentAccountsService);
  private readonly vaults = inject(VaultsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly customerId = input.required<number>();
  readonly customerName = input<string>('');
  readonly posted = output<void>();

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      entryType: 'Collection' as CurrentAccountEntryType,
      unit: 'TRY' as SettlementUnit,
      amount: null as number | null,
      direction: null as LedgerDirection | null,
      vaultId: null as number | null,
      occurredAt: new Date(),
      description: '',
    }),
  });

  /** Only the two correction types ask for a direction — see {@link TWO_WAY_TYPES}. */
  protected readonly needsDirection = computed(() => TWO_WAY_TYPES.has(this.draft().entryType));

  /**
   * Whether this entry could have passed through a till.
   *
   * A correction moves no money, and a drawer has no row that means "has gram" — the customer hands
   * over 22-karat scrap, which is a different fact from the fine grams it settles. The backend
   * refuses both, so offering the picker for them would be a field that only ever produces an error.
   */
  protected readonly canNameVault = computed(
    () => !this.needsDirection() && !isMetalUnit(this.draft().unit),
  );

  /**
   * The entry's own unit as a `DisplayCurrency`, or `null` for a metal unit or sterling — the two
   * settlement units `PureGoldRate`'s feed has no quote for, and the backend's own
   * `SettlementUnit.ToDisplayCurrency` has no answer for either.
   */
  protected readonly rateCurrency = computed<DisplayCurrency | null>(() => {
    const unit = this.draft().unit;
    return unit === 'TRY' || unit === 'USD' || unit === 'EUR' ? unit : null;
  });

  /** Whether `<app-pure-gold-rate>` is actually on screen right now — what `rateSatisfied` gates on. */
  protected readonly showsRate = computed(
    () => this.canNameVault() && this.rateCurrency() !== null,
  );

  /**
   * The has-gram rate somebody at the counter typed for this entry, and nothing else — `null`
   * whenever the feed was answering, which is nearly always. Written by `PureGoldRate`, which never
   * puts the feed's own figure here: the server reads this in the feed's silence and stamps whatever
   * it finds `Entered`, so a figure nobody chose must never reach it.
   *
   * <p>Reset on every open, the same way `draft` is: this dialog outlives any one entry, and a rate
   * typed for the last one must never carry forward and look like a fresh answer for this one.</p>
   */
  protected readonly enteredPureGoldRate = linkedSignal({
    source: this.visible,
    computation: () => null as number | null,
  });

  /**
   * Whether the rate control holds the figure the write needs. Reported by `PureGoldRate` rather than
   * derived here: only it can see whether the feed answered, and three dialogs re-deriving that from
   * a typed value alone is how a healthy screen came to send the feed's own number back.
   */
  protected readonly rateReported = linkedSignal({
    source: this.visible,
    computation: () => false,
  });

  /**
   * Whether the rate question, if this write would actually read one, has been answered — true with
   * nothing to answer at all. `showsRate()` alone is not that write: `PureGoldRate.Declare` is only
   * ever reached from `PostToDrawerAsync`, which runs only when `vaultId` is set, so the field can be
   * on screen (a Collection/Payment in a real `DisplayCurrency`) while nothing downstream will ever
   * read what it holds — naming no drawer, the bank-transfer case the field's own hint calls out.
   * Gating on `showsRate()` alone would demand a figure from a counter who typed none of it into the
   * write, for a case the field itself says needs no drawer at all.
   *
   * <p>Both entry types this gate matters for are now refused outright with a vault named and the
   * feed down — a <b>Collection</b> writes a `Deposit` and gets `ArrivalNotCosted`, a <b>Payment</b>
   * writes a `Withdrawal` and gets `DepartureNotPriced`, both 409s. The Payment half used to be the
   * silent one: the drawer took it unpriced and succeeded, booking a null realized kâr forever with
   * nothing downstream able to notice, and this gate was what stopped it. It still earns its place
   * by turning both into a disabled Kaydet rather than a red toast after the fact — and by saying
   * "with a vault named", since naming no drawer books nothing either way.</p>
   */
  protected readonly rateSatisfied = computed(
    () => !this.showsRate() || this.draft().vaultId === null || this.rateReported(),
  );

  /**
   * The rate control, so a refusal it can lift is sent straight back to the feed.
   *
   * <p>It sits behind an `@if (showsRate())`, so this is genuinely empty on an entry that asks no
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
   * screen with no field on it. See `PureGoldRate.refresh`.</p>
   */
  private refreshRateOn(error: unknown): void {
    if (isRateRefusal((error as HttpErrorResponse | undefined)?.error?.code)) {
      this.rateControl()?.refresh();
    }
  }

  private readonly vaultOptions = rxResource({
    // Only once the dialog opens: a drawer list fetched behind a closed dialog is a request per
    // screen that renders one.
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.vaults.getVaultOptions(),
  });

  /**
   * Read through `valueOr`: an errored resource throws from `value()`, so `?? []` never runs and the
   * throw lands inside change detection, taking the dialog down instead of leaving the select empty.
   */
  private readonly vaultList = valueOr(this.vaultOptions, []);

  /**
   * Where the money went: a drawer this user works, or any of the shop's bank accounts.
   *
   * <p><b>The bank half closes a hole rather than adding a convenience.</b> A customer paying a debt
   * by havale used to be recorded with no drawer named — which was the honest answer while an account
   * was a name with no balance, and meant ₺200.000 credited to a cari and landing in no tracked place
   * at all. Worse than a card tender, which at least said which bank. Naming the account now posts it
   * where it went, and it joins the shop's own carrying cost by arriving.</p>
   *
   * <p><b>Assignment gates drawers only.</b> Nobody is "assigned to" Garanti; an account is reached by
   * being named, the way a card tender names one. The endpoint narrows the list to the caller's own
   * store, and an account stands in no store — so a seller with a store never sees one here, which is
   * the visibility the shop asked for.</p>
   *
   * <p>Leaving it empty stays valid: a correction that genuinely went nowhere is still a real entry.</p>
   */
  protected readonly vaultChoices = computed(() =>
    this.vaultList()
      .filter((v) => v.isAssigned || v.kind === 'Bank')
      .map((v) => ({ value: v.id, label: vaultOptionLabel(v) })),
  );

  protected readonly typeOptions = computed(() =>
    POSTABLE_TYPES.map((value) => ({
      value,
      label: this.t(`currentAccount.entryType.${value}`),
    })),
  );

  protected readonly unitOptions = computed(() => settlementUnitOptions(this.t));

  protected readonly directionOptions = computed(() =>
    (['Debit', 'Credit'] as LedgerDirection[]).map((value) => ({
      value,
      label: this.t(`currentAccount.direction.${value}`),
    })),
  );

  protected readonly entryForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.amount);
      // A positive magnitude only. A zero entry moves no balance and adds a line to every statement
      // from here on; a negative one is direction smuggled into the sign.
      min(path.amount, 0.01);
      maxLength(path.description, 500);

      // Better a field error than a guess: neither debit nor credit is the safe default for a
      // correction, and the wrong guess reverses a balance with nothing downstream able to notice.
      validate(path.direction, ({ value, valueOf }) =>
        TWO_WAY_TYPES.has(valueOf(path.entryType)) && value() === null
          ? { kind: 'directionRequired' }
          : undefined,
      );
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();

          const command: PostCurrentAccountEntryCommand = {
            customerId: this.customerId(),
            unit: draft.unit,
            amount: draft.amount ?? 0,
            entryType: draft.entryType,
            // Sent only where it means something. The backend ignores it on the other types, but a
            // payload that claims a direction a Collection does not have reads as a bug later.
            direction: TWO_WAY_TYPES.has(draft.entryType) ? draft.direction : null,
            occurredAt: draft.occurredAt.toISOString(),
            // Naming a drawer moves it. Left null the money did not go through a till — a bank
            // transfer against a debt is real money that is at the bank, the same reason a card
            // tender on a fiş writes no drawer movement.
            vaultId: this.canNameVault() ? draft.vaultId : null,
            description: draft.description || null,
            enteredPureGoldRate: this.enteredPureGoldRate(),
          };

          const failure = await submitToApi(
            field,
            (o) => this.api.postEntry(this.customerId(), command, o),
            (error) => this.refreshRateOn(error),
          );

          if (failure) return failure;

          this.toast.success(this.t('currentAccount.posted'));
          this.visible.set(false);
          this.posted.emit();
          return undefined;
        },
      },
    },
  );
}
