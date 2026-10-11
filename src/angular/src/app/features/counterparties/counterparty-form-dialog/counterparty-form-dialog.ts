import { rxResource } from '@angular/core/rxjs-interop';
import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { disabled, form, maxLength, pattern } from '@angular/forms/signals';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import { CounterpartyTagsService } from '@core/api/counterparty-tags/counterparty-tags.service';
import type {
  CounterpartyRole,
  CreateCounterpartyCommand,
  CounterpartyDto,
  CounterpartyType,
  UpdateCounterpartyCommand,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog, LoadError } from '@shared/ui';
import { formatPhone } from '@shared/phone';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';
import {
  CARD_ROLES,
  CARD_WORDING,
  cardRoleOptions,
  cardTypeOptions,
  SUPPLIER_ROLES,
  type CardKind,
} from '../card-kind';

/** TC Kimlik No is exactly eleven digits — the same rule the backend validator applies. */
const NATIONAL_ID = /^[0-9]{11}$/;

/**
 * What the form writes, as its own name. `linkedSignal` hands the computation its own `previous`
 * value, so an inline object literal leaves the model inferring itself and lands as `unknown`.
 */
interface CounterpartyFormModel {
  fullName: string;
  type: CounterpartyType;
  role: CounterpartyRole;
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
 * Add or edit a card — a customer's, or a supplier's (a wholesaler's or a workshop's).
 *
 * Opened from the list and, once the POS phase lands, from the counter mid-sale — which is why it
 * asks for a name and nothing else as a hard requirement. A seller with a customer waiting types a
 * name and a phone number; the tax office can be filled in later from a desk.
 *
 * The same boxes for either kind, under the kind's own words ({@link kind}): a supplier is added as
 * a supplier, never as a customer whose role is then changed.
 */
@Component({
  selector: 'app-counterparty-form-dialog',
  imports: [
    AppDialog,
    FloatLabel,
    InputText,
    LoadError,
    Select,
    Textarea,
    ToggleSwitch,
    SIGNAL_FORM,
  ],
  templateUrl: './counterparty-form-dialog.html',
})
export class CounterpartyFormDialog {
  private readonly api = inject(CounterpartiesService);
  private readonly tagsApi = inject(CounterpartyTagsService);
  private readonly toast = inject(ToastHelper);
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The card to edit, or `null` to create one. */
  readonly counterpartyId = input<number | null>(null);
  /**
   * Whose card this is: the list's own kind when adding, the card's when editing. It words the
   * dialog, and decides what a new card starts as.
   */
  readonly kind = input<CardKind>('customer');
  readonly saved = output<void>();

  protected readonly isEditMode = computed(() => this.counterpartyId() !== null);

  protected readonly wording = computed(() => CARD_WORDING[this.kind()]);

  protected readonly dialogTitle = computed(() =>
    this.t(this.isEditMode() ? this.wording().editTitle : this.wording().createTitle),
  );

