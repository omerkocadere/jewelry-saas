import {
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  Component,
  LOCALE_ID,
} from '@angular/core';
import { form, maxLength, min } from '@angular/forms/signals';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type {
  Karat,
  RecordVaultMovementCommand,
  SettlementUnit,
  ValuableKind,
  VaultMovementType,
  VaultSummaryDto,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import { isCountedInPieces, needsCoin, needsCurrency } from '@shared/valuables/valuable';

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
 * Record one movement against a drawer: what it started with, money in, money out, or something the
 * shop spent.
 *
 * The quantity is always a positive magnitude — direction comes from what kind of movement it is,
 * never from a minus sign. That is the drawer's own rule, and it is enforced here because a sign
 * typed into a box is the easiest way to invent metal that is not there.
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

  /** Pieces for a coin, grams for anything weighed, money for cash — drives the input's suffix. */
  protected readonly quantityLabel = computed(() => {
    if (needsCurrency(this.kind())) return this.t('valuable.amount');

    return isCountedInPieces(this.kind()) ? this.t('valuable.pieces') : this.t('valuable.grams');
  });

  /** Coins are whole things. Half a çeyrek is not a thing a drawer can hold. */
  protected readonly quantityFractionDigits = computed(() =>
    isCountedInPieces(this.kind()) ? 0 : 2,
  );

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
            kind: draft.kind,
            // Exactly one discriminator, matching the kind. A payload that carried all three would be
            // refused — and rightly: 22-karat lira is not a thing.
            currency: draft.kind === 'Cash' ? draft.currency : null,
            purity: draft.kind === 'Cash' || draft.kind === 'GoldCoin' ? null : draft.purity,
            goldCoinId: draft.kind === 'GoldCoin' ? draft.goldCoinId : null,
            quantity: draft.quantity ?? 0,
            movementType: draft.movementType,
            // Only a count adjustment goes both ways, and a count adjustment does not arrive here.
            direction: null,
            unitPrice: null,
            amount: null,
            valuationCurrency: null,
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
