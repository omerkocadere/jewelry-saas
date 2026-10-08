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
import { form } from '@angular/forms/signals';
import type { AddVaultCountLineCommand } from '@core/api/models';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { KindButtons } from '@shared/valuables/kind-buttons/kind-buttons';
import type { ValuableRef, ValuableShelf } from '@shared/valuables/valuable';
import { ValuablePalette } from '@shared/valuables/valuable-palette/valuable-palette';
import { drawerShelfButtons } from '../../valuable-entry/valuable-entry';

/**
 * Adds a line for something found in the drawer that the book has no row for.
 *
 * <p>The surplus case, and the reason a count sheet is not simply the balance list. Two çeyrek
 * somebody put in the drawer and never booked are the whole point of counting; this row is where the
 * count records finding them. Like every difference a count finds, it leaves the drawer alone — the
 * admin books the çeyrek in with a manual deposit once they have decided where they came from.</p>
 *
 * <p>Picked the counter's way — kind button, then the tile — with the tile pressed until "ekle"
 * confirms it. Only the valuable is asked: how many were found is typed on the sheet itself, beside
 * every other line.</p>
 */
@Component({
  selector: 'app-count-line-dialog',
  imports: [AppDialog, KindButtons, ValuablePalette, SIGNAL_FORM],
  templateUrl: './count-line-dialog.html',
})
export class CountLineDialog {
  private readonly api = inject(VaultCountsService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly countId = input.required<number>();
  readonly added = output<void>();

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({ valuable: null as ValuableRef | null }),
  });

  /** The shelf whose tiles are open — closed again on every open of the dialog. */
  protected readonly open = linkedSignal<boolean, ValuableShelf | null>({
    source: this.visible,
    computation: () => null,
  });

  protected readonly buttons = computed(() => drawerShelfButtons(this.t, this.locale));

  protected readonly picked = computed(() => this.draft().valuable);

  protected readonly lineForm = form(this.draft, () => undefined, {
    submission: {
      action: async (field) => {
        const { valuable } = this.draft();

        if (valuable === null) return undefined;

        const command: AddVaultCountLineCommand = { countId: this.countId(), ...valuable };

        const failure = await submitToApi(field, (o) =>
          this.api.addLine(this.countId(), command, o),
        );

        if (failure) return failure;

        this.visible.set(false);
        this.added.emit();
        return undefined;
      },
    },
  });

  protected pick(shelf: ValuableShelf): void {
    this.open.update((open) => (open === shelf ? null : shelf));
  }

  protected choose(ref: ValuableRef): void {
    this.draft.set({ valuable: ref });
  }
}
