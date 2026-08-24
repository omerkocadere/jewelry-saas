import { rxResource } from '@angular/core/rxjs-interop';
import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { disabled, form, maxLength, pattern } from '@angular/forms/signals';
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
import { formatPhone, isTurkishLocal, TURKISH_PHONE_MASK } from '@shared/pipes/phone.pipe';
import { ButtonDirective } from 'primeng/button';
import { InputMaskDirective } from 'primeng/inputmask';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';

/** TC Kimlik No is exactly eleven digits — the same rule the backend validator applies. */
const NATIONAL_ID = /^[0-9]{11}$/;

/**
 * What the form writes, as its own name. `linkedSignal` hands the computation its own `previous`
 * value, so an inline object literal leaves the model inferring itself and lands as `unknown`.
 */
interface CustomerFormModel {
  fullName: string;
  type: CustomerType;
  phoneNumber: string;
  email: string;
  nationalId: string;
  taxNumber: string;
  taxOffice: string;
  address: string;
  city: string;
  notes: string;
  marketingConsent: boolean;
  tagIds: number[];
}

/**
 * Add or edit a customer card.
 *
 * Opened from the list and, once the POS phase lands, from the counter mid-sale — which is why it
 * asks for a name and nothing else as a hard requirement. A seller with a customer waiting types a
 * name and a phone number; the tax office can be filled in later from a desk.
 */
@Component({
  selector: 'app-customer-form-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    FloatLabel,
    InputMaskDirective,
    InputText,
    Select,
    Textarea,
    ToggleSwitch,
    SIGNAL_FORM,
  ],
  templateUrl: './customer-form-dialog.html',
})
export class CustomerFormDialog {
  private readonly api = inject(CustomersService);
  private readonly tagsApi = inject(CustomerTagsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The card to edit, or `null` to create one. */
  readonly customerId = input<number | null>(null);
  readonly saved = output<void>();

  protected readonly isEditMode = computed(() => this.customerId() !== null);

  protected readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('customerForm.editTitle') : this.t('customerForm.createTitle'),
  );

  private readonly tagsResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.tagsApi.getCustomerTags(),
  });

  /**
   * The card being edited, fetched here rather than handed in. A list row is a `CustomerListItemDto`
   * and carries six of the twelve fields this form writes — no email, no tax or identity number, no
   * address, no notes — so a whole-`CustomerDto` input would have left "edit" reachable from the
   * detail page alone.
   *
   * Idle in create mode and while closed: `undefined` params never fetch, which also makes reopening
   * the same customer a real parameter change and so a fresh read, with no `reload()` to remember.
   */
  private readonly cardResource = rxResource({
    params: () => (this.visible() ? (this.customerId() ?? undefined) : undefined),
    stream: ({ params }) => this.api.getCustomerById(params),
  });

  protected readonly isLoadingCard = this.cardResource.isLoading;

  private readonly cardData = computed<CustomerDto | null>(() =>
    this.cardResource.hasValue() ? this.cardResource.value() : null,
  );

  /**
   * The card held steady through the close animation. `p-dialog` keeps its content mounted while it
   * animates out and closing makes the resource idle, so a model seeded straight off
   * {@link cardData} would visibly empty the form on the way out.
   */
  private readonly editing = linkedSignal<CustomerDto | null, CustomerDto | null>({
    source: this.cardData,
    computation: (card, previous) => (!this.visible() && previous ? previous.value : card),
  });

  protected readonly tags = computed(() => this.tagsResource.value() ?? []);

  protected readonly typeOptions = computed(() =>
    (['Individual', 'Corporate'] as const).map((value) => ({
      value,
      label: this.t(`customer.type.${value}`),
    })),
  );

  /**
   * Seeded from the card every time the dialog opens, and again when the fetch lands under it.
   * `ResetOnDialogClose` (inside `SIGNAL_FORM`) clears `touched` so a reopen shows no red boxes.
   *
   * `visible()` is in the **source**, not merely read inside the computation: in create mode the
   * card stays `null` for the whole life of the dialog, so a source of the card alone would never
   * change and the next "New customer" would still hold the values of the one just saved.
   */
  private readonly draft = linkedSignal<
    { customer: CustomerDto | null; open: boolean },
    CustomerFormModel
  >({
    source: () => ({ customer: this.editing(), open: this.visible() }),
    computation: ({ customer, open }, previous) => {
      if (!open && previous) return previous.value;

      return {
        fullName: customer?.fullName ?? '',
        type: customer?.type ?? 'Individual',
        phoneNumber: formatPhone(customer?.phoneNumber),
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

  protected readonly phoneMask = TURKISH_PHONE_MASK;

  /**
   * Whether the phone box is a plain one rather than a masked Turkish number.
   *
   * Decided when the dialog opens, off the card it opened on, and re-decided on every open — never
   * per keystroke, which would flip the box out from under whoever is typing. A card already
   * holding a foreign number opens plain, so correcting an address cannot silently truncate it to
   * ten digits; everything else opens masked, which is the shop's every other customer.
   *
   * Writable, because that seed cannot cover *adding* a foreign customer — there is no number yet
   * to read the intent off. The template offers a toggle for exactly that case.
   */
  protected readonly foreignPhone = linkedSignal({
    source: () => ({ open: this.visible(), card: this.editing() }),
    computation: ({ card }) => card?.phoneNumber != null && !isTurkishLocal(card.phoneNumber),
  });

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

      // Edit mode seeds the model from a fetch. Left writable, anything typed in the gap is
      // overwritten the moment the card lands.
      disabled(path, { when: () => this.isLoadingCard() });
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const id = this.customerId();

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
            id !== null
              ? this.api.updateCustomer(id, { id, ...payload } satisfies UpdateCustomerCommand, o)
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
            this.t(id !== null ? 'customerForm.updateSuccess' : 'customerForm.createSuccess'),
          );
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
