import { DOCUMENT } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  type Signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, validate, type SchemaPath } from '@angular/forms/signals';
import { IdentificationService } from '@core/api/identification/identification.service';
import type {
  CounterpartyIdentityDto,
  IdentificationMethod,
  IdentityDetailsDto,
  IdentityDocumentType,
  PrivacyNoticeDto,
  RecordIdentityVerificationCommand,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { requiredWhen, SIGNAL_FORM, submitForBody } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { AppDialog, LoadError } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Checkbox } from 'primeng/checkbox';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Panel } from 'primeng/panel';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { ToggleSwitch } from 'primeng/toggleswitch';
import type { IdentificationDemand } from '../identification';
import { type Evidence, EvidencePhoto } from '../evidence-photo/evidence-photo';
import { SignaturePad } from '../signature-pad/signature-pad';
import { isValidTaxNumber, isValidTurkishId } from '../turkish-id';
import { printIdentityForm } from './identity-form-print';

/** The documents a Turkish citizen may show, and a foreigner — Tedbirler Yön. md. 6/2. The server refuses any other pairing. */
const CITIZEN_DOCUMENTS: IdentityDocumentType[] = ['NationalIdCard', 'DriversLicence', 'Passport'];
const FOREIGNER_DOCUMENTS: IdentityDocumentType[] = ['Passport', 'ResidencePermit'];

const METHODS: IdentificationMethod[] = [
  'PrefilledFormSigned',
  'HandwrittenForm',
  'SignedOnScreen',
];

/** A person's details as the boxes hold them: text for every box, a `Date` for the date picker. */
interface DetailsBoxes {
  birthDate: Date | null;
  isForeignNational: boolean;
  nationality: string;
  birthPlace: string;
  documentType: IdentityDocumentType | null;
  documentNumber: string;
  occupation: string;
}

interface RepresentativeBoxes {
  fullName: string;
  nationalId: string;
  address: string;
  details: DetailsBoxes;
}

/**
 * What the form writes. **The names are the command's**, key for key: the server names a refused box by its path
 * (`details.birthDate`, `representative.details.documentNumber`) and `submitForBody` lands the message on the field of
 * that name — a box called anything else would send its error to the form's root.
 */
export interface IdentityBoxes {
  method: IdentificationMethod;
  fullName: string;
  nationalId: string;
  taxNumber: string;
  taxOffice: string;
  address: string;
  city: string;
  phoneNumber: string;
  tradeRegistryNumber: string;
  activitySubject: string;
  details: DetailsBoxes;
  representative: RepresentativeBoxes;
  originalDocumentSeen: boolean;
  evidence: Evidence | null;
  /** Photos of the ID document's two faces: the counter's option, never required. */
  documentFront: Evidence | null;
  documentBack: Evidence | null;
}

const EMPTY_DETAILS: DetailsBoxes = {
  birthDate: null,
  isForeignNational: false,
  nationality: '',
  birthPlace: '',
  documentType: null,
  documentNumber: '',
  occupation: '',
};

const pad = (n: number) => String(n).padStart(2, '0');

/** A calendar day as the API writes it. Local parts, never `toISOString()`: that is UTC, a day behind east of Greenwich. */
const toIsoDate = (date: Date | null): string | null =>
  date ? `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}` : null;

const fromIsoDate = (iso: string | null): Date | null =>
  iso
    ? new Date(Number(iso.slice(0, 4)), Number(iso.slice(5, 7)) - 1, Number(iso.slice(8, 10)))
    : null;

const detailsOf = (dto: IdentityDetailsDto): DetailsBoxes => ({
  birthDate: fromIsoDate(dto.birthDate),
  isForeignNational: dto.isForeignNational,
  nationality: dto.nationality ?? '',
  birthPlace: dto.birthPlace ?? '',
  documentType: dto.documentType,
  documentNumber: dto.documentNumber ?? '',
  occupation: dto.occupation ?? '',
});

const detailsDto = (boxes: DetailsBoxes): IdentityDetailsDto => ({
  birthDate: toIsoDate(boxes.birthDate),
  isForeignNational: boxes.isForeignNational,
  nationality: boxes.nationality.trim() || null,
  birthPlace: boxes.birthPlace.trim() || null,
  documentType: boxes.documentType,
  documentNumber: boxes.documentNumber.trim() || null,
  occupation: boxes.occupation.trim() || null,
});

