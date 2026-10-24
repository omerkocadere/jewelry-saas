import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { disabled, form, maxLength, submit } from '@angular/forms/signals';
import type { TurkeyCity, WhatsAppCustomerDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitForBody, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { map, switchMap, timer } from 'rxjs';
import { customerClash } from './customer-clash';

const text = (value: string | null): string | null => value?.trim() || null;

/**
 * "Yeni müşteri" / "Müşteriyi düzenle": the name and phone — set right here, they follow on every WhatsApp order of the
 * customer — and the last address, offered to their next order. Typed to a customer already recorded, it does not
 * save a second: on a new customer it opens theirs, on an edit it offers to merge the two.
 */
@Component({
  selector: 'app-customer-dialog',
  imports: [AppDialog, ButtonDirective, FloatLabel, InputText, Message, SIGNAL_FORM, Select],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t(customer() ? 'orderTracking.customers.edit' : 'orderTracking.customers.add')"
      icon="pi-user"
      [busy]="customerForm().submitting()"
      width="max-w-lg"
      submitFor="customerForm"
      [submitLabel]="t('common.save')"
      [submitDisabled]="!!clash()"
    >
      <form id="customerForm" [formRoot]="customerForm" class="mt-2 flex flex-col gap-4">
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <input
              pInputText
              id="ot-customer-name"
              fluid
              autocomplete="off"
              [formField]="customerForm.customerName"
            />
            <label for="ot-customer-name">{{ t('orderTracking.field.customer') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="customerForm.customerName"
            [label]="t('orderTracking.field.customer')"
          />
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <input
              pInputText
              id="ot-customer-phone"
              type="tel"
              inputmode="tel"
              fluid
              autocomplete="off"
              [formField]="customerForm.phone"
            />
            <label for="ot-customer-phone">{{ t('orderTracking.field.phone') }}</label>
          </p-floatlabel>
          <app-field-error [field]="customerForm.phone" [label]="t('orderTracking.field.phone')" />
        </div>

        <!-- Another record already holds this phone and name: never a second one. -->
        @if (clash(); as other) {
          <p-message severity="warn" class="w-full">
            <span class="flex flex-col gap-2">
              @if (customer()) {
                <span>{{
                  t('orderTracking.customers.clash', { name: other.name, count: other.allOrders })
                }}</span>
                <span>
                  <button pButton type="button" size="small" (click)="merge()">
                    <i class="pi pi-sitemap" aria-hidden="true"></i>
                    {{ t('orderTracking.customers.merge') }}
                  </button>
                </span>
              } @else {
                <span>{{ t('orderTracking.customers.exists') }}</span>
                <span>
                  <button
                    pButton
                    type="button"
                    size="small"
                    [outlined]="true"
                    (click)="openExisting.emit(other.id)"
                  >
                    {{ t('orderTracking.customers.openExisting') }}
                  </button>
                </span>
              }
            </span>
          </p-message>
        }

        <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <p-floatlabel variant="on">
            <p-select
              inputId="ot-customer-city"
              [formField]="customerForm.city"
              (onChange)="customerForm.district().value.set(null)"
              [options]="cityOptions()"
              [filter]="true"
              [resetFilterOnHide]="true"
              [showClear]="true"
              appendTo="body"
              fluid
            />
            <label for="ot-customer-city">{{ t('orderTracking.field.city') }}</label>
          </p-floatlabel>
          <p-floatlabel variant="on">
            <p-select
              inputId="ot-customer-district"
              [formField]="customerForm.district"
              [options]="districtOptions()"
              [filter]="true"
              [resetFilterOnHide]="true"
              [showClear]="true"
              appendTo="body"
              fluid
            />
            <label for="ot-customer-district">{{ t('orderTracking.field.district') }}</label>
          </p-floatlabel>
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <input
              pInputText
              id="ot-customer-address"
              fluid
              autocomplete="off"
              [formField]="customerForm.addressLine"
            />
            <label for="ot-customer-address">{{ t('orderTracking.field.address') }}</label>
          </p-floatlabel>
          <small class="text-muted-color">{{ t('orderTracking.customers.addressHint') }}</small>
        </div>
        <app-field-error [field]="customerForm" />
      </form>
    </app-dialog>
  `,
})
export class CustomerDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The customer being edited; none adds one. */
  readonly customer = input<WhatsAppCustomerDto | null>(null);
  readonly saved = output<void>();
  /** A new customer typed as one already recorded: the page opens that one instead. */
  readonly openExisting = output<number>();

  private readonly placesResource = rxResource({ stream: () => this.api.getTurkeyPlaces() });
  private readonly places = valueOr(this.placesResource, [] as TurkeyCity[]);
  protected readonly cityOptions = computed(() => this.places().map((p) => p.city));
  protected readonly districtOptions = computed(() => {
    const city = this.draft().city;
    return this.places().find((p) => p.city === city)?.districts ?? [];
  });

  private readonly draft = linkedSignal({
    source: () => ({ open: this.visible(), customer: this.customer() }),
    computation: ({ customer }) => ({
      customerName: customer?.customerName ?? '',
      phone: customer?.phone ?? '',
      city: customer?.city ?? (null as string | null),
      district: customer?.district ?? (null as string | null),
      addressLine: customer?.addressLine ?? '',
    }),
  });

  /** The name and phone typed, once both are there — compared by value, so a change elsewhere asks nothing. */
  private readonly typed = computed(
    () => {
      const name = this.draft().customerName.trim();
      const phone = this.draft().phone.trim();
      return this.visible() && name.length >= 2 && phone.replace(/\D/g, '').length >= 10
        ? { name, phone }
        : undefined;
    },
    { equal: (a, b) => a?.name === b?.name && a?.phone === b?.phone },
  );

  // A short wait inside the stream: a new name or phone typed drops the wait before anything is asked. The answer
  // carries what it was asked of, so one about the name typed before decides nothing.
  private readonly clashResource = rxResource({
    params: () => this.typed(),
    stream: ({ params }) =>
      timer(400).pipe(
        switchMap(() =>
          this.api.getOrderCustomers(
            { Name: params.name, Phone: params.phone, PageSize: 1 },
            suppressErrors(),
          ),
        ),
        map((page) => {
          const found = page.items[0];
          return {
            ...params,
            customer: found ? { id: found.id, name: found.name, allOrders: found.allOrders } : null,
          };
        }),
      ),
  });
  private readonly clashAnswer = valueOr(this.clashResource, undefined);

  /** Another record holding what is typed — never the one edited. */
  protected readonly clash = computed(() =>
    customerClash(this.customer()?.id ?? null, this.typed(), this.clashAnswer()),
  );

  /** "Birleştir": the save that joins this record into the other. */
  private readonly merging = signal(false);

  protected readonly customerForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.customerName);
      requiredWhenTouched(path.phone);
      maxLength(path.customerName, 200);
      maxLength(path.addressLine, 1000);
      // The district list is the province's: nothing to choose from before one is chosen.
      disabled(path.district, { when: ({ valueOf }) => !valueOf(path.city) });
    },
    {
      submission: {
        action: async (field) => {
          const d = this.draft();
          const body = {
            customerName: d.customerName.trim(),
            phone: d.phone.trim(),
            city: d.city,
            district: d.city ? d.district : null,
            addressLine: text(d.addressLine),
          };
          const editing = this.customer();
          const merge = this.merging();
          this.merging.set(false);

          if (editing) {
            const failure = await submitToApi(field, (o) =>
              this.api.updateWhatsAppCustomer(editing.id, { ...body, id: editing.id, merge }, o),
            );
            if (failure) return failure;
          } else {
            const sent = await submitForBody(field, (o) => this.api.addWhatsAppCustomer(body, o));
            if (sent.failure) return sent.failure;
          }
          this.toast.success(
            this.t(merge ? 'orderTracking.customers.merged' : 'orderTracking.customers.saved'),
          );
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );

  protected async merge(): Promise<void> {
    this.merging.set(true);
    try {
      await submit(this.customerForm);
    } finally {
      // A save the form refused never ran: the next plain save is no merge.
      this.merging.set(false);
    }
  }
}
