import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { IdentificationService } from '@core/api/identification/identification.service';
import type {
  CounterpartyIdentityDto,
  PrivacyNoticeDto,
  RecordIdentityVerificationCommand,
} from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import type { IdentificationDemand } from '../identification';
import type { IdentityBoxes } from './identity-boxes';
import { IdentityDialog } from './identity-dialog';

const EMPTY_DETAILS = {
  birthDate: null,
  isForeignNational: false,
  nationality: null,
  birthPlace: null,
  documentType: null,
  documentNumber: null,
  occupation: null,
};

const PERSON: CounterpartyIdentityDto = {
  counterpartyId: 42,
  type: 'Individual',
  fullName: 'Ahmet Örnek',
  nationalId: null,
  taxNumber: null,
  taxOffice: null,
  address: null,
  city: null,
  phoneNumber: null,
  tradeRegistryNumber: null,
  activitySubject: null,
  details: EMPTY_DETAILS,
  representative: { fullName: null, nationalId: null, address: null, details: EMPTY_DETAILS },
};

const COMPANY: CounterpartyIdentityDto = { ...PERSON, type: 'Corporate', fullName: 'Örnek Ltd.' };

const NOTICE: PrivacyNoticeDto = { version: '2026-10-12', text: 'AYDINLATMA METNİ' };

const DEMAND: IdentificationDemand = {
  thresholdTry: 370_000,
  amountTry: 400_000,
  reason: 'Amount',
  linked: [],
};

type RecordCall = (command: RecordIdentityVerificationCommand) => Observable<number>;

