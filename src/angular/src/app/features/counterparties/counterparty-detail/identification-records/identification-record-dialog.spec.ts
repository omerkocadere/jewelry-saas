import { Component, signal, type DebugElement } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { IdentificationService } from '@core/api/identification/identification.service';
import type { VerificationDto, VerificationFile } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { FileDownloadHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { IdentificationRecordDialog } from './identification-record-dialog';

const NO_DETAILS = {
  birthDate: null,
  isForeignNational: false,
  nationality: null,
  birthPlace: null,
  documentType: null,
  documentNumber: null,
  occupation: null,
} as const;

/** A person identified with a filled form: every field the dialog can show, so a test names what it leaves out. */
const record = (over: Partial<VerificationDto> = {}): VerificationDto => ({
  id: 5,
  verifiedAt: '2026-10-12T09:30:00Z',
  verifiedByFullName: 'Ayşe Satıcı',
  method: 'PrefilledFormSigned',
  disclosureVersion: '2026-10-12',
  saleDocumentId: 31,
  saleDocumentNo: 'F-2026-000031',
  currentAccountEntryId: null,
  evidenceContentType: 'image/jpeg',
  documentFrontContentType: null,
  documentBackContentType: null,
  identity: {
    counterpartyId: 42,
    type: 'Individual',
    fullName: 'Ahmet Örnek',
    nationalId: '12345678950',
    taxNumber: null,
    taxOffice: null,
    address: 'Kapalıçarşı 1',
    city: 'İstanbul',
    phoneNumber: '+905551112233',
    tradeRegistryNumber: null,
    activitySubject: null,
    details: {
      ...NO_DETAILS,
      birthDate: '1980-02-03',
      nationality: 'Türkiye',
      birthPlace: 'Bursa',
      documentType: 'NationalIdCard',
      documentNumber: 'A12B34567',
      occupation: 'Esnaf',
    },
    representative: { fullName: null, nationalId: null, address: null, details: NO_DETAILS },
    lastVerifiedAt: '2026-10-12T09:30:00Z',
  },
  ...over,
});

/** A blank form: only the name and the number were typed that day, and the snapshot says no more. */
const handwritten = (): VerificationDto => {
  const full = record();
  return record({
    method: 'HandwrittenForm',
    identity: {
      ...full.identity,
      address: null,
      city: null,
      phoneNumber: null,
      details: NO_DETAILS,
    },
  });
};

@Component({
  imports: [IdentificationRecordDialog],
  template: `<app-identification-record-dialog [(visible)]="open" [verificationId]="id()" />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly id = signal<number | null>(5);
}

describe('IdentificationRecordDialog', () => {
  let kept: VerificationDto;
  let photo: Blob;
  let asked: number[];
  let fetched: [number, VerificationFile][];
  let saved: { blob: Blob; name: string }[];
  let createUrl: ReturnType<typeof vi.fn>;
  let revokeUrl: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    kept = record();
    photo = new Blob(['jpeg-bytes'], { type: 'image/jpeg' });
    asked = [];
    fetched = [];
    saved = [];
    let made = 0;
    createUrl = vi.fn(() => `blob:file-${++made}`);
    revokeUrl = vi.fn();
    // jsdom has neither: the dialog's picture is an object URL of the downloaded bytes.
    Object.defineProperty(URL, 'createObjectURL', {
      value: createUrl,
      configurable: true,
      writable: true,
    });
    Object.defineProperty(URL, 'revokeObjectURL', {
      value: revokeUrl,
      configurable: true,
      writable: true,
    });
  });

  afterEach(() => {
    Reflect.deleteProperty(URL, 'createObjectURL');
    Reflect.deleteProperty(URL, 'revokeObjectURL');
  });

  async function render(open = true) {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting({
          'identification.record.takenBy': 'Taken by {{name}}, {{date}}',
          'identification.record.notice': 'Notice version {{version}}',
          'identification.record.download': 'Download',
          'identification.record.downloadPdf': 'Download the form',
          'identification.records.forFis': 'Fiş {{number}}',
          'identification.records.forEntry': 'Account collection or payment',
          'identification.records.unused': 'Not used in a transaction',
          'common.close': 'Close',
        }),
        {
          provide: IdentificationService,
          useValue: {
            getVerification: (id: number) => {
              asked.push(id);
              return of(kept);
            },
            downloadVerificationFile: (id: number, file: VerificationFile) => {
              fetched.push([id, file]);
              return of(photo);
            },
          },
        },
        {
          provide: FileDownloadHelper,
          useValue: { saveAs: (blob: Blob, name: string) => saved.push({ blob, name }) },
        },
      ],
    }).compileComponents();
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.open.set(open);
    await settle(fixture);
    return fixture;
  }

  async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
    for (let i = 0; i < 3; i++) {
      fixture.detectChanges();
      await fixture.whenStable();
    }
    fixture.detectChanges();
  }

  const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';
  const picture = () => document.querySelector<HTMLImageElement>('[role="dialog"] img');
  const button = (label: string) =>
    [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')].find((b) =>
      b.textContent?.includes(label),
    );

  it('reads the record when it opens and not before', async () => {
    const fixture = await render(false);
    expect(asked).toEqual([]);

    fixture.componentInstance.open.set(true);
    await settle(fixture);

    expect(asked).toEqual([5]);
  });

  it('shows the photo of the signed form as an image behind an object URL of the downloaded bytes', async () => {
    await render();

    expect(fetched).toEqual([[5, 'Evidence']]);
    expect(createUrl).toHaveBeenCalledWith(photo);
    expect(picture()?.getAttribute('src')).toBe('blob:file-1');
  });

  it('writes the identity as it was kept, who took it and which notice was shown', async () => {
    await render();

    const text = dialogText();
    expect(text).toContain('Ahmet Örnek');
    expect(text).toContain('12345678950');
    expect(text).toContain('Kapalıçarşı 1');
    expect(text).toContain('03.02.1980');
    expect(text).toContain('identification.document.NationalIdCard');
    expect(text).toContain('A12B34567');
    expect(text).toMatch(/Taken by Ayşe Satıcı, 12\.10\.2026/);
    expect(text).toContain('Notice version 2026-10-12');
  });

  it('leaves the empty fields out: a blank form keeps only the name and the number', async () => {
    kept = handwritten();
    await render();

    const text = dialogText();
    expect(text).toContain('Ahmet Örnek');
    expect(text).toContain('12345678950');
    expect(text).not.toContain('identification.field.address');
    expect(text).not.toContain('identification.field.birthDate');
    expect(text).not.toContain('identification.field.phone');
  });

  it('says "foreign national" on a blank-form record that holds a name and no number, where there is no nationality typed', async () => {
    const blank = handwritten();
    kept = {
      ...blank,
      identity: {
        ...blank.identity,
        nationalId: null,
        details: { ...NO_DETAILS, isForeignNational: true },
      },
    };
    await render();

    expect(dialogText()).toContain('Ahmet Örnek');
    expect(dialogText()).toContain('identification.field.nationality');
    expect(dialogText()).toContain('identification.foreign');
  });

  it('names a company by its title and tax number, and its representative as a person', async () => {
    const person = record().identity;
    kept = record({
      identity: {
        ...person,
        type: 'Corporate',
        fullName: 'Örnek Kuyumculuk A.Ş.',
        nationalId: null,
        taxNumber: '1234567890',
        taxOffice: 'Kapalıçarşı',
        representative: {
          fullName: 'Veli Yetkili',
          nationalId: '98765432110',
          address: null,
          details: NO_DETAILS,
        },
      },
    });
    await render();

    const text = dialogText();
    expect(text).toContain('identification.field.companyName');
    expect(text).toContain('Örnek Kuyumculuk A.Ş.');
    expect(text).toContain('1234567890');
    expect(text).toContain('identification.representative');
    expect(text).toContain('Veli Yetkili');
    expect(text).toContain('98765432110');
  });

  it('saves the photo it already has, named for the record, when asked to download it', async () => {
    await render();

    button('Download')?.click();
    await vi.waitFor(() => expect(saved).toHaveLength(1));

    expect(saved[0]).toEqual({ blob: photo, name: 'kimlik-5-form.jpg' });
    expect(fetched).toEqual([[5, 'Evidence']]);
  });

  it('names a drawn signature a .png', async () => {
    kept = record({ method: 'SignedOnScreen', evidenceContentType: 'image/png' });
    await render();

    button('Download')?.click();
    await vi.waitFor(() => expect(saved).toHaveLength(1));

    expect(saved[0].name).toBe('kimlik-5-form.png');
  });

  it('shows no image for a PDF and downloads it when the button is pressed', async () => {
    kept = record({ evidenceContentType: 'application/pdf' });
    await render();

    expect(picture()).toBeNull();
    // Nothing is fetched until it is asked for: a PDF has no preview to draw.
    expect(fetched).toEqual([]);

    button('Download the form')?.click();
    await vi.waitFor(() => expect(saved).toHaveLength(1));

    expect(fetched).toEqual([[5, 'Evidence']]);
    expect(saved[0]).toEqual({ blob: photo, name: 'kimlik-5-form.pdf' });
    // One way to download it, not two.
    expect(button('Download')?.textContent).toContain('Download the form');
  });

  it('names the transaction the record covers: its fiş, its account entry, or none yet', async () => {
    await render();
    expect(dialogText()).toContain('Fiş F-2026-000031');
  });

  it('says so when the record covers an account entry, or nothing', async () => {
    kept = record({ saleDocumentId: null, saleDocumentNo: null, currentAccountEntryId: 12 });
    await render();
    expect(dialogText()).toContain('Account collection or payment');
  });

  it('says so when the record was used for nothing yet', async () => {
    kept = record({ saleDocumentId: null, saleDocumentNo: null, currentAccountEntryId: null });
    await render();
    expect(dialogText()).toContain('Not used in a transaction');
  });

  it('shows no ID photo heading, and asks for no ID photo, when none was taken', async () => {
    await render();

    expect(dialogText()).not.toContain('identification.record.documentImages');
    expect(fetched).toEqual([[5, 'Evidence']]);
  });

  it('shows the ID document front and back when they were taken, each from its own file', async () => {
    kept = record({
      documentFrontContentType: 'image/jpeg',
      documentBackContentType: 'image/png',
    });
    await render();

    expect(dialogText()).toContain('identification.record.documentImages');
    expect(dialogText()).toContain('identification.documentFront.label');
    expect(dialogText()).toContain('identification.documentBack.label');
    // The signed form, the front and the back: three pictures, three downloads.
    expect(fetched).toEqual([
      [5, 'Evidence'],
      [5, 'DocumentFront'],
      [5, 'DocumentBack'],
    ]);
    expect(document.querySelectorAll('[role="dialog"] img')).toHaveLength(3);

    const downloads = [
      ...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button'),
    ].filter((b) => b.textContent?.trim() === 'Download');
    expect(downloads).toHaveLength(3);
    downloads[1].click();
    downloads[2].click();
    await vi.waitFor(() => expect(saved).toHaveLength(2));
    expect(saved.map((s) => s.name)).toEqual(['kimlik-5-on-yuz.jpg', 'kimlik-5-arka-yuz.png']);
  });

  it('takes a back that is a PDF on request, named for the back', async () => {
    kept = record({ documentBackContentType: 'application/pdf' });
    await render();

    // Only the signed form was fetched: a PDF has nothing to draw.
    expect(fetched).toEqual([[5, 'Evidence']]);
    expect(dialogText()).toContain('identification.documentBack.label');
    expect(dialogText()).not.toContain('identification.documentFront.label');

    const pdfButton = [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')]
      .filter((b) => b.textContent?.trim() === 'Download')
      .at(-1);
    pdfButton?.click();
    await vi.waitFor(() => expect(saved).toHaveLength(1));

    expect(fetched.at(-1)).toEqual([5, 'DocumentBack']);
    expect(saved[0].name).toBe('kimlik-5-arka-yuz.pdf');
  });

  /** The dialog's own seams: the body it holds, and the moment its close animation has ended. */
  const seams = (fixture: { debugElement: DebugElement }) =>
    fixture.debugElement.query(By.directive(IdentificationRecordDialog))
      .componentInstance as unknown as {
      record(): unknown;
      onClosed(): void;
    };

  it('lets go of the record and of every picture once the dialog has closed', async () => {
    kept = record({
      documentFrontContentType: 'image/jpeg',
      documentBackContentType: 'image/jpeg',
    });
    const fixture = await render();
    expect(seams(fixture).record()).toBeDefined();

    // The body is held while the panel animates out (a real browser shows that; jsdom has no animation to wait for) and
    // let go of when `closed` says it is gone.
    fixture.componentInstance.open.set(false);
    seams(fixture).onClosed();
    await settle(fixture);

    expect(seams(fixture).record()).toBeUndefined();
    expect(revokeUrl).toHaveBeenCalledTimes(3);
  });

  it('lets go of the object URL when the dialog has closed', async () => {
    const fixture = await render();
    expect(revokeUrl).not.toHaveBeenCalled();

    fixture.componentInstance.open.set(false);
    seams(fixture).onClosed();
    await settle(fixture);

    expect(revokeUrl).toHaveBeenCalledWith('blob:file-1');
  });

  it('reads the record again when it is opened a second time', async () => {
    const fixture = await render();
    fixture.componentInstance.open.set(false);
    seams(fixture).onClosed();
    await settle(fixture);
    expect(asked).toEqual([5]);

    fixture.componentInstance.open.set(true);
    await settle(fixture);

    expect(asked).toEqual([5, 5]);
    expect(seams(fixture).record()).toBeDefined();
  });

  it('lets go of the object URL when the screen is torn down with the dialog open', async () => {
    const fixture = await render();

    fixture.destroy();

    expect(revokeUrl).toHaveBeenCalledWith('blob:file-1');
  });
});
