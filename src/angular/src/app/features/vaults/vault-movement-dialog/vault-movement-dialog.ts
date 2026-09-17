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
import { form, maxLength, min } from '@angular/forms/signals';
import type {
  Karat,
  RecordVaultMovementCommand,
  SettlementUnit,
  ValuableKind,
  VaultMovementType,
  VaultSummaryDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { injectQuantityInput, needsCoin, valuableRefOf } from '@shared/valuables/valuable';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';

/**
 * What a person may record against a drawer by hand. Everything else — a fiş line, a transfer, a
 * cancellation — is the consequence of a document, and the backend refuses one typed straight in.
 * Offering it here would be an option that only ever produces an error.
 */
const RECORDABLE_TYPES: VaultMovementType[] = [
  'OpeningBalance',
  'Deposit',
  'Withdrawal',
  'Expense',
];

/**
 * Record one movement against a drawer: what it started with, something put in, something taken out,
 * or something the shop spent.
 *
 * <p><b>A quantity and nothing else.</b> None of these is a trade, so none of them earns or loses the
 * shop anything: there is no price to ask, no rate to type and no value to carry. What the drawer
 * holds is worth what the Kasa screen says it is worth at today's rate. The command is exactly the
 * valuable, how much, which way, when and why — see `RecordVaultMovementCommand`.</p>
 *
 * <p>This is also how an admin puts a drawer right after a count: a count records the difference and
 * leaves the drawer alone, and the correction is a withdrawal or a deposit typed here, with the reason
 * in the description.</p>
 *
 * <p>The quantity is always a positive magnitude — direction comes from what kind of movement it is,
 * never from a minus sign. That is the drawer's own rule, and it is enforced here because a sign
 * typed into a box is the easiest way to invent metal that is not there.</p>
 */
@Component({
  selector: 'app-vault-movement-dialog',
  imports: [
    AppDialog,
    DatePicker,
    FloatLabel,
    InputNumber,
    Select,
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

  readonly visible = model.required<boolean>();
  readonly vault = input<VaultSummaryDto | null>(null);
  readonly recorded = output<void>();

  /** Re-seeded on every open: the dialog outlives any one movement. */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      movementType: 'Deposit' as VaultMovementType,
      kind: 'Cash' as ValuableKind,
      currency: 'TRY' as SettlementUnit,
      purity: '22K' as Karat,
      goldCoinId: null as number | null,
      quantity: null as number | null,
      occurredAt: new Date(),
      description: '',
    }),
  });

  protected readonly kind = computed(() => this.draft().kind);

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
    },
    {
      submission: {
        action: async (field) => {
          const vault = this.vault();
          if (!vault) return undefined;

          const draft = this.draft();

          const command: RecordVaultMovementCommand = {
            vaultId: vault.id,
            ...valuableRefOf(draft.kind, draft),
            // Non-null by the time the action runs: `submit()` marks the tree touched before reading
            // validity, so an empty box is an invalid form and never reaches here.
            quantity: draft.quantity ?? 0,
            movementType: draft.movementType,
            occurredAt: draft.occurredAt.toISOString(),
            description: draft.description || null,
          };

          const failure = await submitToApi(field, (o) =>
            this.api.recordMovement(vault.id, command, o),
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
}
