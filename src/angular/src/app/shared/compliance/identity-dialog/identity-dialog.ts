import { DOCUMENT } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, validate } from '@angular/forms/signals';
import { IdentificationService } from '@core/api/identification/identification.service';
import type { CounterpartyIdentityDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhen, SIGNAL_FORM, submitForBody } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { AppDialog, LoadError } from '@shared/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { ButtonDirective } from 'primeng/button';
import { Checkbox } from 'primeng/checkbox';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Panel } from 'primeng/panel';
import { SelectButton } from 'primeng/selectbutton';
import { EvidencePhoto } from '../evidence-photo/evidence-photo';
import type { IdentificationDemand } from '../identification';
import { SignaturePad } from '../signature-pad/signature-pad';
import { isValidTaxNumber } from '../turkish-id';
import { commandOf, METHODS, personRules, seed, type IdentityBoxes } from './identity-boxes';
import { identityFormRows, printIdentityForm } from './identity-form-print';
import { IdentityPersonFields } from './identity-person-fields';

/**
 * Takes a customer's identity at the counter (kimlik tespiti, Tedbirler Yön. md. 5/2, 6): the fields, the notice the customer
 * is shown, and the signature — then records it and hands back the verification's id, which the sale or the collection
 * names when it is sent again.
 *
 * <p><b>Three ways to take the signature</b>, one per transaction (the owner's decision, 12.10.2026): the customer signs on
 * the screen; or the seller types the fields, prints the form with them and the customer signs it on paper; or the customer
 * fills a blank form by hand and signs it, and only the name and the TCKN/VKN are typed — the freeze-list check needs them
 * and cannot read handwriting. A paper form is photographed and the photo kept.</p>
 *
 * <p>Opened by a refusal (<c>Identification.Required</c>), never on its own: the server decides when a transaction needs
 * it, and this is what the counter does about it. <c>demand</c> is only what the banner reads.</p>
 */
@Component({
  selector: 'app-identity-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    Checkbox,
    EvidencePhoto,
    FloatLabel,
    IdentityPersonFields,
    InputText,
    LoadError,
    Panel,
    SelectButton,
    SettlementPipe,
    SignaturePad,
    SIGNAL_FORM,
  ],
  templateUrl: './identity-dialog.html',
})
export class IdentityDialog {
  private readonly api = inject(IdentificationService);
  private readonly document = inject(DOCUMENT);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly counterpartyId = input.required<number>();

  /** What the server asked for — the banner says it. The dialog decides nothing from it. */
  readonly demand = input.required<IdentificationDemand>();

  /** The verification's id, once recorded. The caller resends its command with it. */
  readonly recorded = output<number>();

  // ── What the dialog starts from ─────────────────────────────────────────

  /** Toast suppressed: a failed read is said in the dialog, with its retry, in place of a form that could not be trusted. */
  private readonly identityResource = rxResource({
    params: () => (this.visible() ? this.counterpartyId() : undefined),
    stream: ({ params }) => this.api.getCounterpartyIdentity(params, suppressErrors()),
  });

