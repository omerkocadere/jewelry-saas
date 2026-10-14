import { TestBed } from '@angular/core/testing';
import { IdentificationService } from '@core/api/identification/identification.service';
import type { VerificationListItemDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { FileDownloadHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, Observable, of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { IdentificationRecords } from './identification-records';

const row = (over: Partial<VerificationListItemDto> = {}): VerificationListItemDto => ({
  id: 7,
  verifiedAt: '2026-10-12T09:30:00Z',
  verifiedByFullName: 'Ayşe Satıcı',
  method: 'PrefilledFormSigned',
  saleDocumentId: 31,
  saleDocumentNo: 'F-2026-000031',
  currentAccountEntryId: null,
  ...over,
});

describe('IdentificationRecords', () => {
  let answer: () => Observable<VerificationListItemDto[]>;
  let listed: number[];
  let opened: number[];

  beforeEach(() => {
    listed = [];
    opened = [];
    answer = () => of([row()]);
  });

  async function render() {
    await TestBed.configureTestingModule({
      imports: [IdentificationRecords],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting({
          'identification.records.empty': 'No identification records.',
          'identification.records.forFis': 'Fiş {{number}}',
          'identification.records.forEntry': 'Account collection or payment',
          'identification.records.unused': 'Not used in a transaction',
          'identification.method.PrefilledFormSigned': 'Filled form',
          'identification.method.HandwrittenForm': 'Blank form',
          'identification.method.SignedOnScreen': 'Sign on screen',
          'identification.loadError': 'Could not be read.',
          'common.retry': 'Try again',
        }),
        {
          provide: IdentificationService,
          useValue: {
            getCounterpartyVerifications: (counterpartyId: number) => {
              listed.push(counterpartyId);
              return answer();
            },
            // The record dialog behind a row: never answers, only counts that it was asked.
            getVerification: (id: number) => {
              opened.push(id);
              return new Observable<never>();
            },
            downloadVerificationFile: () => new Observable<never>(),
          },
        },
        { provide: FileDownloadHelper, useValue: { saveAs: () => undefined } },
      ],
    }).compileComponents();
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(IdentificationRecords);
    fixture.componentRef.setInput('counterpartyId', 42);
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

  const rowButtons = (fixture: { nativeElement: HTMLElement }) => [
    ...fixture.nativeElement.querySelectorAll<HTMLButtonElement>('ul button'),
  ];

  it("lists the card's records in the order the server gave, each with when, how, by whom and for what", async () => {
    answer = () =>
      of([
        row({
          id: 9,
          verifiedAt: '2026-10-13T10:00:00Z',
          method: 'HandwrittenForm',
          saleDocumentId: null,
          saleDocumentNo: null,
        }),
        row({ id: 7 }),
        row({
          id: 4,
          method: 'SignedOnScreen',
          saleDocumentId: null,
          saleDocumentNo: null,
          currentAccountEntryId: 12,
        }),
      ]);

    const fixture = await render();

    expect(listed).toEqual([42]);
    const rows = rowButtons(fixture).map((b) => b.textContent ?? '');
    expect(rows).toHaveLength(3);
    // Newest first, as asked of the server.
    expect(rows[0]).toContain('13.10.2026');
    expect(rows[0]).toContain('Blank form');
    expect(rows[0]).toContain('Not used in a transaction');
    expect(rows[1]).toContain('12.10.2026');
    expect(rows[1]).toContain('Filled form');
    expect(rows[1]).toContain('Ayşe Satıcı');
    expect(rows[1]).toContain('Fiş F-2026-000031');
    expect(rows[2]).toContain('Sign on screen');
    expect(rows[2]).toContain('Account collection or payment');
  });

  it('says there are none when the card has no record', async () => {
    answer = () => of([]);

    const fixture = await render();

    expect(fixture.nativeElement.textContent).toContain('No identification records.');
    expect(rowButtons(fixture)).toHaveLength(0);
  });

  it('says it could not be read — and never "none" — when the read fails, and tries again on request', async () => {
    answer = () => throwError(() => new Error('offline'));
    const fixture = await render();

    expect(fixture.nativeElement.textContent).toContain('Could not be read.');
    expect(fixture.nativeElement.textContent).not.toContain('No identification records.');

    answer = () => of([row()]);
    const retry = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Try again'),
    );
    retry?.click();
    await settle(fixture);

    expect(listed).toEqual([42, 42]);
    expect(rowButtons(fixture)).toHaveLength(1);
  });

  it('opens the record of the row that was pressed', async () => {
    answer = () => of([row({ id: 9 }), row({ id: 7 })]);
    const fixture = await render();
    expect(opened).toEqual([]);

    rowButtons(fixture)[1].click();
    fixture.detectChanges();

    // Not `settle`: the stub never answers, and a read left pending keeps `whenStable` from returning.
    await vi.waitFor(() => expect(opened).toEqual([7]));
    expect(document.querySelector('[role="dialog"]')).not.toBeNull();
  });
});
