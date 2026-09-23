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
import { form, maxLength, min, validate } from '@angular/forms/signals';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { CreateVaultTransferCommand, VaultOptionDto } from '@core/api/models';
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
import { isSameValuable, ValuableNamer } from '@shared/valuables/valuable';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import { type ValuableKey, valuableFromKey } from '../../valuable-select/valuable-key';
import { ValuableSelect } from '../../valuable-select/valuable-select';
import {
  injectPickedQuantityInput,
  linesToSend,
  stageLine,
  type ValuableLine,
  ValuableLineList,
} from '../../valuable-lines/valuable-lines';

/**
 * Starts a transfer: two drawers, some lines, and a note.
 *
 * <p><b>Lines are added one at a time into a list, not typed into a grid.</b> At 375 px a repeating
 * row of selects and numbers is a form nobody finishes; one picker plus "ekle" fits the thumb, and
 * what has been added stays readable above it. A transfer of one valuable needs no "ekle": the line
 * still in the picker is sent with the rest.</p>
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
    ValuableLineList,
    ValuableSelect,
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
      .filter((v) => v.canWork)
      .map((v) => ({ value: v.id, label: vaultOptionLabel(v) })),
  );

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      sourceVaultId: null as number | null,
      targetVaultId: null as number | null,
      // What the picker holds — the line being written, before "ekle" puts it on the list.
      valuable: null as ValuableKey | null,
      quantity: null as number | null,
      description: '',
    }),
  });

  protected readonly lines = linkedSignal<boolean, ValuableLine[]>({
    source: this.visible,
    computation: () => [],
  });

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

  protected readonly quantityInput = injectPickedQuantityInput(() => this.draft().valuable);

  /** Set when "ekle" is tapped with a valuable already on the list. */
  protected readonly addError = signal<string | null>(null);

  protected readonly transferForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.sourceVaultId);
      requiredWhenTouched(path.targetVaultId);
      maxLength(path.description, 500);
      min(path.quantity, 0.01);

      // The picker is the transfer while the list is empty, and half a line once it is not: either
      // way it must be whole. A picker left empty beside a list is simply not a line.
      requiredWhen(
        path.valuable,
        () => this.lines().length === 0 || this.draft().quantity !== null,
        'valuableRequired',
      );
      requiredWhen(
        path.quantity,
        () => this.lines().length === 0 || this.draft().valuable !== null,
        'required',
      );

      // Said the moment it is picked, not when "gönder" is pressed.
      validate(path.valuable, ({ value }) => {
        const key = value();
        if (key === null) return undefined;

        const ref = valuableFromKey(key);

        return this.lines().some((line) => isSameValuable(line.ref, ref))
          ? { kind: 'valuableAlreadyAdded' }
          : undefined;
      });
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const lines = linesToSend(this.namer, this.lines(), draft.valuable, draft.quantity);

          if (!draft.sourceVaultId || !draft.targetVaultId || lines.length === 0) return undefined;

          const command: CreateVaultTransferCommand = {
            sourceVaultId: draft.sourceVaultId,
            targetVaultId: draft.targetVaultId,
            items: lines.map(({ ref, quantity }) => ({ ...ref, quantity })),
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

  /** Two drawers and at least one line — on the list, or whole in the picker. */
  protected readonly canSubmit = computed(() => {
    const draft = this.draft();
    const picked = draft.valuable !== null && draft.quantity !== null;

    return (
      (this.lines().length > 0 || picked) &&
      draft.sourceVaultId !== null &&
      draft.targetVaultId !== null
    );
  });

  protected addLine(): void {
    const draft = this.draft();
    const staged = stageLine(this.namer, this.lines(), draft.valuable, draft.quantity);

    if ('error' in staged) {
      this.addError.set(this.t(staged.error));
      return;
    }

    this.addError.set(null);
    this.lines.update((lines) => [...lines, staged.line]);

    // The picker starts over, untouched, for the next valuable. Keeping the last one would only offer
    // a line the list already has.
    this.transferForm.valuable().reset(null);
    this.transferForm.quantity().reset(null);
  }

  protected removeLine(index: number): void {
    this.lines.update((current) => current.filter((_, i) => i !== index));
  }
}