const seed = (identity: CounterpartyIdentityDto | null): IdentityBoxes => ({
  method: 'PrefilledFormSigned',
  fullName: identity?.fullName ?? '',
  nationalId: identity?.nationalId ?? '',
  taxNumber: identity?.taxNumber ?? '',
  taxOffice: identity?.taxOffice ?? '',
  address: identity?.address ?? '',
  city: identity?.city ?? '',
  phoneNumber: identity?.phoneNumber ?? '',
  tradeRegistryNumber: identity?.tradeRegistryNumber ?? '',
  activitySubject: identity?.activitySubject ?? '',
  details: identity ? detailsOf(identity.details) : EMPTY_DETAILS,
  representative: {
    fullName: identity?.representative.fullName ?? '',
    nationalId: identity?.representative.nationalId ?? '',
    address: identity?.representative.address ?? '',
    details: identity ? detailsOf(identity.representative.details) : EMPTY_DETAILS,
  },
  originalDocumentSeen: false,
  evidence: null,
  documentFront: null,
  documentBack: null,
});

/** One person's boxes in the form tree — the customer's own, or a company representative's. */
interface PersonPaths {
  fullName: SchemaPath<string>;
  nationalId: SchemaPath<string>;
  address: SchemaPath<string>;
  birthDate: SchemaPath<Date | null>;
  nationality: SchemaPath<string>;
  birthPlace: SchemaPath<string>;
  documentType: SchemaPath<IdentityDocumentType | null>;
  documentNumber: SchemaPath<string>;
  occupation: SchemaPath<string>;
}

/**
 * Which of a person's boxes are asked now — the server's `IdentityRequirements`, mirrored so a missing box is read under it
 * rather than after a round trip.
 *
 * @param scope.name         the name: every method, for the customer; a representative's only when the form is typed
 * @param scope.person       the TCKN (a Turkish citizen's) — a company has a VKN instead, asked beside the company's own boxes
 * @param scope.typedPerson  birth, document, occupation: only when the seller types the form in
 * @param scope.address      the address: a person's and a company's alike, on a typed form
 * @param scope.foreign      a foreigner has no TCKN, and gives a nationality and a birth place instead
 */
