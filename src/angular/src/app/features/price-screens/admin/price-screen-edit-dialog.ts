import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { form, maxLength } from '@angular/forms/signals';
import type {
  PriceScreenAssetDto,
  PriceScreenSummaryDto,
  PriceScreenTheme,
} from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { Checkbox } from 'primeng/checkbox';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Textarea } from 'primeng/textarea';
import { groupRows, rowLabel, type ScreenGroup } from '../price-screen-rows';

/** Mirrors UpdatePriceScreenCommandValidator: what a running line can carry before it loops too long. */
const ANNOUNCEMENT_MAX = 280;

/**
 * One screen's name, store, look, running line — and what it shows, picked from the same sections and
 * names the TV itself draws.
 *
 * <p>The checklist is not part of the form tree: it is a set of keys, and each box writes the set
 * through the draft. A server refusal about it (an item no board quotes) lands on the form root.</p>
 */
@Component({
  selector: 'app-price-screen-edit-dialog',
  imports: [
    AppDialog,
    Checkbox,
    FloatLabel,
    FormsModule,
    InputText,
    Select,
    SelectButton,
    SIGNAL_FORM,
    Textarea,
  ],
  templateUrl: './price-screen-edit-dialog.html',
})
export class PriceScreenEditDialog {
  readonly visible = model(false);
  /** The screen being edited; the dialog opens only with one. */
  readonly screen = input<PriceScreenSummaryDto | null>(null);
  /** Everything a screen of this shop can show, in a board's order. */
  readonly assets = input<readonly PriceScreenAssetDto[]>([]);
  readonly saved = output<void>();

  private readonly api = inject(PriceScreensService);
  private readonly lookup = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  protected readonly announcementMax = ANNOUNCEMENT_MAX;
  protected readonly stores = this.lookup.stores;
  protected readonly sections = computed(() => groupRows(this.assets()));
  protected readonly currenciesShown = computed(
    () => this.lookup.tenantSettings()?.showCurrenciesOnPriceScreens ?? false,
  );

  protected readonly themeOptions = computed(() =>
    (['Dark', 'Light'] as const).map((value) => ({
      value,
      label: this.t(`priceScreens.theme.${value}`),
    })),
  );

  // Reset on every opening, and only then: the screen is read untracked, so the list refreshing its
  // online badges underneath an open dialog cannot wipe an edit half made.
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => {
      const screen = untracked(this.screen);
      return {
        name: screen?.name ?? '',
        storeId: screen?.storeId ?? (null as number | null),
        theme: screen?.theme ?? ('Dark' as PriceScreenTheme),
        announcement: screen?.announcement ?? '',
        visibleAssets: screen?.visibleAssets ?? ([] as string[]),
      };
    },
  });

  private readonly shown = computed(() => new Set(this.draft().visibleAssets));

  protected readonly editForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.name);
      maxLength(path.name, 100);
      requiredWhenTouched(path.storeId);
      maxLength(path.announcement, ANNOUNCEMENT_MAX);
    },
    {
      submission: {
        action: async (field) => {
          const screen = this.screen();
          if (!screen) return undefined;

          const { name, storeId, theme, announcement, visibleAssets } = this.draft();
          const command = {
            id: screen.id,
            name: name.trim(),
            storeId: storeId ?? 0,
            theme,
            // A blank line clears the ticker rather than scrolling an empty strip.
            announcement: announcement.trim() || null,
            visibleAssets,
          };

          const failure = await submitToApi(field, (o) =>
            this.api.updatePriceScreen(screen.id, command, o),
          );
          if (failure) return failure;

          this.toast.success(this.t('priceScreens.edit.saved'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );

  protected label(asset: PriceScreenAssetDto): string {
    return rowLabel(asset, this.t);
  }

  protected isShown(key: string): boolean {
    return this.shown().has(key);
  }

  /** Keeps the catalog's order, so the saved list reads the way the board does. */
  protected setShown(key: string, on: boolean): void {
    const keep = new Set(this.draft().visibleAssets);
    if (on) keep.add(key);
    else keep.delete(key);

    this.draft.update((draft) => ({
      ...draft,
      visibleAssets: this.assets()
        .map((asset) => asset.assetKey)
        .filter((assetKey) => keep.has(assetKey)),
    }));
  }

  protected groupTitle(group: ScreenGroup): string {
    return this.t(`priceScreen.group.${group}`);
  }
}
