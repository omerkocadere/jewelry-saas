import { Component, computed, inject, input, linkedSignal, output } from '@angular/core';
import { form, type FieldTree } from '@angular/forms/signals';
import type { OrderChoicesDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { InputTags } from 'primeng/inputtags';

/** How many choices one list holds — `OrderTrackingSettings.ChoicesMax`. */
const CHOICES_MAX = 30;

/** One choice's length — `OrderTrackingSettings.ChoiceMaxLength`. */
const CHOICE_MAX_LENGTH = 200;

/** The three lists, in the order the tab shows them, with the translation key each one is named by. */
const LISTS = [
  { key: 'platingChoices', name: 'plating' },
  { key: 'paymentNoteChoices', name: 'paymentNotes' },
  { key: 'orderNoteChoices', name: 'orderNotes' },
] as const satisfies readonly { key: keyof OrderChoicesDto; name: string }[];

/** The same choices in the same order, list by list. */
function sameChoices(a: OrderChoicesDto, b: OrderChoicesDto): boolean {
  return LISTS.every(
    ({ key }) =>
      a[key].length === b[key].length && a[key].every((choice, i) => choice === b[key][i]),
  );
}

/**
 * What the order forms offer to pick instead of typing: the shop's platings ("14K altın 0,10 mikron") and the notes it
 * writes again and again ("Görselden sonra havale bekleniyor"). Each list is a row of tags — Enter, or leaving the
 * box, adds what was typed — and the three are saved together. A choice is a shortcut, never a rule: the forms still
 * take any text.
 */
@Component({
  selector: 'app-choices-tab',
  imports: [ButtonDirective, InputTags, SIGNAL_FORM],
  template: `
    <form class="flex max-w-3xl flex-col gap-4" [formRoot]="choicesForm">
      <p class="text-muted-color text-sm">{{ t('orderTracking.choices.help') }}</p>
      @for (list of lists; track list.key) {
        <div class="flex flex-col gap-1">
          <label [for]="'ot-choices-' + list.key" class="font-medium">
            {{ t('orderTracking.choices.' + list.name + '.label') }}
          </label>
          <!-- The box inside takes the label's id and the length limit by pass-through: this PrimeNG's InputTags
               hands neither to its input. -->
          <p-inputtags
            [formField]="choicesForm[list.key]"
            [max]="choicesMax"
            [addOnBlur]="true"
            [pt]="{
              pcAutoComplete: {
                pcInputText: {
                  root: { id: 'ot-choices-' + list.key, maxlength: choiceMaxLength },
                },
              },
            }"
            [placeholder]="t('orderTracking.choices.' + list.name + '.hint')"
            fluid
          />
          <app-field-error
            [field]="choicesForm[list.key]"
            [label]="t('orderTracking.choices.' + list.name + '.label')"
          />
        </div>
      }
      <app-field-error [field]="choicesForm" />
      <div>
        <button pButton type="submit" [disabled]="choicesForm().submitting()">
          {{ t('common.save') }}
        </button>
      </div>
    </form>
  `,
})
export class ChoicesTab {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  protected readonly lists = LISTS;
  protected readonly choicesMax = CHOICES_MAX;
  protected readonly choiceMaxLength = CHOICE_MAX_LENGTH;

  readonly choices = input.required<OrderChoicesDto>();

  /** Saved: the page reads the setup again, so the order forms opened next offer the new lists. */
  readonly changed = output();

  /**
   * The stored lists, compared by value — so the setup read again unchanged (after a sync, or a save on another tab)
   * is no change to what reads it, and what is being typed here stays.
   */
  private readonly stored = computed(() => this.choices(), { equal: sameChoices });

  /** The lists as the owner edits them, starting over only when other lists are stored. */
  private readonly draft = linkedSignal(() => {
    const stored = this.stored();
    return {
      platingChoices: [...stored.platingChoices],
      paymentNoteChoices: [...stored.paymentNoteChoices],
      orderNoteChoices: [...stored.orderNoteChoices],
    };
  });

  protected readonly choicesForm = form(this.draft, {
    submission: { action: (field) => this.save(field) },
  });

  private async save(field: FieldTree<OrderChoicesDto>) {
    const failure = await submitToApi(field, (o) => this.api.setOrderChoices(this.draft(), o));
    if (failure) return failure;

    this.toast.success(this.t('orderTracking.choices.saved'));
    this.changed.emit();
    return undefined;
  }
}
