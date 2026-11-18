import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import type { CreateSubscriptionPlanCommand, SubscriptionPlanDto } from '@core/api/models';
import { SubscriptionPlansService } from '@core/api/subscription-plans/subscription-plans.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { type Observable, of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { SubscriptionPlans } from './subscription-plans';

const BASIC: SubscriptionPlanDto = {
  id: 1,
  name: 'Basic',
  enabledModules: ['Core', 'Marketplace'],
  defaultProductLimit: null,
  isActive: true,
};

async function render() {
  const create = vi.fn<(command: CreateSubscriptionPlanCommand) => Observable<number>>(() => of(2));

  await TestBed.configureTestingModule({
    imports: [SubscriptionPlans],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: SubscriptionPlansService,
        useValue: { getAll: () => of([BASIC]), create } as unknown as SubscriptionPlansService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(SubscriptionPlans);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const page = fixture.componentInstance as unknown as {
    planForm: FieldTree<{ name: string }>;
    openCreate(): void;
  };
  const el = fixture.nativeElement as HTMLElement;
  const save = async (): Promise<void> => {
    document.body
      .querySelector('#planForm')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
  };

  return { page, el, create, settle, save };
}

/**
 * A plan says what a tenant may open and how many products it may hold. What a tenant pays is agreed tenant
 * by tenant and typed as its period is opened, so a plan is asked for no price and shows none.
 */
describe('SubscriptionPlans', () => {
  it('asks a new plan for its name and what it opens — not for a price', async () => {
    const { page, create, settle, save } = await render();

    page.openCreate();
    await settle();
    expect(document.body.querySelector('#name')).not.toBeNull();
    expect(document.body.querySelector('#pricePerSeat')).toBeNull();

    page.planForm.name().value.set('Pazaryeri');
    await save();

    expect(create).toHaveBeenCalledOnce();
    // A new plan starts on the counter; nothing about money goes with it.
    expect(create.mock.calls[0][0]).toEqual({
      name: 'Pazaryeri',
      enabledModules: ['Core'],
      defaultProductLimit: null,
    });
  });

  it('lists a plan by what it opens and holds, with no price beside it', async () => {
    const { el } = await render();

    const headings = [...el.querySelectorAll('thead th')].map((th) => th.textContent?.trim());

    expect(headings).toEqual([
      '#',
      'plans.columnName',
      'plans.columnModules',
      'plans.columnProductLimit',
      'plans.columnStatus',
      'plans.columnActions',
    ]);
    expect(el.querySelector('tbody tr')?.textContent).toContain('plans.module.Core');
  });
});
