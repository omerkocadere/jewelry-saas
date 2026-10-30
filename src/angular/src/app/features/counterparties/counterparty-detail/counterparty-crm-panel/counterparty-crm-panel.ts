import { Component, computed, inject, input, linkedSignal, LOCALE_ID, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { applyEach, disabled, form, maxLength, type FieldTree } from '@angular/forms/signals';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import { CounterpartyTagsService } from '@core/api/counterparty-tags/counterparty-tags.service';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type {
  CategoryMeasurementType,
  CounterpartyDto,
  MeasurementInput,
  SettlementUnit,
  SpecialDateInput,
  SpecialDateKind,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { atMost, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { settlementUnitOptions } from '@shared/money';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { lastValueFrom } from 'rxjs';

/** A special-date row while it is being edited: the picker works in `Date`, the API in `DateOnly`. */
interface DateRow {
  readonly id: number | null;
  kind: SpecialDateKind;
  date: Date | null;
  label: string;
}

/**
 * The dates section's model. The array is named as the command names it, so a refused row comes back
 * as `dates[2].label` and {@link submitToApi} finds the box it is about.
 */
interface DatesDraft {
  dates: DateRow[];
}

/** A measurement row. Keyed by kind, because a customer has one ring size. */
interface MeasurementRow {
  readonly measurementType: CategoryMeasurementType;
  value: number | null;
  note: string;
}

/**
 * The measurements section's model — `rows`, not the command's `measurements`, on purpose. The four
 * boxes are always drawn and an empty one is not sent, so the server numbers what it refuses by the
 * rows it was handed, not by the boxes: its `measurements[0]` may be the third box. Under its own
 * name such a message would land under the wrong box; under this one it finds no field and is said
 * once for the section. Every rule the server holds for a row is the form's own as well
 * ({@link MAX_MEASUREMENT}, {@link MAX_MEASUREMENT_NOTE}), so the box itself says it before any
 * request — the server's copy is only reached if the two ever drift.
 */
interface MeasurementsDraft {
  rows: MeasurementRow[];
}

interface TagsDraft {
  tagIds: number[];
}

interface CreditLimitDraft {
  limit: number | null;
  unit: SettlementUnit;
}

const MEASUREMENT_TYPES: CategoryMeasurementType[] = ['Size', 'Length', 'Width', 'Diameter'];
const DATE_KINDS: SpecialDateKind[] = ['Birthday', 'Anniversary', 'Other'];

/** The measurement column is `decimal(5,2)` — `SetMeasurementsCommandValidator.MaxValue`. */
const MAX_MEASUREMENT = 999.99;
/** `SetMeasurementsCommandValidator`, the note. */
const MAX_MEASUREMENT_NOTE = 200;
/** `SetSpecialDatesCommandValidator`, the label. */
const MAX_DATE_LABEL = 100;

/** By what it says, not by identity: every reload of the card is a new object with the same facts. */
const sameValue = <T>(a: T, b: T): boolean => JSON.stringify(a) === JSON.stringify(b);

/**
 * The relationship half of a customer card: recurring dates, measurements, tags, the KVKK answer,
 * and the tenant's risk limit.
 *
 * Four independent forms rather than one big save, because they are four independent decisions and a
 * jeweler who added a birthday should not have to think about the credit limit to store it. Each
 * section is its own Signal Form, saved through {@link submitToApi}, so what the server refuses is
 * said under the box it is about rather than flattened into one toast.
 *
 * <p><b>A save in one section leaves the others' typing alone.</b> Every save reads the card again,
 * and each section's model is re-seeded only when the server's copy of <i>that section</i> has moved
 * — its source is compared by value, not by the card object. A birthday saved while a ring size
 * sits typed and unsaved below it keeps the ring size.</p>
 *
 * Consent is the exception that saves on the switch itself — it is one boolean, and a legal record
 * that needs a second click to take effect is one that quietly does not.
 */
@Component({
  selector: 'app-counterparty-crm-panel',
  imports: [
    FormsModule,
    ButtonDirective,
    DatePicker,
    InputNumber,
    InputText,
    Select,
    SIGNAL_FORM,
    ToggleSwitch,
  ],
  templateUrl: './counterparty-crm-panel.html',
})
export class CounterpartyCrmPanel {
  protected readonly locale = inject(LOCALE_ID);
  private readonly customers = inject(CounterpartiesService);
  private readonly accounts = inject(CurrentAccountsService);
  private readonly tagsApi = inject(CounterpartyTagsService);
  private readonly toast = inject(ToastHelper);
  protected readonly session = inject(SessionStore);
  protected readonly t = injectT();

  readonly customer = input.required<CounterpartyDto>();
  /** A section was saved: the card above reads itself again rather than guessing what moved. */
  readonly changed = output<void>();

  private readonly tagsResource = rxResource({
    params: () => ({}),
    stream: () => this.tagsApi.getCounterpartyTags(),
  });

  protected readonly tags = valueOr(this.tagsResource, []);

  // ── What the server holds, per section ───────────────────────────
  // Each compared by value, so a reload of the card that left a section as it was does not re-seed
  // that section's model and throw away what is typed in it.

  private readonly savedDates = computed(() => this.customer().specialDates, { equal: sameValue });

  private readonly savedMeasurements = computed(() => this.customer().measurements, {
    equal: sameValue,
  });

  private readonly savedTagIds = computed(() => this.customer().tags.map((tag) => tag.id), {
    equal: sameValue,
  });

  private readonly savedConsent = computed(() => this.customer().marketingConsent);

  private readonly savedLimit = computed(
    () => ({
      limit: this.customer().creditLimit ?? null,
      unit: this.customer().creditLimitUnit ?? 'TRY',
    }),
    { equal: sameValue },
  );

  // ── Editable copies ──────────────────────────────────────────────
  // Fresh objects on every seed: the form follows a row by its object, so a re-seed starts its boxes
  // again untouched.

  private readonly datesDraft = linkedSignal<DatesDraft>(() => ({
    dates: this.savedDates().map((d) => ({
      id: d.id,
      kind: d.kind,
      // A `DateOnly` read as a day on the reader's own calendar — `new Date('2026-05-12')` is UTC
      // midnight, which west of Greenwich is the 11th, and saving it back would move it a day.
      date: parseDay(d.date),
      label: d.label ?? '',
    })),
  }));

  private readonly measurementsDraft = linkedSignal<MeasurementsDraft>(() => {
    const saved = this.savedMeasurements();

    return {
      rows: MEASUREMENT_TYPES.map((measurementType) => {
        const existing = saved.find((m) => m.measurementType === measurementType);

        return { measurementType, value: existing?.value ?? null, note: existing?.note ?? '' };
      }),
    };
  });

  private readonly tagsDraft = linkedSignal<TagsDraft>(() => ({ tagIds: [...this.savedTagIds()] }));

  protected readonly consent = linkedSignal(() => this.savedConsent());

  private readonly limitDraft = linkedSignal<CreditLimitDraft>(() => ({ ...this.savedLimit() }));

  // ── The four forms ───────────────────────────────────────────────

  protected readonly datesForm = form(
    this.datesDraft,
    (path) => applyEach(path.dates, (row) => maxLength(row.label, MAX_DATE_LABEL)),
    { submission: { action: (field) => this.saveDates(field) } },
  );

  protected readonly measurementsForm = form(
    this.measurementsDraft,
    (path) =>
      applyEach(path.rows, (row) => {
        // `atMost`, not `max`: `max` hands the bound to the box, which would move a typed 1000 to
        // 999,99 as focus left it and save that. The box keeps `[min]="0"` only.
        atMost(row.value, MAX_MEASUREMENT);
        maxLength(row.note, MAX_MEASUREMENT_NOTE);
      }),
    { submission: { action: (field) => this.saveMeasurements(field) } },
  );

  protected readonly tagsForm = form(this.tagsDraft, {
    submission: { action: (field) => this.saveTags(field) },
  });

  protected readonly limitForm = form(
    this.limitDraft,
    (path) => {
      // "50,000 of what?" is asked only once there is a figure — said here, because `[formField]`
      // binds the control's disabled state itself.
      disabled(path.unit, { when: ({ valueOf }) => valueOf(path.limit) === null });
    },
    { submission: { action: (field) => this.saveCreditLimit(field) } },
  );

  // ── Options ──────────────────────────────────────────────────────
  protected readonly kindOptions = computed(() =>
    DATE_KINDS.map((value) => ({ value, label: this.t(`customer.specialDateKind.${value}`) })),
  );

  protected readonly unitOptions = computed(() => settlementUnitOptions(this.t));

  protected measurementLabel(type: CategoryMeasurementType): string {
    return this.t(`customer.measurement.${type}`);
  }

  // ── Special dates ────────────────────────────────────────────────
  protected addDateRow(): void {
    this.datesDraft.update(({ dates }) => ({
      dates: [...dates, { id: null, kind: 'Birthday', date: null, label: '' }],
    }));
  }

  protected removeDateRow(index: number): void {
    this.datesDraft.update(({ dates }) => ({ dates: dates.filter((_, i) => i !== index) }));
  }

  private async saveDates(field: FieldTree<DatesDraft>) {
    // A row with no date is one the jeweler opened and did not fill; dropping it beats refusing the
    // whole save over it. Dropped from the editor too, not only from what is sent, so the rows the
    // server numbers are the rows on screen and a refusal lands under its own row.
    const kept = this.datesDraft().dates.filter(
      (row): row is DateRow & { date: Date } => row.date !== null,
    );
    this.datesDraft.set({ dates: kept });

    const dates: SpecialDateInput[] = kept.map((row) => ({
      id: row.id,
      kind: row.kind,
      // The picker works in local time; `toISOString()` would shift a midnight birthday to the
      // day before for anyone east of UTC — which is everyone using this app.
      date: formatDay(row.date)!,
      label: row.label || null,
    }));

    const id = this.customer().id;
    const failure = await submitToApi(field, (o) =>
      this.customers.setSpecialDates(id, { counterpartyId: id, dates }, o),
    );
    if (failure) return failure;

    this.announceSaved();
    return undefined;
  }

  // ── Measurements ─────────────────────────────────────────────────
  private async saveMeasurements(field: FieldTree<MeasurementsDraft>) {
    // An emptied box means "we no longer know this", which is a removal, not a zero.
    const measurements: MeasurementInput[] = this.measurementsDraft().rows.flatMap((row) =>
      row.value !== null && row.value > 0
        ? [{ measurementType: row.measurementType, value: row.value, note: row.note || null }]
        : [],
    );

    const id = this.customer().id;
    const failure = await submitToApi(field, (o) =>
      this.customers.setMeasurements(id, { counterpartyId: id, measurements }, o),
    );
    if (failure) return failure;

    this.announceSaved();
    return undefined;
  }

  // ── Tags ─────────────────────────────────────────────────────────
  private async saveTags(field: FieldTree<TagsDraft>) {
    const id = this.customer().id;
    const { tagIds } = this.tagsDraft();

    const failure = await submitToApi(field, (o) =>
      this.customers.setCounterpartyTags(id, { counterpartyId: id, tagIds }, o),
    );
    if (failure) return failure;

    this.announceSaved();
    return undefined;
  }

  // ── KVKK ─────────────────────────────────────────────────────────
  /**
   * Applied first and reverted on failure. Writing the old value back on success would leave the
   * switch showing the state the server refused, because `ngModel` only reacts to a changed value.
   */
  protected async setConsent(value: boolean): Promise<void> {
    const previous = this.consent();
    this.consent.set(value);

    try {
      await lastValueFrom(
        this.customers.setMarketingConsent(this.customer().id, {
          counterpartyId: this.customer().id,
          consent: value,
        }),
      );
      this.announceSaved();
    } catch {
      this.consent.set(previous);
    }
  }

  // ── Risk limit ───────────────────────────────────────────────────
  private async saveCreditLimit(field: FieldTree<CreditLimitDraft>) {
    const id = this.customer().id;
    const { limit, unit } = this.limitDraft();

    const failure = await submitToApi(field, (o) =>
      this.accounts.setCreditLimit(
        id,
        {
          counterpartyId: id,
          limit,
          // Clearing the limit clears its unit too: "50,000 of what?" is not a limit, and the
          // backend refuses it rather than guessing.
          unit: limit === null ? null : unit,
        },
        o,
      ),
    );
    if (failure) return failure;

    this.announceSaved();
    return undefined;
  }

  /** What every section does once the server has said yes: say so, and tell the card above. */
  private announceSaved(): void {
    this.toast.success(this.t('counterparty.saved'));
    this.changed.emit();
  }
}