@Component({
  imports: [IdentityDialog],
  template: `<app-identity-dialog
    [(visible)]="open"
    [counterpartyId]="42"
    [demand]="demand"
    (recorded)="recorded.set($event)"
  />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly demand = DEMAND;
  readonly recorded = signal<number | null>(null);
}

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  identityForm: FieldTree<IdentityBoxes>;
  onMethodChange(): void;
}

async function render({
  identity = PERSON,
  record = (() => of(77)) as RecordCall,
  identityFails = false,
}: { identity?: CounterpartyIdentityDto; record?: RecordCall; identityFails?: boolean } = {}) {
  const recordIdentityVerification = vi.fn<RecordCall>(record);

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting({
        'validation.required': '{{field}} required',
        'validation.turkishId': 'bad TCKN',
        'identification.banner': 'banner {{amount}} {{threshold}}',
      }),
      {
        provide: IdentificationService,
        useValue: {
          getCounterpartyIdentity: () =>
            identityFails ? throwError(() => new HttpErrorResponse({ status: 500 })) : of(identity),
          getPrivacyNotice: () => of(NOTICE),
          recordIdentityVerification,
        } as unknown as IdentificationService,
      },
    ],
  }).compileComponents();
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(HostComponent);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const dialog = fixture.debugElement.query(By.directive(IdentityDialog))
    .componentInstance as unknown as DialogSeams;

  return { dialog, host: fixture.componentInstance, recordIdentityVerification, settle };
}

const PHOTO = { data: '/9j/4AAQ', contentType: 'image/jpeg' };

/** A person typed in from their ID, complete. */
function typePerson(form: FieldTree<IdentityBoxes>) {
  form.nationalId().value.set('12345678950');
  form.details.birthDate().value.set(new Date(1980, 0, 5));
  form.details.documentType().value.set('NationalIdCard');
  form.details.documentNumber().value.set('A12B34567');
  form.address().value.set('Kapalıçarşı 1');
  form.details.occupation().value.set('Esnaf');
}

const missing = (field: FieldTree<unknown>) =>
  field()
    .errors()
    .map((e) => e.kind);

describe('IdentityDialog', () => {
  it('starts from the card it was opened for and takes the form in by hand by default', async () => {
    const { dialog } = await render();

    expect(dialog.identityForm.fullName().value()).toBe('Ahmet Örnek');
    expect(dialog.identityForm.method().value()).toBe('PrefilledFormSigned');
    expect(dialog.identityForm.originalDocumentSeen().value()).toBe(false);
    expect(dialog.identityForm.evidence().value()).toBeNull();
  });

  it('records what was typed — the date as a day, the evidence as base64 — and hands back the id', async () => {
    const { dialog, host, recordIdentityVerification, settle } = await render();

    typePerson(dialog.identityForm);
    dialog.identityForm.evidence().value.set(PHOTO);
    dialog.identityForm.originalDocumentSeen().value.set(true);
    await submit(dialog.identityForm);
    await settle();

    expect(recordIdentityVerification).toHaveBeenCalledOnce();
    expect(recordIdentityVerification.mock.calls[0][0]).toEqual({
      counterpartyId: 42,
      type: 'Individual',
      fullName: 'Ahmet Örnek',
      nationalId: '12345678950',
      taxNumber: null,
      taxOffice: null,
      address: 'Kapalıçarşı 1',
      city: null,
      phoneNumber: null,
      tradeRegistryNumber: null,
      activitySubject: null,
      details: {
        birthDate: '1980-01-05',
        isForeignNational: false,
        nationality: null,
        birthPlace: null,
        documentType: 'NationalIdCard',
        documentNumber: 'A12B34567',
        occupation: 'Esnaf',
      },
      representative: { fullName: null, nationalId: null, address: null, details: EMPTY_DETAILS },
      originalDocumentSeen: true,
      method: 'PrefilledFormSigned',
      evidence: '/9j/4AAQ',
      evidenceContentType: 'image/jpeg',
      disclosureVersion: '2026-10-12',
      // Not taken: the counter's option, and the record goes through without them.
      documentFront: null,
      documentFrontContentType: null,
      documentBack: null,
      documentBackContentType: null,
    });
    expect(host.recorded()).toBe(77);
    expect(host.open()).toBe(false);
  });

  it('sends the ID document photos when they were taken', async () => {
    const { dialog, recordIdentityVerification, settle } = await render();

    typePerson(dialog.identityForm);
    dialog.identityForm.evidence().value.set(PHOTO);
    dialog.identityForm.documentFront().value.set({ data: 'RlJPTlQ=', contentType: 'image/jpeg' });
    dialog.identityForm
      .documentBack()
      .value.set({ data: 'QkFDSw==', contentType: 'application/pdf' });
    dialog.identityForm.originalDocumentSeen().value.set(true);
    await submit(dialog.identityForm);
    await settle();

    const command = recordIdentityVerification.mock.calls[0][0];
    expect(command.documentFront).toBe('RlJPTlQ=');
    expect(command.documentFrontContentType).toBe('image/jpeg');
    expect(command.documentBack).toBe('QkFDSw==');
    expect(command.documentBackContentType).toBe('application/pdf');
    // Beside the evidence, not instead of it.
    expect(command.evidence).toBe('/9j/4AAQ');
  });

  it('records with the front alone, and does not drop the photos when the method changes', async () => {
    const { dialog, recordIdentityVerification, settle } = await render();

    dialog.identityForm.documentFront().value.set({ data: 'RlJPTlQ=', contentType: 'image/jpeg' });
    dialog.identityForm.method().value.set('HandwrittenForm');
    dialog.onMethodChange();
    dialog.identityForm.nationalId().value.set('12345678950');
    dialog.identityForm.evidence().value.set(PHOTO);
    dialog.identityForm.originalDocumentSeen().value.set(true);
    await submit(dialog.identityForm);
    await settle();

    const command = recordIdentityVerification.mock.calls[0][0];
    expect(command.documentFront).toBe('RlJPTlQ=');
    expect(command.documentBack).toBeNull();
  });

  it('shows the privacy notice open when the customer signs on the screen, and folded on the other ways', async () => {
    const { dialog, settle } = await render();

    // The notice's own panel — the one headed "identification.notice", not the optional ID photos'.
    const noticeToggle = () =>
      [...document.querySelectorAll('[role="dialog"] p-panel')]
        .find((panel) => panel.textContent?.includes('identification.notice'))
        ?.querySelector('[aria-expanded]')
        ?.getAttribute('aria-expanded');

    // A paper form is printed with the notice on it: the panel stays folded.
    expect(noticeToggle()).toBe('false');

    // On the screen the customer reads before they sign, so it is open under their eyes.
    dialog.identityForm.method().value.set('SignedOnScreen');
    dialog.onMethodChange();
    await settle();
    expect(noticeToggle()).toBe('true');

    dialog.identityForm.method().value.set('HandwrittenForm');
    dialog.onMethodChange();
    await settle();
    expect(noticeToggle()).toBe('false');
  });

  it('says in one line that every way is open and the ID photo is optional, and heads the optional ID photos', async () => {
    await render();

    const text = document.querySelector('[role="dialog"]')?.textContent ?? '';
    expect(text).toContain('identification.methodsHint');
    expect(text).toContain('identification.documentImages');
    // Each face is named over its buttons: two "from a file" buttons alone would not say which is which.
    expect(text).toContain('identification.documentFront.label');
    expect(text).toContain('identification.documentBack.label');
  });

  it('records nothing while the identity, the signature or the "I saw the original" box is missing', async () => {
    const { dialog, recordIdentityVerification } = await render();

    await submit(dialog.identityForm);

    expect(recordIdentityVerification).not.toHaveBeenCalled();
    expect(missing(dialog.identityForm.nationalId)).toEqual(['required']);
    expect(missing(dialog.identityForm.details.birthDate)).toEqual(['required']);
    expect(missing(dialog.identityForm.details.occupation)).toEqual(['required']);
    expect(missing(dialog.identityForm.evidence)).toEqual(['evidenceMissing']);
    expect(missing(dialog.identityForm.originalDocumentSeen)).toEqual(['originalNotSeen']);
  });

  it('refuses a TCKN whose check digits are wrong', async () => {
    const { dialog } = await render();

    dialog.identityForm.nationalId().value.set('12345678901');
    dialog.identityForm.nationalId().markAsTouched();

    expect(missing(dialog.identityForm.nationalId)).toEqual(['turkishId']);
  });

  it('asks a blank form for the name and the number and nothing else', async () => {
    const { dialog, recordIdentityVerification, settle } = await render();

    dialog.identityForm.method().value.set('HandwrittenForm');
    dialog.identityForm.nationalId().value.set('12345678950');
    dialog.identityForm.evidence().value.set(PHOTO);
    dialog.identityForm.originalDocumentSeen().value.set(true);
    await submit(dialog.identityForm);
    await settle();

    const command = recordIdentityVerification.mock.calls[0][0];
    expect(command.method).toBe('HandwrittenForm');
    expect(command.nationalId).toBe('12345678950');
    // The paper carries the rest: nothing else is typed, so nothing else is sent.
    expect(command.address).toBeNull();
    expect(command.details).toEqual(EMPTY_DETAILS);
  });

  it('lets a foreigner on a blank form go without a TCKN, and says that they are foreign', async () => {
    const { dialog, recordIdentityVerification, settle } = await render();

    dialog.identityForm.method().value.set('HandwrittenForm');
    dialog.identityForm.details.isForeignNational().value.set(true);
    dialog.identityForm.evidence().value.set(PHOTO);
    dialog.identityForm.originalDocumentSeen().value.set(true);
    await submit(dialog.identityForm);
    await settle();

    const command = recordIdentityVerification.mock.calls[0][0];
    expect(command.nationalId).toBeNull();
    expect(command.details.isForeignNational).toBe(true);
  });

  it('asks a foreigner for nationality and birth place instead of a TCKN', async () => {
    const { dialog, recordIdentityVerification } = await render();

    dialog.identityForm.details.isForeignNational().value.set(true);
    dialog.identityForm.details.documentType().value.set('Passport');
    await submit(dialog.identityForm);

    expect(recordIdentityVerification).not.toHaveBeenCalled();
    expect(missing(dialog.identityForm.nationalId)).toEqual([]);
    expect(missing(dialog.identityForm.details.nationality)).toEqual(['required']);
    expect(missing(dialog.identityForm.details.birthPlace)).toEqual(['required']);
  });

  it('refuses a residence permit for a Turkish citizen, as the server does', async () => {
    const { dialog } = await render();

    dialog.identityForm.details.documentType().value.set('ResidencePermit');

    expect(missing(dialog.identityForm.details.documentType)).toEqual(['documentNotAccepted']);
  });

  it('drops what was taken for the other method when the method changes', async () => {
    const { dialog } = await render();
    dialog.identityForm.evidence().value.set(PHOTO);

    dialog.onMethodChange();

    expect(dialog.identityForm.evidence().value()).toBeNull();
  });

  it('asks a company for its own boxes, and its representative as a person', async () => {
    const { dialog, recordIdentityVerification } = await render({ identity: COMPANY });

    await submit(dialog.identityForm);

    expect(recordIdentityVerification).not.toHaveBeenCalled();
    expect(missing(dialog.identityForm.taxNumber)).toEqual(['required']);
    expect(missing(dialog.identityForm.taxOffice)).toEqual(['required']);
    expect(missing(dialog.identityForm.tradeRegistryNumber)).toEqual(['required']);
    expect(missing(dialog.identityForm.representative.fullName)).toEqual(['required']);
    expect(missing(dialog.identityForm.representative.nationalId)).toEqual(['required']);
    // A person's own boxes are not asked of a company.
    expect(missing(dialog.identityForm.nationalId)).toEqual([]);
  });

  it('refuses a company’s tax number that is not a VKN, and takes a VKN or a sole proprietor’s TCKN', async () => {
    const { dialog } = await render({ identity: COMPANY });

    dialog.identityForm.taxNumber().value.set('1234567891');
    expect(missing(dialog.identityForm.taxNumber)).toEqual(['taxNumber']);

    dialog.identityForm.taxNumber().value.set('1234567890');
    expect(missing(dialog.identityForm.taxNumber)).toEqual([]);

    dialog.identityForm.taxNumber().value.set('12345678950');
    expect(missing(dialog.identityForm.taxNumber)).toEqual([]);
  });

  it('puts the server’s word on the box it is about', async () => {
    const refusal = new HttpErrorResponse({
      status: 400,
      error: {
        errors: {
          'details.birthDate': ['Doğum tarihi gerekli'],
          'representative.details.documentNumber': ['Belge no gerekli'],
        },
      },
    });
    const { dialog, settle } = await render({ record: () => throwError(() => refusal) });

    typePerson(dialog.identityForm);
    dialog.identityForm.evidence().value.set(PHOTO);
    dialog.identityForm.originalDocumentSeen().value.set(true);
    await submit(dialog.identityForm);
    await settle();

    expect(
      dialog.identityForm.details
        .birthDate()
        .errors()
        .map((e) => e.message),
    ).toEqual(['Doğum tarihi gerekli']);
    expect(
      dialog.identityForm.representative.details
        .documentNumber()
        .errors()
        .map((e) => e.message),
    ).toEqual(['Belge no gerekli']);
    expect(dialog.identityForm().errors()).toEqual([]);
  });

  it('says so, with a retry, when the card could not be read — never a blank form', async () => {
    const { dialog } = await render({ identityFails: true });

    expect(document.querySelector('app-load-error')).not.toBeNull();
    expect(dialog).toBeDefined();
  });
});
