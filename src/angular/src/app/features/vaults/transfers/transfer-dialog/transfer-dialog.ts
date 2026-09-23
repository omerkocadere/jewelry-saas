import { Component, computed, inject, linkedSignal, model, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength } from '@angular/forms/signals';
import type { CreateVaultTransferCommand, VaultOptionDto } from '@core/api/models';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ValuableEntryPanel } from '../../valuable-entry/valuable-entry';
import type { ValuableLine } from '../../valuable-lines/valuable-lines';

/**
 * Starts a transfer: two drawers, some valuables, and a note.
 *
 * <p><b>The valuables are filled the counter's way</b> — kind button, tray, tap — by
 * {@link ValuableEntryPanel}, the same as a drawer movement; the list is the whole of what is sent.
 * Nothing caps it here: the drawer list this dialog reads names each drawer but not what it holds, and
 * the server refuses a transfer the source cannot cover, naming what is short.</p>
 *
 * <p>The dialog never says whether the transfer will land at once or wait for the other side — that is
 * the tenant's approval mode, and the honest place to learn it is the transfer's own status afterwards
 * rather than a promise made before the request.</p>
 */
@Component({
  selector: 'app-transfer-dialog',
  imports: [AppDialog, FloatLabel, Select, Textarea, ValuableEntryPanel, SIGNAL_FORM],
  templateUrl: './transfer-dialog.html',
})
export class TransferDialog {
  private readonly api = inject(VaultTransfersService);
  private readonly vaults = inject(VaultsService);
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
      description: '',
    }),
  });

  /** The valuables being moved — emptied on every open with the rest of the entry. */
  protected readonly lines = linkedSignal<boolean, readonly ValuableLine[]>({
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

  protected readonly transferForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.sourceVaultId);
      requiredWhenTouched(path.targetVaultId);
      maxLength(path.description, 500);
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

  /** A figure typed in the entry's box and not yet added — see `ValuableEntryPanel.holdingChange`. */
  protected readonly holding = signal(false);

  /** Two drawers, at least one valuable, and no typed figure left waiting to be added. */
  protected readonly canSubmit = computed(() => {
    const draft = this.draft();

    return (
      this.lines().length > 0 &&
      !this.holding() &&
      draft.sourceVaultId !== null &&
      draft.targetVaultId !== null
    );
  });
}
