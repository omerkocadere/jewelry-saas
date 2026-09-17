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
import { form, maxLength, min, validate } from '@angular/forms/signals';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CurrentAccountEntryType,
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
  imports: [AppDialog, DatePicker, FloatLabel, InputNumber, Select, Textarea, SIGNAL_FORM],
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
   * where it went, so the account's balance moves with the debt it settled.</p>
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
          };

          const failure = await submitToApi(field, (o) =>
            this.api.postEntry(this.customerId(), command, o),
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
