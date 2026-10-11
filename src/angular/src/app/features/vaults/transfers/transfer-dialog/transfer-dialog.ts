import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, validate } from '@angular/forms/signals';
import type { CreateVaultTransferCommand, VaultOptionDto, VaultSummaryDto } from '@core/api/models';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { holdingsOf, ValuableNamer } from '@shared/valuables/valuable';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ValuableEntryPanel } from '../../valuable-entry/valuable-entry';
import type { ValuableLine } from '../../valuable-lines/valuable-lines';
import { transferShortfall } from './transfer-shortfall';

/**
 * Starts a kasa transfer request: two drawers, some valuables, and a note.
 *
 * <p><b>The valuables are filled the counter's way</b> — kind button, tray, tap — by
 * {@link ValuableEntryPanel}, the same as a drawer movement; the list is the whole of what is sent.</p>
 *
 * <p><b>What can leave is capped by what the source holds</b>, as at the counter and in a withdrawal:
 * a kind the sending drawer has none of is greyed before it is tapped, rather than refused after
 * "gönder". The picker list names each drawer but never its balances, so the chosen source is read by
 * itself — `getVaultSummary`, not `getMyVaults`, because a bank account is a source too and the latter
 * is drawers only. Until a source is chosen and read nothing is offered: what is not known is not
 * promised. The server stays the authority — a balance another seller moved while this was open is
 * still refused there, naming what is short.</p>
 *
 * <p><b>Every transfer waits</b>, between two drawers of one store or of two, so the dialog says so
 * once, under the two drawers: the value leaves the source now and lands when someone who works the
 * target, or an admin, approves it. There is no setting to promise otherwise.</p>
 *
 * <p>The target list is every drawer the transfer's own list names but the source: another store's
 * kasa is a place to send to, and the server stays the authority on whether this user may.</p>
 */
@Component({
  selector: 'app-transfer-dialog',
  imports: [AppDialog, FloatLabel, Select, Textarea, ValuableEntryPanel, SIGNAL_FORM],
  templateUrl: './transfer-dialog.html',
})
export class TransferDialog {
  private readonly api = inject(VaultTransfersService);
  private readonly vaultsApi = inject(VaultsService);
  private readonly toast = inject(ToastHelper);
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();

  /**
   * Every kasa and account a transfer may name — the transfer's own list, not the pickers': it also
   * names the other stores' kasas, which is the only way to send to one.
   *
   * <p><b>Handed in, not fetched here.</b> The list this dialog opens over reads it once for its own
   * two end filters, and a dialog that asked again on every opening was a second request for an
   * answer the page was already holding. Empty until that one read lands.</p>
   */
  readonly vaults = input.required<readonly VaultOptionDto[]>();

  readonly created = output<void>();

  /** Value can only leave a drawer this user works. */
  protected readonly sourceOptions = computed(() =>
    this.vaults()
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
   * The chosen source, as the Kasa screen reads a drawer: with what is in it. Idle until one is chosen
   * (`undefined`, never `null`, which is a param like any other), and read again for each choice — a
   * drawer's figures are never carried from the one before.
   */
  private readonly sourceSummary = rxResource({
    params: () => this.draft().sourceVaultId ?? undefined,
    stream: ({ params }) => this.vaultsApi.getVaultSummary(params),
  });

  private readonly source = valueOr<VaultSummaryDto, null>(this.sourceSummary, null);

  /**
   * What the entry may take out: the source's holdings, or nothing at all while there is no source to
   * read — which greys every kind, because an unread drawer is not one anything can be promised from.
   */
  protected readonly stock = computed(() => holdingsOf(this.source()));

  /**
   * A valuable on the list the chosen source cannot cover — see {@link transferShortfall}. Not asked
   * while the source is unread: its empty stock would call the whole list short.
   */
  private readonly shortfall = computed(() =>
    this.source() === null ? null : transferShortfall(this.stock(), this.lines()),
  );

  /**
   * Every other drawer in the store. The source is removed rather than left in and refused: an option
   * that only ever produces an error is a trap, not a choice.
   */
  protected readonly targetOptions = computed(() => {
    const sourceId = this.draft().sourceVaultId;

    return this.vaults()
      .filter((v) => v.id !== sourceId)
      .map((v) => ({ value: v.id, label: vaultOptionLabel(v) }));
  });

  protected readonly transferForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.sourceVaultId);
      requiredWhenTouched(path.targetVaultId);
      maxLength(path.description, 500);

      // The list was filled against another drawer, or the source was changed after it was: said
      // before "gönder" rather than refused after it.
      validate(path, () => {
        const short = this.shortfall();

        return short === null
          ? undefined
          : {
              kind: 'transferExceedsSourceStock',
              missing: `${this.namer.label(short.ref)} ${this.namer.quantity(short.ref, short.missing)}`,
            };
      });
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
