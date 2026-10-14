import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { FieldTree } from '@angular/forms/signals';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { labelledOptions } from '@shared/utils/labelled-options';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { CITIZEN_DOCUMENTS, FOREIGNER_DOCUMENTS, type DetailsBoxes } from './identity-boxes';

/** One person's fields in the form — the form's own root for the customer, `representative` for a company's. */
export interface PersonFields {
  readonly fullName: FieldTree<string>;
  readonly nationalId: FieldTree<string>;
  readonly address: FieldTree<string>;
  readonly details: FieldTree<DetailsBoxes>;
}

/**
 * A person's boxes on the identification form: the customer's own, and a company representative's — one set, so a box
 * added for one is asked of the other.
 *
 * <p>The name, and the TCKN of a Turkish citizen, on every method; the rest only on a `typed` form. What is required is
 * the form's schema (`personRules`), not this: the boxes only show what is asked.</p>
 */
@Component({
  selector: 'app-identity-person-fields',
  imports: [DatePicker, FloatLabel, InputText, NgTemplateOutlet, Select, ToggleSwitch, SIGNAL_FORM],
  templateUrl: './identity-person-fields.html',
  host: { class: 'contents' },
})
export class IdentityPersonFields {
  protected readonly t = injectT();

  readonly person = input.required<PersonFields>();

  /** Starts every box's id, so the customer's and the representative's do not collide on one form. */
  readonly idPrefix = input.required<string>();

  /** Whether the seller types the whole form in — everything but a blank form the customer fills by hand. */
  readonly typed = input.required<boolean>();

  /** The phone box, drawn beside the occupation: the customer's own. A representative gives none. */
  readonly phone = input<FieldTree<string>>();

  protected readonly foreign = computed(() => this.person().details.isForeignNational().value());

  protected readonly documents = computed(() =>
    labelledOptions(
      this.t,
      this.foreign() ? FOREIGNER_DOCUMENTS : CITIZEN_DOCUMENTS,
      'identification.document',
    ),
  );

  /** A birth date is before today — the server's rule (`RecordIdentityVerificationCommandValidator`), so yesterday at most. */
  protected readonly latestBirthDate = yesterday();
}

function yesterday(): Date {
  const day = new Date();
  day.setDate(day.getDate() - 1);
  return day;
}
