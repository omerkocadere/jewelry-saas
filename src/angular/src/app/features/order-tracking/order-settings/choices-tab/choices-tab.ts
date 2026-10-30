import { Component, computed, inject, input, linkedSignal, output } from '@angular/core';
import { form, validate, type FieldTree } from '@angular/forms/signals';
import type { OrderChoicesDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { atLeast, atMost, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { Explain } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { InputNumber } from 'primeng/inputnumber';
import { InputTags } from 'primeng/inputtags';

/** How many choices one list holds — `OrderTrackingSettings.ChoicesMax`. */
const CHOICES_MAX = 30;

/** One choice's length — `OrderTrackingSettings.ChoiceMaxLength`. */
const CHOICE_MAX_LENGTH = 200;

/** How far apart two orders may be and still be offered as a duplicate — `OrderTrackingSettings.DuplicateWindowMin/Max`. */
const DUPLICATE_WINDOW_MIN = 1;
const DUPLICATE_WINDOW_MAX = 60;

/** The tab as the owner edits it: an emptied number box is no number until it is typed again. */
type ChoicesDraft = Omit<OrderChoicesDto, 'duplicateWindowDays'> & {
  duplicateWindowDays: number | null;
};

/** The four lists, in the order the tab shows them, with the translation key each one is named by. */
const LISTS = [
  { key: 'platingChoices', name: 'plating' },
  { key: 'paymentNoteChoices', name: 'paymentNotes' },
  { key: 'orderNoteChoices', name: 'orderNotes' },
  { key: 'cancelReasonChoices', name: 'cancelReasons' },
] as const satisfies readonly { key: keyof OrderChoicesDto; name: string }[];

/** The same choices in the same order, list by list, and the same duplicate window. */
function sameChoices(a: OrderChoicesDto, b: OrderChoicesDto): boolean {
  return (
    a.duplicateWindowDays === b.duplicateWindowDays &&
    LISTS.every(
      ({ key }) =>
        a[key].length === b[key].length && a[key].every((choice, i) => choice === b[key][i]),
    )
  );
}

/**
 * What the order forms offer to pick instead of typing: the tenant's platings ("14K altın 0,10 mikron"), the notes it
 * writes again and again ("Görselden sonra havale bekleniyor"), and the reasons it cancels for ("Müşteri vazgeçti").
 * Each list is a row of tags — Enter, or leaving the box, adds what was typed — and the four are saved together. The
 * platings and notes are shortcuts: the forms still take any text. The cancel reasons are the rule: an order is
 * cancelled only for one of them, so the list keeps at least one.
 *
 * <p>Saved with them, one number: how many days apart two orders of the same name, phone and product may be and still
 * be offered as "Mükerrer olabilir". Its "?" says the rule with the number typed.</p>
 */
@Component({
  selector: 'app-choices-tab',
  imports: [ButtonDirective, Explain, InputNumber, InputTags, SIGNAL_FORM],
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
      <div class="flex flex-col gap-1">
        <!-- The "?" beside the label, not inside it: a tap on it opens the words, and a label would also focus the box. -->
        <div class="flex items-center gap-1">
          <label for="ot-choices-window" class="font-medium">
            {{ t('orderTracking.settings.duplicateWindow') }}
          </label>
          <app-explain key="orderTracking.duplicate.explain" [params]="{ days: explainDays() }" />
        </div>
        <!-- Bound by the form (atLeast / atMost), never by the box: PrimeNG would move a 61 to 60 as focus leaves. -->
        <p-inputnumber
          inputId="ot-choices-window"
          [formField]="choicesForm.duplicateWindowDays"
          [min]="0"
          [useGrouping]="false"
          [maxFractionDigits]="0"
          class="w-40"
          fluid
        />
        <app-field-error
          [field]="choicesForm.duplicateWindowDays"
          [label]="t('orderTracking.settings.duplicateWindow')"
        />
      </div>
      <app-field-error [field]="choicesForm" />
      <div>
        <!-- A window outside 1–60 is refused here, before the server does. -->
        <button
          pButton
          type="submit"
          [disabled]="choicesForm().submitting() || choicesForm().invalid()"
        >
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
  private readonly draft = linkedSignal<ChoicesDraft>(() => {
    const stored = this.stored();
    return {
      platingChoices: [...stored.platingChoices],
      paymentNoteChoices: [...stored.paymentNoteChoices],
      orderNoteChoices: [...stored.orderNoteChoices],
      cancelReasonChoices: [...stored.cancelReasonChoices],
      duplicateWindowDays: stored.duplicateWindowDays,
    };
  });

  protected readonly choicesForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.duplicateWindowDays);
      atLeast(path.duplicateWindowDays, DUPLICATE_WINDOW_MIN);
      atMost(path.duplicateWindowDays, DUPLICATE_WINDOW_MAX);
      // A cancel is picked from this list: with none, no order could be cancelled (the server and the table refuse it too).
      validate(path.cancelReasonChoices, ({ value }) =>
        value().length === 0 ? { kind: 'required' } : undefined,
      );
    },
    { submission: { action: (field) => this.save(field) } },
  );

  /**
   * The days the "?" names: the number being typed once the form takes it — the stored one while the box is empty or
   * holds a number outside 1–60, which is no rule the tenant can have.
   */
  protected readonly explainDays = computed(() => {
    const typed = this.draft().duplicateWindowDays;
    return typed !== null && this.choicesForm.duplicateWindowDays().valid()
      ? typed
      : this.stored().duplicateWindowDays;
  });

  private async save(field: FieldTree<ChoicesDraft>) {
    const draft = this.draft();
    // The form refuses an empty box before this runs.
    const command = { ...draft, duplicateWindowDays: draft.duplicateWindowDays! };
    const failure = await submitToApi(field, (o) => this.api.setOrderChoices(command, o));
    if (failure) return failure;

    this.toast.success(this.t('orderTracking.choices.saved'));
    this.changed.emit();
    return undefined;
  }
}