  private readonly noticeResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.api.getPrivacyNotice(suppressErrors()),
  });

  protected readonly identity = valueOr(this.identityResource, null);
  protected readonly notice = valueOr(this.noticeResource, null);

  protected readonly loadFailed = computed(
    () => this.identityResource.status() === 'error' || this.noticeResource.status() === 'error',
  );

  protected readonly ready = computed(() => this.identity() !== null && this.notice() !== null);

  protected retry(): void {
    this.identityResource.reload();
    this.noticeResource.reload();
  }

  protected readonly isCorporate = computed(() => this.identity()?.type === 'Corporate');

  /**
   * Seeded from the card each time the dialog opens, and again when the read lands under it. `ResetOnDialogClose` (inside
   * `SIGNAL_FORM`) clears `touched`, so a reopen shows no red boxes. Held steady while it animates out, so the form does
   * not empty in front of the user.
   */
  private readonly draft = linkedSignal<
    { identity: CounterpartyIdentityDto | null; open: boolean },
    IdentityBoxes
  >({
    source: () => ({ identity: this.identity(), open: this.visible() }),
    computation: ({ identity, open }, previous) =>
      !open && previous ? previous.value : seed(identity),
  });

  // ── What is asked, from the method and the card ─────────────────────────

  protected readonly method = computed(() => this.draft().method);

  protected readonly handwritten = computed(() => this.method() === 'HandwrittenForm');

  /** Whether the seller types the whole form in — everything but a blank form the customer fills by hand. */
  protected readonly typed = computed(() => !this.handwritten());

  protected readonly methodOptions = computed(() =>
    labelledOptions(this.t, METHODS, 'identification.method'),
  );

  protected readonly identityForm = form(
    this.draft,
    (path) => {
      // The customer. The name is asked of every method, a person's TCKN with it; the rest only when the seller types the
      // form in. A company has a VKN where a person has a TCKN, and boxes of its own.
      const corporate = (): boolean => this.isCorporate();
      personRules(path, {
        name: () => true,
        person: () => !corporate(),
        typedPerson: () => !corporate() && this.typed(),
        address: () => this.typed(),
        foreign: () => this.draft().details.isForeignNational,
      });

      requiredWhen(path.taxNumber, corporate, 'required');
      maxLength(path.taxNumber, 20);
      // A VKN, or the TCKN a sole proprietor is taxed under — the server's rule. A mistyped one would slip past the
      // freeze-list check, which matches by number.
      validate(path.taxNumber, ({ value }) => {
        const typed = value().trim();
        return corporate() && typed !== '' && !isValidTaxNumber(typed)
          ? { kind: 'taxNumber' }
          : undefined;
      });
      requiredWhen(path.taxOffice, () => corporate() && this.typed(), 'required');
      maxLength(path.taxOffice, 100);
      requiredWhen(path.tradeRegistryNumber, () => corporate() && this.typed(), 'required');
      maxLength(path.tradeRegistryNumber, 50);
      requiredWhen(path.activitySubject, () => corporate() && this.typed(), 'required');
      maxLength(path.activitySubject, 200);
      requiredWhen(path.phoneNumber, () => corporate() && this.typed(), 'required');
      maxLength(path.phoneNumber, 30);
      maxLength(path.city, 100);

      // A company's representative is asked as a person, on a typed form.
      const representative = (): boolean => corporate() && this.typed();
      personRules(path.representative, {
        name: representative,
        person: representative,
        typedPerson: representative,
        address: representative,
        foreign: () => this.draft().representative.details.isForeignNational,
      });

      validate(path.originalDocumentSeen, ({ value }) =>
        value() ? undefined : { kind: 'originalNotSeen' },
      );
      validate(path.evidence, ({ value }) => (value() ? undefined : { kind: 'evidenceMissing' }));
    },
    {
      submission: {
        action: async (field) => {
          const identity = this.identity();
          const notice = this.notice();
          const draft = this.draft();
          if (!identity || !notice || !draft.evidence) return undefined;

          const command = commandOf(draft, identity, notice, draft.evidence);
          const sent = await submitForBody(field, (o) =>
            this.api.recordIdentityVerification(command, o),
          );
          if (sent.failure) return sent.failure;

          this.recorded.emit(sent.body);
          this.visible.set(false);
          return undefined;
        },
      },
    },
  );

  /** A photo is not a drawn signature: changing the method drops what was taken for the other. */
  protected onMethodChange(): void {
    this.identityForm.evidence().value.set(null);
  }

  /**
   * Whether the optional ID photos are shown open: once one is taken, and when the server refused one — a refusal landing
   * on a folded panel would be a send that fails with nothing to read.
   */
  protected readonly documentsOpen = computed(() =>
    [this.identityForm.documentFront(), this.identityForm.documentBack()].some(
      (photo) => photo.value() !== null || photo.errors().length > 0,
    ),
  );

  // ── The paper form ──────────────────────────────────────────────────────

  /** Prints the form — with what has been typed, or empty for the customer to fill in by hand. */
  protected printForm(blank: boolean): void {
    const notice = this.notice();
    if (!notice) return;

    printIdentityForm(
      this.document,
      identityFormRows(this.draft(), this.isCorporate(), blank, this.t),
      notice.text,
      this.t('identification.title'),
    );
  }
}
