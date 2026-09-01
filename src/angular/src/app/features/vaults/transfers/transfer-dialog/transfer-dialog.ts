import {
  computed,
  inject,
  linkedSignal,
  model,
  output,
  signal,
  Component,
  LOCALE_ID,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, min } from '@angular/forms/signals';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type {
  CreateVaultTransferCommand,
  Karat,
  SettlementUnit,
  ValuableKind,
  VaultOptionDto,
  VaultTransferLine,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import {
  isSameValuable,
  needsCoin,
  quantityCurrency,
  quantityDigits,
  quantitySuffixKey,
  type ValuableRef,
  ValuableNamer,
  valuableRefOf,
} from '@shared/valuables/valuable';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import type { InputNumberMode } from 'primeng/types/inputnumber';

/**
 * A line the seller has added, beside the labels the list shows it under.
 *
 * The wire shape is kept whole in {@link line} rather than spread and stripped back out at submit
 * time: a display field that leaks into the command is a 400 nobody would predict from reading the
 * template it came from.
 */
interface DraftLine {
  readonly line: VaultTransferLine;
  readonly label: string;
  readonly quantityLabel: string;
}

/**
 * Starts a transfer: two drawers, some lines, and a note.
 *
 * <p><b>Lines are added one at a time into a list, not typed into a grid.</b> At 375 px a repeating
 * row of four selects and a number is a form nobody finishes; one picker plus "ekle" fits the thumb,
 * and what has been added stays readable above it.</p>
 *
 * <p>The dialog never says whether the transfer will land at once or wait for the other side — that is
 * the tenant's approval mode, and the honest place to learn it is the transfer's own status afterwards
 * rather than a promise made before the request.</p>
 */
@Component({
  selector: 'app-transfer-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    FloatLabel,
    InputNumber,
    Select,
    Textarea,
    ValuablePicker,
    SIGNAL_FORM,
  ],
  templateUrl: './transfer-dialog.html',
})
export class TransferDialog {
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(VaultTransfersService);
  private readonly vaults = inject(VaultsService);
  private readonly namer = inject(ValuableNamer);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly created = output<void>();

  private readonly options = rxResource({
    // Only once the dialog opens. Fetching a drawer list behind a closed dialog is a request per
    // screen that renders one.
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.vaults.getVaultOptions(),
  });

  private readonly allVaults = valueOr<VaultOptionDto[], VaultOptionDto[]>(this.options, []);

  /** Value can only leave a drawer this user works. */
  protected readonly sourceOptions = computed(() =>
    this.allVaults()
      .filter((v) => v.isAssigned)
      .map((v) => ({ value: v.id, label: vaultOptionLabel(v) })),
  );

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      sourceVaultId: null as number | null,
      targetVaultId: null as number | null,
      kind: 'GoldCoin' as ValuableKind,
      currency: 'TRY' as SettlementUnit,
      purity: '22K' as Karat,
      goldCoinId: null as number | null,
      quantity: null as number | null,
      description: '',
    }),
  });

  protected readonly lines = linkedSignal<boolean, DraftLine[]>({
    source: this.visible,
    computation: () => [],
  });

  protected readonly kind = computed(() => this.draft().kind);

  /**
   * Every other drawer in the store. The source is removed rather than left in and refused: an option
   * that only ever produces an error is a trap, not a choice.
   */
  protected readonly targetOptions = computed(() => {
    const sourceId = this.draft().sourceVaultId;

    return this.allVaults()
      .filter((v) => v.id !== sourceId)
      .map((v) => ({ value: v.id, label: vaultOptionLabel(v) }));
  });

  /**
   * Currency mode for money, a plain number for anything weighed or counted.
   *
   * The rule is {@link quantityCurrency}'s, shared with the sale dialog, because a drawer entry and
   * a sale line are the same box asking the same question about the same substance.
   */
  protected readonly quantityCurrency = computed(() =>
    quantityCurrency(this.kind(), this.draft().currency),
  );

  protected readonly quantityMode = computed<InputNumberMode>(() =>
    this.quantityCurrency() !== null ? 'currency' : 'decimal',
  );

  /** Empty for money, which prints its own symbol. */
  protected readonly quantitySuffix = computed(() => {
    const key = quantitySuffixKey(this.kind());

    return key === null ? '' : ` ${this.t(key)}`;
  });

  protected readonly quantityFractionDigits = computed(() => quantityDigits(this.kind()));

  /** Set when "ekle" is tapped with a valuable already on the list. */
  protected readonly addError = signal<string | null>(null);

  protected readonly transferForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.sourceVaultId);
      requiredWhenTouched(path.targetVaultId);
      maxLength(path.description, 500);
      min(path.quantity, 0.01);

      // Gated on touched by `requiredWhen`: PrimeNG paints p-invalid straight from invalid(), so a
      // bare conditional validate turns the coin select red the moment the dialog opens.
      requiredWhen(path.goldCoinId, () => needsCoin(this.kind()), 'coinRequired');
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const lines = this.lines();

          if (!draft.sourceVaultId || !draft.targetVaultId || lines.length === 0) return undefined;

          const command: CreateVaultTransferCommand = {
            sourceVaultId: draft.sourceVaultId,
            targetVaultId: draft.targetVaultId,
            items: lines.map((l) => l.line),
            occurredAt: null,
            description: draft.description || null,
          };

          const failure = await submitToApi(field, (o) => this.api.createTransfer(command, o));

          if (failure) return failure;

          this.toast.success(this.t('vaultTransfer.started'));
          this.visible.set(false);
          this.created.emit();
          return undefined;
        },
      },
    },
  );

  protected readonly canSubmit = computed(
    () =>
      this.lines().length > 0 &&
      this.draft().sourceVaultId !== null &&
      this.draft().targetVaultId !== null,
  );

  protected addLine(): void {
    const draft = this.draft();
    const quantity = draft.quantity;

    if (!quantity || quantity <= 0) {
      this.addError.set(this.t('vaultTransfer.quantityRequired'));
      return;
    }

    if (needsCoin(draft.kind) && draft.goldCoinId === null) {
      this.addError.set(this.t('validation.coinRequired'));
      return;
    }

    const line: VaultTransferLine = { ...valuableRefOf(draft.kind, draft), quantity };

    // Refused rather than summed: two lines of "3 çeyrek" and "2 çeyrek" is far more often a
    // double-tap than a deliberate five, and the backend refuses the pair anyway.
    if (this.lines().some((l) => isSameValuable(l.line, line))) {
      this.addError.set(this.t('vaultTransfer.duplicateAsset'));
      return;
    }

    const asset: ValuableRef = {
      kind: line.kind,
      currency: line.currency,
      purity: line.purity,
      goldCoinId: line.goldCoinId,
    };

    this.addError.set(null);
    this.lines.update((current) => [
      ...current,
      {
        line,
        label: this.namer.label(asset),
        quantityLabel: this.namer.quantity(asset, line.quantity),
      },
    ]);

    // Only the quantity is cleared. A seller moving three karats of scrap sets the kind once and
    // types three numbers; resetting the whole picker would make them set it three times.
    this.draft.update((d) => ({ ...d, quantity: null }));
  }

  protected removeLine(index: number): void {
    this.lines.update((current) => current.filter((_, i) => i !== index));
  }
}
