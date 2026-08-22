import { rxResource } from '@angular/core/rxjs-interop';
import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength, pattern } from '@angular/forms/signals';
import { CustomersService } from '@core/api/customers/customers.service';
import { CustomerTagsService } from '@core/api/customer-tags/customer-tags.service';
import type {
  CreateCustomerCommand,
  CustomerDto,
  CustomerType,
  UpdateCustomerCommand,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';

/** TC Kimlik No is exactly eleven digits — the same rule the backend validator applies. */
const NATIONAL_ID = /^[0-9]{11}$/;

/**
 * Add or edit a customer card.
 *
 * Opened from the list and, once the POS phase lands, from the counter mid-sale — which is why it
 * asks for a name and nothing else as a hard requirement. A seller with a customer waiting types a
 * name and a phone number; the tax office can be filled in later from a desk.
 */
@Component({
  selector: 'app-customer-form-dialog',
  imports: [AppDialog, FloatLabel, InputText, Select, Textarea, ToggleSwitch, SIGNAL_FORM],
  templateUrl: './customer-form-dialog.html',
})
export class CustomerFormDialog {
  private readonly api = inject(CustomersService);
  private readonly tagsApi = inject(CustomerTagsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The card being edited, or `null` to create one. */
  readonly customer = input<CustomerDto | null>(null);
  readonly saved = output<void>();

  protected readonly isEditMode = computed(() => this.customer() !== null);

  protected readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('customerForm.editTitle') : this.t('customerForm.createTitle'),
  );

  private readonly tagsResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.tagsApi.getCustomerTags(),
  });

  protected readonly tags = computed(() => this.tagsResource.value() ?? []);

  protected readonly typeOptions = computed(() =>
    (['Individual', 'Corporate'] as const).map((value) => ({
      value,
      label: this.t(`customer.type.${value}`),
    })),
  );

  /**
   * Seeded from the card every time the dialog opens, and again if the card changes under it.
   * `ResetOnDialogClose` (inside `SIGNAL_FORM`) clears `touched` so a reopen shows no red boxes.
   */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => {
      const customer = this.customer();

      return {
        fullName: customer?.fullName ?? '',
        type: (customer?.type ?? 'Individual') as CustomerType,
        phoneNumber: customer?.phoneNumber ?? '',
        email: customer?.email ?? '',
        nationalId: customer?.nationalId ?? '',
        taxNumber: customer?.taxNumber ?? '',
        taxOffice: customer?.taxOffice ?? '',
        address: customer?.address ?? '',
        city: customer?.city ?? '',
        notes: customer?.notes ?? '',
        marketingConsent: customer?.marketingConsent ?? false,
        tagIds: (customer?.tags ?? []).map((tag) => tag.id),
      };
    },
  });

  /** Corporate identity fields only exist for a company — see the template. */
  protected readonly isCorporate = computed(() => this.draft().type === 'Corporate');

  protected readonly customerForm = form(
    this.draft,
    (path) => {
      // Mirrors CustomerCardRules on the backend, lengths included: a 300-character name reaching a
      // nvarchar(200) column is a 500 the counter cannot act on instead of a field error it can.
      requiredWhenTouched(path.fullName);
      maxLength(path.fullName, 200);
      maxLength(path.phoneNumber, 30);
      maxLength(path.email, 256);
      pattern(path.nationalId, NATIONAL_ID, {
        when: ({ value }) => value().trim().length > 0,
        message: () => this.t('customerForm.nationalIdFormat'),
      });
      maxLength(path.taxNumber, 20);
      maxLength(path.taxOffice, 100);
      maxLength(path.address, 500);
      maxLength(path.city, 100);
      maxLength(path.notes, 2000);
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const existing = this.customer();

          // An emptied box clears the column rather than storing "". The phone number keeps whatever
          // shape it was typed in — the server canonicalises it, and doing it twice in two places is
          // how the two rules drift.
          const payload = {
            fullName: draft.fullName,
            type: draft.type,
            phoneNumber: draft.phoneNumber || null,
            email: draft.email || null,
            nationalId: draft.nationalId || null,
            taxNumber: draft.taxNumber || null,
            taxOffice: draft.taxOffice || null,
            address: draft.address || null,
            city: draft.city || null,
            notes: draft.notes || null,
            tagIds: draft.tagIds,
          };

          const failure = await submitToApi(field, (o) =>
            existing
              ? this.api.updateCustomer(
                  existing.id,
                  { id: existing.id, ...payload } satisfies UpdateCustomerCommand,
                  o,
                )
              : this.api.createCustomer(
                  {
                    ...payload,
                    // Only on create. Every later change goes through the consent switch on the
                    // card, so its timestamp records when consent was actually given rather than
                    // when someone last corrected an address.
                    marketingConsent: draft.marketingConsent,
                  } satisfies CreateCustomerCommand,
                  o,
                ),
          );

          if (failure) return failure;

          this.toast.success(
            this.t(existing ? 'customerForm.updateSuccess' : 'customerForm.createSuccess'),
          );
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
