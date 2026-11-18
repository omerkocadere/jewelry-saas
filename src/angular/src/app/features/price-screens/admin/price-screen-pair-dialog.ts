import { Component, inject, linkedSignal, model, output, untracked } from '@angular/core';
import { form, maxLength, pattern } from '@angular/forms/signals';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';

/** The TV shows its code as "123 456"; either spelling is the same six digits. */
const PAIRING_CODE = /^\s*\d{3}\s?\d{3}\s*$/;

/**
 * Claims the code a TV is showing for one of the tenant's stores.
 *
 * <p>The TV learns it was claimed on its own next poll, a few seconds later, and opens its board — so
 * this dialog has nothing to wait for once the server says yes.</p>
 */
@Component({
  selector: 'app-price-screen-pair-dialog',
  imports: [AppDialog, FloatLabel, InputText, Select, SIGNAL_FORM],
  templateUrl: './price-screen-pair-dialog.html',
})
export class PriceScreenPairDialog {
  readonly visible = model(false);
  readonly paired = output<void>();

  private readonly api = inject(PriceScreensService);
  private readonly lookup = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  protected readonly stores = this.lookup.stores;

  // Reset on every opening. The store list is read untracked: it loading while the dialog is open
  // must not wipe a code half typed.
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => {
      const stores = untracked(this.stores);
      return {
        code: '',
        // A one-store tenant has nothing to choose.
        storeId: stores.length === 1 ? stores[0].id : (null as number | null),
        name: this.t('priceScreens.defaultName'),
      };
    },
  });

  protected readonly pairForm = form(
    this.draft,
    (path) => {
      // Mirrors PairPriceScreenCommandValidator: six digits, a store, a name of at most 100.
      requiredWhenTouched(path.code);
      maxLength(path.code, 7);
      pattern(path.code, PAIRING_CODE, {
        when: ({ value }) => value().trim().length > 0,
        message: () => this.t('priceScreens.pair.codeFormat'),
      });
      requiredWhenTouched(path.storeId);
      requiredWhenTouched(path.name);
      maxLength(path.name, 100);
    },
    {
      submission: {
        action: async (field) => {
          const { code, storeId, name } = this.draft();
          const command = {
            code: code.replace(/\s/g, ''),
            storeId: storeId ?? 0,
            name: name.trim(),
          };

          const failure = await submitToApi(field, (o) => this.api.pairPriceScreen(command, o));
          if (failure) return failure;

          this.toast.success(this.t('priceScreens.pair.done'));
          this.visible.set(false);
          this.paired.emit();
          return undefined;
        },
      },
    },
  );
}