  private readonly tagsResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.tagsApi.getCounterpartyTags(),
  });

  /**
   * The card being edited, fetched here rather than handed in. A list row is a `CounterpartyListItemDto`
   * and carries six of the twelve fields this form writes — no email, no tax or identity number, no
   * address, no notes — so a whole-`CounterpartyDto` input would have left "edit" reachable from the
   * detail page alone.
   *
   * Idle in create mode and while closed: `undefined` params never fetch, which also makes reopening
   * the same customer a real parameter change and so a fresh read, with no `reload()` to remember.
   *
   * Toast suppressed: a failed read is said in the dialog, with its retry, in place of the form.
   */
  private readonly cardResource = rxResource({
    params: () => (this.visible() ? (this.counterpartyId() ?? undefined) : undefined),
    stream: ({ params }) => this.api.getCounterpartyById(params, suppressErrors()),
  });

  protected readonly isLoadingCard = this.cardResource.isLoading;

  /** The card to edit could not be read: the dialog offers the read again, never a blank form. */
  protected readonly cardFailed = computed(() => this.cardResource.status() === 'error');

  protected retryCard(): void {
    this.cardResource.reload();
  }

  private readonly cardData = computed<CounterpartyDto | null>(() =>
    this.cardResource.hasValue() ? this.cardResource.value() : null,
  );

  /**
   * The card held steady through the close animation. `p-dialog` keeps its content mounted while it
   * animates out and closing makes the resource idle, so a model seeded straight off
   * {@link cardData} would visibly empty the form on the way out.
   */
  private readonly editing = linkedSignal<CounterpartyDto | null, CounterpartyDto | null>({
    source: this.cardData,
    computation: (card, previous) => (!this.visible() && previous ? previous.value : card),
  });

  protected readonly tags = valueOr(this.tagsResource, []);

  protected readonly typeOptions = computed(() => cardTypeOptions(this.t));

  /**
   * A new supplier is a wholesaler or a workshop — "customer" is not one of its answers. An existing
   * card is offered all three: that is where one filed under the wrong kind is put right.
   */
  protected readonly roleOptions = computed(() =>
    cardRoleOptions(this.t, this.isEditMode() ? CARD_ROLES : SUPPLIER_ROLES),
  );

  /**
   * Whether the role is asked. A supplier's card is read only by those who may see cost, so the role
   * is theirs to set — the server refuses anyone else (`CounterpartyErrors.RoleIsSupervised`), and a
   * seller's form simply sends back the role it loaded. A new customer is not asked either: the door
   * it was opened from has already answered.
   */
  protected readonly asksRole = computed(
    () => this.session.canSeeProductCost() && (this.isEditMode() || this.kind() === 'supplier'),
  );

  /** "Which kind of supplier" on a new one; "what is this card" on one being corrected. */
  protected readonly roleLabel = computed(() =>
    this.t(this.isEditMode() ? 'counterparty.roleLabel' : 'supplier.roleLabel'),
  );

  /**
   * Seeded from the card every time the dialog opens, and again when the fetch lands under it.
   * `ResetOnDialogClose` (inside `SIGNAL_FORM`) clears `touched` so a reopen shows no red boxes.
   *
   * `visible()` is in the **source**, not merely read inside the computation: in create mode the
   * card stays `null` for the whole life of the dialog, so a source of the card alone would never
   * change and the next "New customer" would still hold the values of the one just saved.
   *
   * A new supplier starts as a wholesaler and a company, a new customer as a person: the common
   * case of each, and one tap to change.
   */
  private readonly draft = linkedSignal<
    { customer: CounterpartyDto | null; open: boolean; kind: CardKind },
    CounterpartyFormModel
  >({
    source: () => ({ customer: this.editing(), open: this.visible(), kind: this.kind() }),
    computation: ({ customer, open, kind }, previous) => {
      if (!open && previous) return previous.value;

      const supplier = kind === 'supplier';

      return {
        fullName: customer?.fullName ?? '',
        type: customer?.type ?? (supplier ? 'Corporate' : 'Individual'),
        role: customer?.role ?? (supplier ? 'Wholesaler' : 'Customer'),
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

  /**
   * Edit mode with no card under it — still being read, or the read failed. Nothing may be typed or
   * saved then: the form is seeded blank, and a save from it would send every contact field as null
   * and an empty tag list, which the server takes as "erase all of it".
   */
  protected readonly withoutCard = computed(() => this.isEditMode() && this.editing() === null);

  protected readonly counterpartyForm = form(
    this.draft,
    (path) => {
      // Mirrors CounterpartyCardRules on the backend, lengths included: a 300-character name reaching a
      // nvarchar(200) column is a 500 the counter cannot act on instead of a field error it can.
      requiredWhenTouched(path.fullName);
      maxLength(path.fullName, 200);
      maxLength(path.phoneNumber, 30);
      maxLength(path.email, 256);
      // A person's number only. A company's card hides this box, and a rule on a box nobody can see
      // refuses the save with nothing on screen to say why.
      pattern(path.nationalId, NATIONAL_ID, {
        when: ({ value, valueOf }) =>
          valueOf(path.type) === 'Individual' && value().trim().length > 0,
        message: () => this.t('counterpartyForm.nationalIdFormat'),
      });
      maxLength(path.taxNumber, 20);
      maxLength(path.taxOffice, 100);
      maxLength(path.address, 500);
      maxLength(path.city, 100);
      maxLength(path.notes, 2000);

      // Edit mode seeds the model from a fetch. Left writable, anything typed in the gap is
      // overwritten the moment the card lands — and with no card at all, saved over it.
      disabled(path, { when: () => this.withoutCard() });
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const id = this.counterpartyId();

          // An emptied box clears the column rather than storing "". The phone number keeps whatever
          // shape it was typed in — the server canonicalises it, and doing it twice in two places is
          // how the two rules drift.
          //
          // Only the identity the type asks for is sent; the other is cleared. The box for it is not
          // on screen, so what it held could be neither seen nor corrected — yet the server checks
          // it, and a refusal of a hidden box has nowhere to be said. What is saved is what was shown.
          const corporate = draft.type === 'Corporate';
          const payload = {
            fullName: draft.fullName,
            type: draft.type,
            role: draft.role,
            phoneNumber: draft.phoneNumber || null,
            email: draft.email || null,
            nationalId: corporate ? null : draft.nationalId || null,
            taxNumber: corporate ? draft.taxNumber || null : null,
            taxOffice: corporate ? draft.taxOffice || null : null,
            address: draft.address || null,
            city: draft.city || null,
            notes: draft.notes || null,
            tagIds: draft.tagIds,
          };

          const failure = await submitToApi(field, (o) =>
            id !== null
              ? this.api.updateCounterparty(
                  id,
                  { id, ...payload } satisfies UpdateCounterpartyCommand,
                  o,
                )
              : this.api.createCounterparty(
                  {
                    ...payload,
                    // Only on create. Every later change goes through the consent switch on the
                    // card, so its timestamp records when consent was actually given rather than
                    // when someone last corrected an address.
                    marketingConsent: draft.marketingConsent,
                  } satisfies CreateCounterpartyCommand,
                  o,
                ),
          );

          if (failure) return failure;

          this.toast.success(this.t(id !== null ? this.wording().updated : this.wording().created));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
