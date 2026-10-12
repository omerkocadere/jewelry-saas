import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { FieldTree } from '@angular/forms/signals';
import { ComplianceService } from '@core/api/compliance/compliance.service';
import type { DecideFreezeListMatchCommand, FreezeListMatchDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { lastValueFrom, NEVER, of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { ReviewDetail } from './review-detail';

const PENDING: FreezeListMatchDto = {
  id: 9,
  kind: 'Number',
  status: 'Pending',
  firstSeenAt: '2026-10-12T09:00:00Z',
  card: {
    id: 5,
    fullName: 'Ahmet Örnek',
    type: 'Individual',
    nationalId: '12345678901',
    taxNumber: null,
    city: 'Ankara',
    hasOpenBalance: true,
  },
  entry: {
    sourceNumber: 41,
    section: 'Domestic',
    fullName: 'AHMET ÖRNEK LİSTEDE',
    otherNames: null,
    identityText: '12345678901',
    nationality: null,
    birthDate: '1966',
    birthPlace: null,
    motherName: null,
    fatherName: null,
    organization: null,
    decision: null,
  },
  decision: null,
  duties: null,
};

const CONFIRMED: FreezeListMatchDto = {
  ...PENDING,
  status: 'Confirmed',
  decision: { decidedByFullName: 'Ayşe Sahip', decidedAt: '2026-10-12T10:00:00Z', reason: null },
  duties: {
    reportImmediately: false,
    reportBy: '2026-10-26',
    reportClaimsWithin30Days: true,
    cashPaymentsForbidden: true,
  },
};

type DecisionForm = FieldTree<{ decision: 'FalsePositive' | 'Confirmed' | null; reason: string }>;

async function render({ afterDecision = CONFIRMED, loading = false, first = PENDING } = {}) {
  const reads = [first, afterDecision];
  // The confirm dialog is the app's global one; the spec plays the part of its "accept" button.
  const confirmAction = vi.fn();
  const decide = vi.fn<
    (id: number, command: DecideFreezeListMatchCommand, options?: unknown) => Observable<void>
  >(() => of(undefined));

  await TestBed.configureTestingModule({
    imports: [ReviewDetail],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction } },
      {
        provide: ComplianceService,
        useValue: {
          getFreezeListMatch: () => (loading ? NEVER : of(reads.shift() ?? afterDecision)),
          decideFreezeListMatch: decide,
        },
      },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(ReviewDetail);
  fixture.componentRef.setInput('id', 9);

  const settle = async () => {
    fixture.detectChanges();
    // A read that never answers keeps the fixture from ever being stable.
    if (!loading) await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const host = fixture.nativeElement as HTMLElement;
  const form = (fixture.componentInstance as unknown as { decisionForm: DecisionForm })
    .decisionForm;

  return {
    host,
    decide,
    confirmAction,
    settle,
    form,
    submit: async () => {
      host.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
      await settle();
      await settle();
    },
  };
}

describe('ReviewDetail', () => {
  it('says a review no longer applies, and offers no decision on it', async () => {
    const { host } = await render({ first: { ...PENDING, status: 'Superseded' } });

    expect(host.textContent).toContain('compliance.supersededNote');
    expect(host.querySelector('form')).toBeNull();
  });

  it('shows a skeleton while the review is on its way, not an empty page', async () => {
    const { host } = await render({ loading: true });

    expect(host.querySelector('p-skeleton')).not.toBeNull();
    expect(host.querySelector('dl')).toBeNull();
  });

  it('shows the card beside the entry', async () => {
    const { host } = await render();

    const lists = [...host.querySelectorAll('dl')];
    expect(lists).toHaveLength(2);
    expect(lists[0].textContent).toContain('Ahmet Örnek');
    expect(lists[1].textContent).toContain('AHMET ÖRNEK LİSTEDE');
  });

  it('asks a reason before "somebody else" is sent', async () => {
    const { host, decide, form, submit } = await render();

    form.decision().value.set('FalsePositive');
    await submit();

    expect(decide).not.toHaveBeenCalled();
    // Under the reason box, and nowhere else. No sentences are loaded here, so the message is the generic one.
    expect(host.querySelector('#reason')!.nextElementSibling!.textContent).toContain(
      'validation.invalidValue',
    );
    expect(form.reason().invalid()).toBe(true);
  });

  it('asks once more before "same person" is sent — it cannot be taken back', async () => {
    const { decide, confirmAction, form, submit } = await render();

    form.decision().value.set('Confirmed');
    await submit();

    expect(confirmAction).toHaveBeenCalledOnce();
    expect(decide).not.toHaveBeenCalled();
  });

  it('sends "same person" once confirmed, without a reason, and shows the duties it brings', async () => {
    const { host, decide, confirmAction, settle, form, submit } = await render();
    form.decision().value.set('Confirmed');
    await submit();

    // Accept: the dialog runs the operation it was handed and then says it worked.
    const [operation, options] = confirmAction.mock.calls[0] as [
      () => Observable<unknown>,
      { onSuccess: () => void },
    ];
    await lastValueFrom(operation());
    options.onSuccess();
    await settle();
    await settle();

    expect(decide).toHaveBeenCalledExactlyOnceWith(9, {
      id: 9,
      decision: 'Confirmed',
      reason: null,
    });
    expect(host.textContent).toContain('compliance.duty.reportBy');
    expect(host.textContent).toContain('compliance.duty.claims30Days');
  });
});
