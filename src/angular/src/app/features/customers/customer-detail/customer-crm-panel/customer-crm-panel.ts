import {
  computed,
  inject,
  input,
  linkedSignal,
  output,
  signal,
  Component,
  LOCALE_ID,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { rxResource } from '@angular/core/rxjs-interop';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import { CustomersService } from '@core/api/customers/customers.service';
import { CustomerTagsService } from '@core/api/customer-tags/customer-tags.service';
import type {
  CategoryMeasurementType,
  CustomerDto,
  MeasurementInput,
  SettlementUnit,
  SpecialDateInput,
  SpecialDateKind,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { SETTLEMENT_UNITS } from '@shared/valuables/settlement';

/** A special-date row while it is being edited: the picker works in `Date`, the API in `DateOnly`. */
interface DateRow {
  id: number | null;
  kind: SpecialDateKind;
  date: Date | null;
  label: string;
}

/** A measurement row. Keyed by kind, because a customer has one ring size. */
interface MeasurementRow {
  measurementType: CategoryMeasurementType;
  value: number | null;
  note: string;
}

const MEASUREMENT_TYPES: CategoryMeasurementType[] = ['Size', 'Length', 'Width', 'Diameter'];
const DATE_KINDS: SpecialDateKind[] = ['Birthday', 'Anniversary', 'Other'];

/**
 * The relationship half of a customer card: recurring dates, measurements, tags, the KVKK answer,
 * and the shop's risk limit.
 *
 * Four independent writes rather than one big save, because they are four independent decisions and
 * a jeweler who added a birthday should not have to think about the credit limit to store it. Each
 * section says what it saved.
 *
 * Consent is the exception that saves on the switch itself — it is one boolean, and a legal record
 * that needs a second click to take effect is one that quietly does not.
 */
@Component({
  selector: 'app-customer-crm-panel',
  imports: [FormsModule, ButtonDirective, DatePicker, InputNumber, InputText, Select, ToggleSwitch],
  templateUrl: './customer-crm-panel.html',
})
export class CustomerCrmPanel {
  protected readonly locale = inject(LOCALE_ID);
  private readonly customers = inject(CustomersService);
  private readonly accounts = inject(CurrentAccountsService);
  private readonly tagsApi = inject(CustomerTagsService);
  private readonly toast = inject(ToastHelper);
  protected readonly session = inject(SessionStore);
  protected readonly t = injectT();

  readonly customer = input.required<CustomerDto>();
  /** Something was saved that the card above shows too — it refetches rather than guessing. */
  readonly changed = output<void>();

  private readonly tagsResource = rxResource({
    params: () => ({}),
    stream: () => this.tagsApi.getCustomerTags(),
  });

  protected readonly tags = computed(() => this.tagsResource.value() ?? []);

  // ── Editable copies ──────────────────────────────────────────────
  // Seeded from the card and re-seeded whenever it reloads, so a save elsewhere on the page does not
  // leave a stale draft sitting under it.
  protected readonly dateRows = linkedSignal<CustomerDto, DateRow[]>({
    source: this.customer,
    computation: (customer) =>
      customer.specialDates.map((d) => ({
        id: d.id,
        kind: d.kind,
        date: new Date(d.date),
        label: d.label ?? '',
      })),
  });

  protected readonly measurementRows = linkedSignal<CustomerDto, MeasurementRow[]>({
    source: this.customer,
    computation: (customer) =>
      MEASUREMENT_TYPES.map((measurementType) => {
        const existing = customer.measurements.find((m) => m.measurementType === measurementType);

        return {
          measurementType,
          value: existing?.value ?? null,
          note: existing?.note ?? '',
        };
      }),
  });

  protected readonly tagIds = linkedSignal<CustomerDto, number[]>({
    source: this.customer,
    computation: (customer) => customer.tags.map((t) => t.id),
  });

  protected readonly consent = linkedSignal<CustomerDto, boolean>({
    source: this.customer,
    computation: (customer) => customer.marketingConsent,
  });

  protected readonly creditLimit = linkedSignal<CustomerDto, number | null>({
    source: this.customer,
    computation: (customer) => customer.creditLimit ?? null,
  });

  protected readonly creditLimitUnit = linkedSignal<CustomerDto, SettlementUnit>({
    source: this.customer,
    computation: (customer) => customer.creditLimitUnit ?? 'TRY',
  });

  protected readonly savingDates = signal(false);
  protected readonly savingMeasurements = signal(false);
  protected readonly savingTags = signal(false);
  protected readonly savingLimit = signal(false);

  // ── Options ──────────────────────────────────────────────────────
  protected readonly kindOptions = computed(() =>
    DATE_KINDS.map((value) => ({ value, label: this.t(`customer.specialDateKind.${value}`) })),
  );

  protected readonly unitOptions = computed(() =>
    SETTLEMENT_UNITS.map((value) => ({ value, label: this.t(`settlementUnit.${value}`) })),
  );

  protected measurementLabel(type: CategoryMeasurementType): string {
    return this.t(`customer.measurement.${type}`);
  }

  // ── Special dates ────────────────────────────────────────────────
  protected addDateRow(): void {
    this.dateRows.update((rows) => [
      ...rows,
      { id: null, kind: 'Birthday', date: null, label: '' },
    ]);
  }

  protected removeDateRow(index: number): void {
    this.dateRows.update((rows) => rows.filter((_, i) => i !== index));
  }

  protected async saveDates(): Promise<void> {
    // A row with no date is one the jeweler opened and did not fill; dropping it silently beats
    // refusing the whole save over it.
    const dates: SpecialDateInput[] = this.dateRows()
      .filter((row) => row.date !== null)
      .map((row) => ({
        id: row.id,
        kind: row.kind,
        // The picker works in local time; `toISOString()` would shift a midnight birthday to the
        // day before for anyone east of UTC — which is everyone using this app.
        date: toDateOnly(row.date!),
        label: row.label || null,
      }));

    await this.save(this.savingDates, () =>
      lastValueFrom(
        this.customers.setSpecialDates(this.customer().id, {
          customerId: this.customer().id,
          dates,
        }),
      ),
    );
  }

  // ── Measurements ─────────────────────────────────────────────────
  protected async saveMeasurements(): Promise<void> {
    // An emptied box means "we no longer know this", which is a removal, not a zero.
    const measurements: MeasurementInput[] = this.measurementRows()
      .filter((row) => row.value !== null && row.value > 0)
      .map((row) => ({
        measurementType: row.measurementType,
        value: row.value!,
        note: row.note || null,
      }));

    await this.save(this.savingMeasurements, () =>
      lastValueFrom(
        this.customers.setMeasurements(this.customer().id, {
          customerId: this.customer().id,
          measurements,
        }),
      ),
    );
  }

  // ── Tags ─────────────────────────────────────────────────────────
  protected async saveTags(): Promise<void> {
    await this.save(this.savingTags, () =>
      lastValueFrom(
        this.customers.setCustomerTags(this.customer().id, {
          customerId: this.customer().id,
          tagIds: this.tagIds(),
        }),
      ),
    );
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
          customerId: this.customer().id,
          consent: value,
        }),
      );
      this.toast.success(this.t('customer.saved'));
      this.changed.emit();
    } catch {
      this.consent.set(previous);
    }
  }

  // ── Risk limit ───────────────────────────────────────────────────
  protected async saveCreditLimit(): Promise<void> {
    const limit = this.creditLimit();

    await this.save(this.savingLimit, () =>
      lastValueFrom(
        this.accounts.setCreditLimit(this.customer().id, {
          customerId: this.customer().id,
          limit,
          // Clearing the limit clears its unit too: "50,000 of what?" is not a limit, and the
          // backend refuses it rather than guessing.
          unit: limit === null ? null : this.creditLimitUnit(),
        }),
      ),
    );
  }

  /** The shape every section share: flag, call, toast, tell the card above. */
  private async save(flag: ReturnType<typeof signal<boolean>>, call: () => Promise<unknown>) {
    flag.set(true);

    try {
      await call();
      this.toast.success(this.t('customer.saved'));
      this.changed.emit();
    } catch {
      // The error interceptor has already reported it, with the field names when it was a validator.
    } finally {
      flag.set(false);
    }
  }
}

/** `YYYY-MM-DD` in the picker's own (local) calendar — see the comment at the call site. */
function toDateOnly(date: Date): string {
  const month = `${date.getMonth() + 1}`.padStart(2, '0');
  const day = `${date.getDate()}`.padStart(2, '0');

  return `${date.getFullYear()}-${month}-${day}`;
}
