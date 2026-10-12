import type {
  FreezeListMatchKind,
  FreezeListMatchStatus,
  FreezeListSection,
} from '@core/api/models';

/** i18n keys for the enums the review screens print. One table, so the list and the detail cannot disagree. */
export const SECTION_LABEL: Record<FreezeListSection, string> = {
  UnSecurityCouncil: 'compliance.section.UnSecurityCouncil',
  ForeignRequest: 'compliance.section.ForeignRequest',
  Domestic: 'compliance.section.Domestic',
  WeaponsOfMassDestruction: 'compliance.section.WeaponsOfMassDestruction',
};

export const KIND_LABEL: Record<FreezeListMatchKind, string> = {
  Number: 'compliance.kind.Number',
  Name: 'compliance.kind.Name',
};

export const STATUS_LABEL: Record<FreezeListMatchStatus, string> = {
  Pending: 'compliance.status.Pending',
  FalsePositive: 'compliance.status.FalsePositive',
  Confirmed: 'compliance.status.Confirmed',
  Superseded: 'compliance.status.Superseded',
};

export const STATUS_SEVERITY: Record<FreezeListMatchStatus, 'warn' | 'secondary' | 'danger'> = {
  Pending: 'warn',
  FalsePositive: 'secondary',
  Confirmed: 'danger',
  Superseded: 'secondary',
};
