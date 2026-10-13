import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { LinkedAnswer } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import type { IdentificationDemand } from '../identification';
import { LinkedQuestionDialog } from './linked-question-dialog';

const DEMAND: IdentificationDemand = {
  thresholdTry: 370_000,
  amountTry: 110_000,
  reason: 'Linked',
  linked: [
    {
      source: 'Fis',
      id: 5,
      number: 'F-2026-000005',
      occurredAt: '2026-10-02T09:30:00Z',
      amountTry: 150_000,
    },
    {
      source: 'CurrentAccountEntry',
      id: 9,
      number: null,
      occurredAt: '2026-10-03T10:00:00Z',
      amountTry: 120_000,
    },
  ],
};

@Component({
  imports: [LinkedQuestionDialog],
  template: `<app-linked-question-dialog
    [(visible)]="open"
    [demand]="demand"
    [busy]="busy()"
    (answered)="answers.push($event)"
  />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly busy = signal(false);
  readonly demand = DEMAND;
  readonly answers: LinkedAnswer[] = [];
}

async function render() {
  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting({
        'identification.linked.question': 'Over {{threshold}}: linked?',
        'identification.linked.thisOne': 'This one',
        'identification.linked.notLinked': 'Not linked',
        'identification.linked.linked': 'Linked',
      }),
    ],
  }).compileComponents();
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture;
}

const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';
const button = (label: string) =>
  [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')].find((b) =>
    b.textContent?.includes(label),
  );

describe('LinkedQuestionDialog', () => {
  it('lists the earlier transactions and this one, with the threshold in the question', async () => {
    await render();

    expect(dialogText()).toContain('F-2026-000005');
    expect(dialogText()).toMatch(/150[.,]000/);
    expect(dialogText()).toMatch(/120[.,]000/);
    expect(dialogText()).toContain('This one');
    expect(dialogText()).toMatch(/110[.,]000/);
    expect(dialogText()).toMatch(/370[.,]000/);
  });

  it('answers "not linked" and "linked" with their own value', async () => {
    const fixture = await render();

    button('Not linked')?.click();
    button('Linked')?.click();

    expect(fixture.componentInstance.answers).toEqual(['NotLinked', 'Linked']);
  });

  it('answers nothing while the resend is in flight', async () => {
    const fixture = await render();
    fixture.componentInstance.busy.set(true);
    fixture.detectChanges();

    button('Linked')?.click();
    button('Not linked')?.click();

    expect(fixture.componentInstance.answers).toEqual([]);
  });
});
