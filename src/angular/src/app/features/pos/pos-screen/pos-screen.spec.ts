import { HttpErrorResponse } from '@angular/common/http';
import { Component, input, model, NO_ERRORS_SCHEMA, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type { LinkedAnswer } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state/session.store';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { IdentificationPrompt } from '@shared/compliance/identification-prompt/identification-prompt';
import { IdentityDialog } from '@shared/compliance/identity-dialog/identity-dialog';
import type { IdentificationDemand } from '@shared/compliance/identification';
import type { IdentificationFlow } from '@shared/compliance/identification-flow';
import { LinkedQuestionDialog } from '@shared/compliance/linked-question-dialog/linked-question-dialog';
import { providePrimeNG } from 'primeng/config';
import { EMPTY, firstValueFrom } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { PosScreen } from './pos-screen';

// The counter's two identification dialogs, as far as the till is concerned: what it hands them, and what they hand back.
@Component({ selector: 'app-linked-question-dialog', template: '<p id="linked">linked</p>' })
class LinkedStub {
  readonly visible = model<boolean>(false);
  readonly demand = input<IdentificationDemand>();
  readonly busy = input(false);
  readonly answered = output<LinkedAnswer>();
}

@Component({
  selector: 'app-identity-dialog',
  template: '<p id="identity">{{ counterpartyId() }}</p>',
})
class IdentityStub {
  readonly visible = model<boolean>(false);
  readonly counterpartyId = input<number>();
  readonly demand = input<IdentificationDemand>();
  readonly recorded = output<number>();
}

const DEMAND: IdentificationDemand = {
  thresholdTry: 370_000,
  amountTry: 400_000,
  reason: 'Amount',
  linked: [],
};

/** What the till reaches for while it is built: the server is never asked, so every read stays in flight. */
const unanswered = () => new Proxy({}, { get: () => () => EMPTY });

describe("PosScreen — the customer's identity at the counter", () => {
  async function render() {
    TestBed.configureTestingModule({
      imports: [PosScreen],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        { provide: VaultsService, useValue: unanswered() },
        { provide: ProductsService, useValue: unanswered() },
        { provide: CurrentAccountsService, useValue: unanswered() },
        { provide: SalesService, useValue: unanswered() },
        { provide: ValuationsService, useValue: unanswered() },
        { provide: ToastHelper, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: LookupData, useValue: { preferredCurrency: signal('TRY') } },
        // A seller's session: every question about a role is "no".
        { provide: SessionStore, useValue: new Proxy({}, { get: () => signal(false) }) },
      ],
    });
    TestBed.overrideComponent(IdentificationPrompt, {
      remove: { imports: [IdentityDialog, LinkedQuestionDialog] },
      add: { imports: [IdentityStub, LinkedStub], schemas: [NO_ERRORS_SCHEMA] },
    });
    await TestBed.compileComponents();
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(PosScreen);
    const till = fixture.componentInstance as unknown as {
      identification: IdentificationFlow;
      draft: { customer: { set(value: { id: number; fullName: string } | null): void } };
    };
    const settle = async () => {
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    };
    await settle();
    return { fixture, till, settle, el: fixture.nativeElement as HTMLElement };
  }

  const refusal = (code: string, identification: IdentificationDemand) =>
    new HttpErrorResponse({ status: 409, error: { code, identification } });

  it('opens nothing while nobody has been asked', async () => {
    const { el } = await render();

    expect(el.querySelector('#identity')).toBeNull();
    expect(el.querySelector('#linked')).toBeNull();
  });

  it('opens the identity dialog for the customer on the till when the server asks for it', async () => {
    const { till, settle, el } = await render();
    till.draft.customer.set({ id: 42, fullName: 'Ahmet Örnek' });

    expect(till.identification.take(refusal('Identification.Required', DEMAND))).toBe(true);
    await settle();

    expect(el.querySelector('#identity')?.textContent).toBe('42');
    expect(el.querySelector('#linked')).toBeNull();
  });

  it('opens the "linked?" question first, when that is what the server asks', async () => {
    const { till, settle, el } = await render();
    till.draft.customer.set({ id: 42, fullName: 'Ahmet Örnek' });

    till.identification.take(
      refusal('Identification.LinkedQuestion', { ...DEMAND, reason: 'Linked' }),
    );
    await settle();

    expect(el.querySelector('#linked')).not.toBeNull();
    expect(el.querySelector('#identity')).toBeNull();
  });

  it('opens no identity dialog without a customer: the server says so itself, and the customer box points at what is missing', async () => {
    const { till, settle, el } = await render();

    till.identification.take(refusal('Identification.Required', DEMAND));
    await settle();

    expect(el.querySelector('#identity')).toBeNull();
  });

  it('closes the dialog when the dialog says it was closed, and asks nothing more', async () => {
    const { fixture, till, settle, el } = await render();
    till.draft.customer.set({ id: 42, fullName: 'Ahmet Örnek' });
    till.identification.take(refusal('Identification.Required', DEMAND));
    await settle();
    expect(el.querySelector('#identity')).not.toBeNull();

    // Closed any of its ways — the X, Escape, Back, Cancel — the dialog writes false to what it was given.
    fixture.debugElement.query(By.directive(IdentityStub)).componentInstance.visible.set(false);
    await settle();

    expect(el.querySelector('#identity')).toBeNull();
    expect(till.identification.ask()).toBeNull();
  });

  it('keeps the verification the identity dialog hands back, for the customer it was taken for', async () => {
    const { fixture, till, settle } = await render();
    till.draft.customer.set({ id: 42, fullName: 'Ahmet Örnek' });
    till.identification.take(refusal('Identification.Required', DEMAND));
    await settle();

    fixture.debugElement.query(By.directive(IdentityStub)).componentInstance.recorded.emit(77);

    // What the fiş is sent with the next time it is sent — and for no one else's.
    expect(till.identification.extrasFor(42).identityVerificationId).toBe(77);
    expect(till.identification.extrasFor(43).identityVerificationId).toBeNull();
  });

  it('keeps the answer the seller gave to the linked-transactions question, for the customer on the till', async () => {
    const { fixture, till, settle } = await render();
    till.draft.customer.set({ id: 42, fullName: 'Ahmet Örnek' });
    till.identification.take(
      refusal('Identification.LinkedQuestion', { ...DEMAND, reason: 'Linked' }),
    );
    await settle();

    fixture.debugElement
      .query(By.directive(LinkedStub))
      .componentInstance.answered.emit('NotLinked');

    expect(till.identification.extrasFor(42).linkedAnswer).toBe('NotLinked');
  });
});
