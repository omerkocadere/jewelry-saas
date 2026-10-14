import { maxLength, validate, type SchemaPath } from '@angular/forms/signals';
import type {
  CounterpartyIdentityDto,
  IdentificationMethod,
  IdentityDetailsDto,
  IdentityDocumentType,
  PrivacyNoticeDto,
  RecordIdentityVerificationCommand,
} from '@core/api/models';
import { requiredWhen } from '@shared/forms';
import { formatDay, parseDay } from '@shared/utils/date-range';
import type { Evidence } from '../evidence-photo/evidence-photo';
import { isValidTurkishId } from '../turkish-id';

/** The documents a Turkish citizen may show, and a foreigner — Tedbirler Yön. md. 6/2. The server refuses any other pairing. */
export const CITIZEN_DOCUMENTS: IdentityDocumentType[] = [
  'NationalIdCard',
  'DriversLicence',
  'Passport',
];
export const FOREIGNER_DOCUMENTS: IdentityDocumentType[] = ['Passport', 'ResidencePermit'];

export const METHODS: IdentificationMethod[] = [
  'PrefilledFormSigned',
  'HandwrittenForm',
  'SignedOnScreen',
];

/** A person's details as the boxes hold them: text for every box, a `Date` for the date picker. */
export interface DetailsBoxes {
  birthDate: Date | null;
  isForeignNational: boolean;
  nationality: string;
  birthPlace: string;
  documentType: IdentityDocumentType | null;
  documentNumber: string;
  occupation: string;
}

/** One person's boxes — the customer's own, or a company representative's. */
export interface PersonBoxes {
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
export interface IdentityBoxes extends PersonBoxes {
  method: IdentificationMethod;
  taxNumber: string;
  taxOffice: string;
  city: string;
  phoneNumber: string;
  tradeRegistryNumber: string;
  activitySubject: string;
  representative: PersonBoxes;
  originalDocumentSeen: boolean;
  /** What was taken as the signature — a form's photograph, or the drawing. */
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

const detailsOf = (dto: IdentityDetailsDto): DetailsBoxes => ({
  birthDate: dto.birthDate ? parseDay(dto.birthDate) : null,
  isForeignNational: dto.isForeignNational,
  nationality: dto.nationality ?? '',
  birthPlace: dto.birthPlace ?? '',
  documentType: dto.documentType,
  documentNumber: dto.documentNumber ?? '',
  occupation: dto.occupation ?? '',
});

const orNull = (text: string) => text.trim() || null;

const detailsDto = (boxes: DetailsBoxes): IdentityDetailsDto => ({
  birthDate: formatDay(boxes.birthDate) ?? null,
  isForeignNational: boxes.isForeignNational,
  nationality: orNull(boxes.nationality),
  birthPlace: orNull(boxes.birthPlace),
  documentType: boxes.documentType,
  documentNumber: orNull(boxes.documentNumber),
  occupation: orNull(boxes.occupation),
});

/** The boxes as the dialog opens them: the card's, with nothing taken yet. */
export const seed = (identity: CounterpartyIdentityDto | null): IdentityBoxes => ({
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

/** One person's boxes in the form's schema — the form's own root for the customer, `representative` for a company's. */
interface PersonPaths {
  fullName: SchemaPath<string>;
  nationalId: SchemaPath<string>;
  address: SchemaPath<string>;
  details: {
    birthDate: SchemaPath<Date | null>;
    nationality: SchemaPath<string>;
    birthPlace: SchemaPath<string>;
    documentType: SchemaPath<IdentityDocumentType | null>;
    documentNumber: SchemaPath<string>;
    occupation: SchemaPath<string>;
  };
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
export function personRules(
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

  const d = p.details;
  requiredWhen(d.birthDate, scope.typedPerson, 'required');
  requiredWhen(d.nationality, () => scope.typedPerson() && scope.foreign(), 'required');
  maxLength(d.nationality, 100);
  requiredWhen(d.birthPlace, () => scope.typedPerson() && scope.foreign(), 'required');
  maxLength(d.birthPlace, 100);
  requiredWhen(d.documentType, scope.typedPerson, 'required');
  // A Turkish citizen cannot show a residence permit, nor a foreigner an ID card: refused here as the server refuses it.
  validate(d.documentType, ({ value }) => {
    const shown = value();
    const accepted = scope.foreign() ? FOREIGNER_DOCUMENTS : CITIZEN_DOCUMENTS;
    return scope.typedPerson() && shown !== null && !accepted.includes(shown)
      ? { kind: 'documentNotAccepted' }
      : undefined;
  });
  requiredWhen(d.documentNumber, scope.typedPerson, 'required');
  maxLength(d.documentNumber, 50);
  requiredWhen(d.occupation, scope.typedPerson, 'required');
  maxLength(d.occupation, 200);
}

/**
 * What is sent: only the boxes the method asked for. A blank form carries the name and the number — and whether the person
 * is a foreigner, which decides if a number is owed — and the rest stays on the paper in the photograph.
 */
export function commandOf(
  d: IdentityBoxes,
  identity: CounterpartyIdentityDto,
  notice: PrivacyNoticeDto,
  evidence: Evidence,
): RecordIdentityVerificationCommand {
  const corporate = identity.type === 'Corporate';
  const blank = d.method === 'HandwrittenForm';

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