function personRules(
  p: PersonPaths,
  scope: {
    name: () => boolean;
    person: () => boolean;
    typedPerson: () => boolean;
    address: () => boolean;
    foreign: () => boolean;
  },
): void {
  requiredWhen(p.fullName, scope.name, 'required');
  maxLength(p.fullName, 200);

  requiredWhen(p.nationalId, () => scope.person() && !scope.foreign(), 'required');
  // Published to the box as its `maxlength` — a TCKN is eleven digits, and the box stops there.
  maxLength(p.nationalId, 11);
  validate(p.nationalId, ({ value }) => {
    const typed = value().trim();
    return scope.person() && !scope.foreign() && typed !== '' && !isValidTurkishId(typed)
      ? { kind: 'turkishId' }
      : undefined;
  });

  requiredWhen(p.address, scope.address, 'required');
  maxLength(p.address, 500);

  requiredWhen(p.birthDate, scope.typedPerson, 'required');
  requiredWhen(p.nationality, () => scope.typedPerson() && scope.foreign(), 'required');
  maxLength(p.nationality, 100);
  requiredWhen(p.birthPlace, () => scope.typedPerson() && scope.foreign(), 'required');
  maxLength(p.birthPlace, 100);
  requiredWhen(p.documentType, scope.typedPerson, 'required');
  // A Turkish citizen cannot show a residence permit, nor a foreigner an ID card: refused here as the server refuses it.
  validate(p.documentType, ({ value }) => {
    const shown = value();
    const accepted = scope.foreign() ? FOREIGNER_DOCUMENTS : CITIZEN_DOCUMENTS;
    return scope.typedPerson() && shown !== null && !accepted.includes(shown)
      ? { kind: 'documentNotAccepted' }
      : undefined;
  });
  requiredWhen(p.documentNumber, scope.typedPerson, 'required');
  maxLength(p.documentNumber, 50);
  requiredWhen(p.occupation, scope.typedPerson, 'required');
  maxLength(p.occupation, 200);
}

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
    DatePicker,
    EvidencePhoto,
    FloatLabel,
    InputText,
    LoadError,
    Panel,
    Select,
    SelectButton,
    SettlementPipe,
    SignaturePad,
    ToggleSwitch,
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

  protected readonly identity: Signal<CounterpartyIdentityDto | null> = computed(() =>
    this.identityResource.hasValue() ? this.identityResource.value() : null,
  );

  protected readonly notice: Signal<PrivacyNoticeDto | null> = computed(() =>
    this.noticeResource.hasValue() ? this.noticeResource.value() : null,
  );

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

  /** What was taken as the signature — a form's photograph, or the drawing. */
  protected readonly evidence = computed(() => this.draft().evidence);
  protected readonly handwritten = computed(() => this.method() === 'HandwrittenForm');

  /** Whether the seller types the whole form in — everything but a blank form the customer fills by hand. */
  protected readonly typed = computed(() => !this.handwritten());

  protected readonly foreign = computed(() => this.draft().details.isForeignNational);
  protected readonly representativeForeign = computed(
    () => this.draft().representative.details.isForeignNational,
  );

  protected readonly methodOptions = computed(() =>
    METHODS.map((value) => ({ value, label: this.t(`identification.method.${value}`) })),
  );

  protected documentOptions(foreign: boolean) {
    return (foreign ? FOREIGNER_DOCUMENTS : CITIZEN_DOCUMENTS).map((value) => ({
      value,
      label: this.t(`identification.document.${value}`),
    }));
  }

  protected readonly citizenDocuments = computed(() => this.documentOptions(false));
  protected readonly foreignerDocuments = computed(() => this.documentOptions(true));

  /** A birth date is never in the future. */
  protected readonly today = new Date();

  protected readonly identityForm = form(
    this.draft,
    (path) => {
      // The customer. The name is asked of every method, a person's TCKN with it; the rest only when the seller types the
      // form in. A company has a VKN where a person has a TCKN, and boxes of its own.
      const corporate = (): boolean => this.isCorporate();
      personRules(
        {
          fullName: path.fullName,
          nationalId: path.nationalId,
          address: path.address,
          birthDate: path.details.birthDate,
          nationality: path.details.nationality,
          birthPlace: path.details.birthPlace,
          documentType: path.details.documentType,
          documentNumber: path.details.documentNumber,
          occupation: path.details.occupation,
        },
        {
          name: () => true,
          person: () => !corporate(),
          typedPerson: () => !corporate() && this.typed(),
          address: () => this.typed(),
          foreign: () => this.foreign(),
        },
      );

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
      personRules(
        {
          fullName: path.representative.fullName,
          nationalId: path.representative.nationalId,
          address: path.representative.address,
          birthDate: path.representative.details.birthDate,
          nationality: path.representative.details.nationality,
          birthPlace: path.representative.details.birthPlace,
          documentType: path.representative.details.documentType,
          documentNumber: path.representative.details.documentNumber,
          occupation: path.representative.details.occupation,
        },
        {
          name: representative,
          person: representative,
          typedPerson: representative,
          address: representative,
          foreign: () => this.representativeForeign(),
        },
      );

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

          const command = this.commandOf(draft, identity, notice, draft.evidence);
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

  /**
   * What is sent: only the boxes the method asked for. A blank form carries the name and the number — and whether the person
   * is a foreigner, which decides if a number is owed — and the rest stays on the paper in the photograph.
   */
  private commandOf(
    d: IdentityBoxes,
    identity: CounterpartyIdentityDto,
    notice: PrivacyNoticeDto,
    evidence: Evidence,
  ): RecordIdentityVerificationCommand {
    const corporate = identity.type === 'Corporate';
    const blank = d.method === 'HandwrittenForm';
    const orNull = (text: string) => text.trim() || null;

    const nobody = detailsDto({ ...EMPTY_DETAILS, isForeignNational: d.details.isForeignNational });
    const noRepresentative = {
      fullName: null,
      nationalId: null,
      address: null,
      details: detailsDto(EMPTY_DETAILS),
    };

    return {
      counterpartyId: identity.counterpartyId,
      type: identity.type,
      fullName: d.fullName.trim(),
      nationalId: corporate || d.details.isForeignNational ? null : orNull(d.nationalId),
      taxNumber: corporate ? orNull(d.taxNumber) : null,
      taxOffice: corporate && !blank ? orNull(d.taxOffice) : null,
      address: blank ? null : orNull(d.address),
      city: blank ? null : orNull(d.city),
      phoneNumber: blank ? null : orNull(d.phoneNumber),
      tradeRegistryNumber: corporate && !blank ? orNull(d.tradeRegistryNumber) : null,
      activitySubject: corporate && !blank ? orNull(d.activitySubject) : null,
      details: blank ? nobody : detailsDto(d.details),
      representative:
        corporate && !blank
          ? {
              fullName: orNull(d.representative.fullName),
              nationalId: d.representative.details.isForeignNational
                ? null
                : orNull(d.representative.nationalId),
              address: orNull(d.representative.address),
              details: detailsDto(d.representative.details),
            }
          : noRepresentative,
      originalDocumentSeen: d.originalDocumentSeen,
      method: d.method,
      evidence: evidence.data,
      evidenceContentType: evidence.contentType,
      disclosureVersion: notice.version,
      documentFront: d.documentFront?.data ?? null,
      documentFrontContentType: d.documentFront?.contentType ?? null,
      documentBack: d.documentBack?.data ?? null,
      documentBackContentType: d.documentBack?.contentType ?? null,
    };
  }

  // ── The evidence, which is not a form field ─────────────────────────────

  /** A photo is not a drawn signature: changing the method drops what was taken for the other. */
  protected onMethodChange(): void {
    this.draft.update((d) => ({ ...d, evidence: null }));
  }

  protected setEvidence(evidence: Evidence | null): void {
    this.draft.update((d) => ({ ...d, evidence }));
  }

  protected readonly documentFront = computed(() => this.draft().documentFront);
  protected readonly documentBack = computed(() => this.draft().documentBack);

  protected setDocumentFront(documentFront: Evidence | null): void {
    this.draft.update((d) => ({ ...d, documentFront }));
  }

  protected setDocumentBack(documentBack: Evidence | null): void {
    this.draft.update((d) => ({ ...d, documentBack }));
  }

  /**
   * Whether the optional ID photos are shown open: once one is taken, and when the server refused one — a refusal landing
   * on a folded panel would be a send that fails with nothing to read.
   */
  protected readonly documentsOpen = computed(
    () =>
      this.documentFront() !== null ||
      this.documentBack() !== null ||
      this.identityForm.documentFront().errors().length > 0 ||
      this.identityForm.documentBack().errors().length > 0,
  );

  /** The pad hands over a data URL; the server takes the base64 of it, and says what it is. */
  protected setSignature(dataUrl: string | null): void {
    this.setEvidence(
      dataUrl ? { data: dataUrl.split(',')[1] ?? '', contentType: 'image/png' } : null,
    );
  }

  // ── The paper form ──────────────────────────────────────────────────────

  /** Prints the form — with what has been typed, or empty for the customer to fill in by hand. */
  protected printForm(blank: boolean): void {
    const notice = this.notice();
    if (!notice) return;

    printIdentityForm(
      this.document,
      this.printRows(blank),
      notice.text,
      this.t('identification.title'),
    );
  }

  private printRows(blank: boolean): [string, string][] {
    const d = this.draft();
    const value = (text: string) => (blank ? '' : text);
    const label = (key: string) => this.t(`identification.field.${key}`);
    const date = (box: Date | null) => (blank || !box ? '' : box.toLocaleDateString('tr-TR'));
    const documentLabel = (type: IdentityDocumentType | null) =>
      blank || !type ? '' : this.t(`identification.document.${type}`);

    const personRows = (
      p: { fullName: string; nationalId: string; address: string; details: DetailsBoxes },
      prefix = '',
    ): [string, string][] => [
      [prefix + label('fullName'), value(p.fullName)],
      ...(p.details.isForeignNational
        ? ([
            [prefix + label('nationality'), value(p.details.nationality)],
            [prefix + label('birthPlace'), value(p.details.birthPlace)],
          ] as [string, string][])
        : ([[prefix + label('nationalId'), value(p.nationalId)]] as [string, string][])),
      [prefix + label('birthDate'), date(p.details.birthDate)],
      [prefix + label('documentType'), documentLabel(p.details.documentType)],
      [prefix + label('documentNumber'), value(p.details.documentNumber)],
      [prefix + label('address'), value(p.address)],
      [prefix + label('occupation'), value(p.details.occupation)],
    ];

    if (!this.isCorporate()) {
      return [...personRows(d), [label('phone'), value(d.phoneNumber)]];
    }

    return [
      [label('companyName'), value(d.fullName)],
      [label('taxNumber'), value(d.taxNumber)],
      [label('taxOffice'), value(d.taxOffice)],
      [label('tradeRegistryNumber'), value(d.tradeRegistryNumber)],
      [label('activitySubject'), value(d.activitySubject)],
      [label('address'), value(d.address)],
      [label('phone'), value(d.phoneNumber)],
      ...personRows(d.representative, `${this.t('identification.representative')}: `),
    ];
  }
}
