import { Component, inject, input, linkedSignal, model, output } from '@angular/core';
import { form } from '@angular/forms/signals';
import type { AddVaultCountLineCommand } from '@core/api/models';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { injectT } from '@core/i18n';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { type ValuableKey, valuableFromKey } from '../../valuable-select/valuable-key';
import { ValuableSelect } from '../../valuable-select/valuable-select';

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
  imports: [AppDialog, ValuableSelect, SIGNAL_FORM],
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
    computation: () => ({ valuable: null as ValuableKey | null }),
  });

  protected readonly lineForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.valuable);
    },
    {
      submission: {
        action: async (field) => {
          const { valuable } = this.draft();

          // Non-null by the time the action runs: `submit()` marks the tree touched before reading
          // validity, so an empty picker is an invalid form and never reaches here.
          if (valuable === null) return undefined;

          const command: AddVaultCountLineCommand = {
            countId: this.countId(),
            ...valuableFromKey(valuable),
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
