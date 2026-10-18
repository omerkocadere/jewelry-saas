import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { InvoiceStateDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import { InvoiceState } from './invoice-state';

@Component({
  imports: [InvoiceState],
  template: `
    <app-invoice-state
      [invoice]="invoice()"
      currency="TRY"
      failedHelp="help"
      [canAct]="canAct()"
      (refresh)="asked = asked + 1"
    />
  `,
})
class HostComponent {
  readonly invoice = signal<InvoiceStateDto>(invoice());
  readonly canAct = signal(true);
  asked = 0;
}

function invoice(over: Partial<InvoiceStateDto> = {}): InvoiceStateDto {
  return {
    id: 1,
    mode: 'PayFlexTest',
    status: 'Sent',
    kind: 'EArchive',
    origin: 'Manual',
    attempt: 1,
    invoiceNumber: null,
    viewUrl: null,
    issuedAt: null,
    figures: {
      scheme: 'GoldSpecialBase',
      total: 10_000,
      laborSharePercent: 20,
      laborGross: 2_000,
      vatPercent: 20,
      vat: 333.33,
      lines: [],
    },
    errorCode: null,
    errorMessage: null,
    ...over,
  };
}

describe('InvoiceState', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({}), provideTranslocoTesting()],
    }),
  );

  function render(of: Partial<InvoiceStateDto>, canAct = true) {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.invoice.set(invoice(of));
    fixture.componentInstance.canAct.set(canAct);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const button = (label: string) =>
      [...el.querySelectorAll('button')].find((b) => b.textContent?.includes(label)) ?? null;

    return { fixture, el, refresh: () => button('invoicing.refresh') };
  }

  it('asks PayFlex after an invoice it has not settled yet', () => {
    const { fixture, refresh } = render({ status: 'Sent' });

    refresh()?.click();

    expect(fixture.componentInstance.asked).toBe(1);
  });

  it('finishes a demo invoice a dropped request left half-issued — asking is what completes it', () => {
    const { el, refresh } = render({ mode: 'Simulation', status: 'Pending' });

    expect(refresh()).not.toBeNull();
    // Nobody is waiting on PayFlex for a demo: the hint says what the button does instead.
    expect(el.textContent).toContain('invoicing.pendingHintDemo');
    expect(el.textContent).not.toContain('invoicing.pendingHint ');
  });

  it('says PayFlex has not answered yet of a pending invoice sent to it', () => {
    const { el } = render({ mode: 'PayFlexTest', status: 'Pending' });

    expect(el.textContent).toContain('invoicing.pendingHint');
    expect(el.textContent).not.toContain('invoicing.pendingHintDemo');
  });

  it('has nothing to ask of an invoice that is settled', () => {
    expect(render({ status: 'Issued', invoiceNumber: 'KGA2026000000001' }).refresh()).toBeNull();
    expect(render({ mode: 'Simulation', status: 'Issued' }).refresh()).toBeNull();
    expect(render({ status: 'Failed' }).refresh()).toBeNull();
  });

  it('offers the question only to whoever may act', () => {
    expect(render({ status: 'Sent' }, false).refresh()).toBeNull();
  });

  it("passes a refusal on in PayFlex's words, under its code, with what to do about it", () => {
    const { el } = render({
      status: 'Failed',
      errorCode: '1050',
      errorMessage: 'Kontrol başarısız.',
    });

    expect(el.textContent).toContain('invoicing.refusedAnswer');
    expect(el.textContent).not.toContain('invoicing.refusedAnswerNoCode');
    expect(el.textContent).toContain('help');
    expect(el.textContent).toContain('invoicing.accountHelp');
  });

  it('names no code PayFlex never gave', () => {
    const { el } = render({
      status: 'Failed',
      errorCode: null,
      errorMessage: 'Kontrol başarısız.',
    });

    expect(el.textContent).toContain('invoicing.refusedAnswerNoCode');
  });
});
