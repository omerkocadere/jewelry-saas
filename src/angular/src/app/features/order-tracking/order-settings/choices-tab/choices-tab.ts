import { Component, computed, inject, input, linkedSignal, output } from '@angular/core';
import { form, type FieldTree } from '@angular/forms/signals';
import type { OrderChoicesDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { atLeast, atMost, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { Explain } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { InputNumber } from 'primeng/inputnumber';
import { InputTags } from 'primeng/inputtags';
import { ChoiceList, type ChoiceCommand, type SubmitOptions } from './choice-list';

/** How many ready-made choices one list holds — `OrderTrackingSettings.ChoicesMax`. */
const CHOICES_MAX = 30;

/** One choice's length — `OrderTrackingSettings.ChoiceMaxLength`. */
const CHOICE_MAX_LENGTH = 200;

/** How far apart two orders may be and still be offered as a duplicate — `OrderTrackingSettings.DuplicateWindowMin/Max`. */
const DUPLICATE_WINDOW_MIN = 1;
const DUPLICATE_WINDOW_MAX = 60;

/** The tab as the owner edits it: an emptied number box is no number until it is typed again. */
type ChoicesDraft = Pick<OrderChoicesDto, 'platingChoices' | 'orderNoteChoices'> & {
  duplicateWindowDays: number | null;
};

/** The two shortcut lists, in the order the tab shows them, with the translation key each one is named by. */
const LISTS = [
  { key: 'platingChoices', name: 'plating' },
  { key: 'orderNoteChoices', name: 'orderNotes' },
] as const satisfies readonly { key: keyof ChoicesDraft; name: string }[];

/** The same shortcuts in the same order, list by list, and the same duplicate window. */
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
 * What the order forms offer to pick instead of typing. Two kinds, and the tab keeps them apart:
 *
 * <p><b>Lists an order is picked from</b> — the payment notes and the cancel reasons. Each is a table of entries
 * (<c>app-choice-list</c>): an order holds an entry by its id, so a rename reaches every order, and one an order holds is
 * turned off instead of deleted. They save as they are changed.</p>
 *
 * <p><b>Shortcuts</b> — the platings and the order notes. Each is a row of tags — Enter, or leaving the box, adds what was
 * typed — and they are saved together with the duplicate window by "Kaydet". The forms still take any text: nothing
 * holds an order to them.</p>
 *
 * <p>Saved with the shortcuts, one number: how many days apart two orders of the same name, phone and product may be and
 * still be offered as "Mükerrer olabilir". Its "?" says the rule with the number typed.</p>
 */
@Component({
  selector: 'app-choices-tab',
  imports: [ButtonDirective, ChoiceList, Explain, InputNumber, InputTags, SIGNAL_FORM],
  template: `
    <div class="flex max-w-3xl flex-col gap-6">
      <p class="text-muted-color text-sm">{{ t('orderTracking.choices.help') }}</p>

      <app-choice-list
        idPrefix="ot-payment-note"
        [label]="t('orderTracking.choices.paymentNotes.label')"
        [placeholder]="t('orderTracking.choices.paymentNotes.new')"
        [entries]="choices().paymentNotes"
        [saveEntry]="savePaymentNote"
        [deleteEntry]="deletePaymentNote"
        (changed)="changed.emit()"
      />
      <app-choice-list
        idPrefix="ot-cancel-reason"
        [label]="t('orderTracking.choices.cancelReasons.label')"
        [placeholder]="t('orderTracking.choices.cancelReasons.new')"
        [entries]="choices().cancelReasons"
        [saveEntry]="saveCancelReason"
        [deleteEntry]="deleteCancelReason"
        (changed)="changed.emit()"
      />

      <form class="flex flex-col gap-4" [formRoot]="choicesForm">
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
    </div>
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

  // The two lists an order is picked from, each one's own calls — handed to the table that edits it.
  protected readonly saveCancelReason = (command: ChoiceCommand, options?: SubmitOptions) =>
    this.api.saveCancelReason(command, options);
  protected readonly deleteCancelReason = (id: number) => this.api.deleteCancelReason(id);
  protected readonly savePaymentNote = (command: ChoiceCommand, options?: SubmitOptions) =>
    this.api.savePaymentNote(command, options);
  protected readonly deletePaymentNote = (id: number) => this.api.deletePaymentNote(id);

  /**
   * The stored shortcuts, compared by value — so the setup read again unchanged (after a sync, or a save on another tab,
   * or a change to one of the tables) is no change to what reads it, and what is being typed here stays.
   */
  private readonly stored = computed(() => this.choices(), { equal: sameChoices });

  /** The shortcuts as the owner edits them, starting over only when other lists are stored. */
  private readonly draft = linkedSignal<ChoicesDraft>(() => {
    const stored = this.stored();
    return {
      platingChoices: [...stored.platingChoices],
      orderNoteChoices: [...stored.orderNoteChoices],
      duplicateWindowDays: stored.duplicateWindowDays,
    };
  });

  protected readonly choicesForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.duplicateWindowDays);
      atLeast(path.duplicateWindowDays, DUPLICATE_WINDOW_MIN);
      atMost(path.duplicateWindowDays, DUPLICATE_WINDOW_MAX);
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
