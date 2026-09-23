import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
  signal,
} from '@angular/core';
import { form, maxLength, min, validate } from '@angular/forms/signals';
import type { RecordVaultMovementCommand, VaultMovementType, VaultSummaryDto } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhen, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { isSameValuable, ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { type ValuableKey, valuableFromKey } from '../valuable-select/valuable-key';
import { ValuableSelect } from '../valuable-select/valuable-select';
import {
  injectPickedQuantityInput,
  linesToSend,
  stageLine,
  type ValuableLine,
  ValuableLineList,
} from '../valuable-lines/valuable-lines';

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
 * Record a movement against a drawer: what it started with, something put in, something taken out,
 * or something the shop spent — one valuable, or several at once.
 *
 * <p><b>Several valuables, one movement.</b> "3 çeyrek, 10 yarım, 2 tam" is one opening balance, and
 * it lands as one transaction in the drawer's history with a line per valuable. Lines are added into a
 * list above the picker, the same way a transfer is built: at 375 px a repeating grid of selects and
 * numbers is a form nobody finishes. A single valuable needs no "ekle" — pick it, type the amount and
 * save.</p>
 *
 * <p><b>A quantity and nothing else.</b> None of these is a trade, so none of them earns or loses the
 * shop anything: there is no price to ask, no rate to type and no value to carry. What the drawer
 * holds is worth what the Kasa screen says it is worth at today's rate.</p>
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
    ButtonDirective,
    DatePicker,
    FloatLabel,
    InputNumber,
    Select,
    Textarea,
    ValuableLineList,
    ValuableSelect,
    SIGNAL_FORM,
  ],
  templateUrl: './vault-movement-dialog.html',
})
export class VaultMovementDialog {
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(VaultsService);
  private readonly namer = inject(ValuableNamer);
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
      // What the picker holds — the line being written, before "ekle" puts it on the list.
      valuable: null as ValuableKey | null,
      quantity: null as number | null,
      occurredAt: new Date(),
      description: '',
    }),
  });

  /** The lines added so far. Emptied on every open with the rest of the entry. */
  protected readonly lines = linkedSignal<boolean, ValuableLine[]>({
    source: this.visible,
    computation: () => [],
  });

  /** Set when "ekle" is tapped with nothing to add, or with a valuable already on the list. */
  protected readonly addError = signal<string | null>(null);

  protected readonly quantityInput = injectPickedQuantityInput(() => this.draft().valuable);

  protected readonly typeOptions = computed(() =>
    RECORDABLE_TYPES.map((value) => ({ value, label: this.t(`vault.movementType.${value}`) })),
  );

  protected readonly movementForm = form(
    this.draft,
    (path) => {
      // The picker is the entry while the list is empty, and half a line once it is not: either way
      // it must be whole. A picker left empty beside a list is simply not a line.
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

      // A positive magnitude only. A zero movement moves nothing and adds a line to the drawer's
      // history; a negative one is direction smuggled into the sign.
      min(path.quantity, 0.01);
      maxLength(path.description, 500);

      // Said the moment it is picked, not when "kaydet" is pressed.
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
          const vault = this.vault();
          if (!vault) return undefined;

          const draft = this.draft();
          const lines = linesToSend(this.namer, this.lines(), draft.valuable, draft.quantity);

          const command: RecordVaultMovementCommand = {
            vaultId: vault.id,
            movementType: draft.movementType,
            lines: lines.map(({ ref, quantity }) => ({ ...ref, quantity })),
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
    this.movementForm.valuable().reset(null);
    this.movementForm.quantity().reset(null);
  }

  protected removeLine(index: number): void {
    this.lines.update((lines) => lines.filter((_, i) => i !== index));
  }
}
