import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form } from '@angular/forms/signals';
import type {
  AddVaultCountLineCommand,
  Karat,
  SettlementUnit,
  ValuableKind,
} from '@core/api/models';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { injectT } from '@core/i18n';
import { requiredWhen, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { needsCoin, valuableRefOf } from '@shared/valuables/valuable';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';

/**
 * Adds a line for something found in the drawer that the book has no row for.
 *
 * <p>The surplus case, and the reason a count sheet is not simply the balance list. Two çeyrek
 * somebody put in the drawer and never booked are the whole point of counting; this row is where the
 * count records finding them. Like every difference a count finds, it leaves the drawer alone — the
 * admin books the çeyrek in with a manual deposit once they have decided where they came from.</p>
 */
@Component({
  selector: 'app-count-line-dialog',
  imports: [AppDialog, ValuablePicker, SIGNAL_FORM],
  templateUrl: './count-line-dialog.html',
})
export class CountLineDialog {
  private readonly api = inject(VaultCountsService);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly countId = input.required<number>();
  readonly added = output<void>();

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      kind: 'GoldCoin' as ValuableKind,
      currency: 'TRY' as SettlementUnit,
      purity: '22K' as Karat,
      goldCoinId: null as number | null,
    }),
  });

  protected readonly kind = computed(() => this.draft().kind);

  protected readonly lineForm = form(
    this.draft,
    (path) => {
      // Gated on touched by `requiredWhen`: PrimeNG paints p-invalid straight from invalid(), so a
      // bare conditional validate turns the coin select red the moment the dialog opens.
      requiredWhen(path.goldCoinId, () => needsCoin(this.kind()), 'coinRequired');
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();

          const command: AddVaultCountLineCommand = {
            countId: this.countId(),
            ...valuableRefOf(draft.kind, draft),
          };

          const failure = await submitToApi(field, (o) =>
            this.api.addLine(this.countId(), command, o),
          );

          if (failure) return failure;

          this.visible.set(false);
          this.added.emit();
          return undefined;
        },
      },
    },
  );
}
