import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength, min, validate } from '@angular/forms/signals';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CurrentAccountEntryType,
  LedgerDirection,
  PostCurrentAccountEntryCommand,
  SettlementUnit,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { SETTLEMENT_UNITS } from '@shared/valuables/settlement';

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
  private readonly api = inject(CurrentAccountsService);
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
      occurredAt: new Date(),
      description: '',
    }),
  });

  /** Only the two correction types ask for a direction — see {@link TWO_WAY_TYPES}. */
  protected readonly needsDirection = computed(() => TWO_WAY_TYPES.has(this.draft().entryType));

  protected readonly typeOptions = computed(() =>
    POSTABLE_TYPES.map((value) => ({
      value,
      label: this.t(`currentAccount.entryType.${value}`),
    })),
  );

  protected readonly unitOptions = computed(() =>
    SETTLEMENT_UNITS.map((value) => ({ value, label: this.t(`settlementUnit.${value}`) })),
  );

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
            // Vaults arrive with the next phase; until then a collection is a ledger fact with no
            // drawer to name.
            vaultId: null,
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
