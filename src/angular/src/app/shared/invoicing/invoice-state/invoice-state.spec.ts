import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { InvoiceStateDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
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
      vatPercent: 20,
      vat: 333.33,
      lines: [],
    },
    errorCode: null,
    payFlexCode: null,
    errorMessage: null,
    closure: null,
    closureOpen: false,
    ...over,
  };
}

describe('InvoiceState', () => {
  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The two sentences that carry a code, spelled out: what they print is what is under test.
        provideTranslocoTesting({
          'invoicing.refusedAnswer': 'answer (code {{code}}): {{message}}',
          'invoicing.refusedAnswerNoCode': 'answer: {{message}}',
        }),
      ],
    });
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  });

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
    // Filed under our own code for a sender-unit refusal; shown under the one PayFlex gave.
    const { el } = render({
      status: 'Failed',
      errorCode: '1050-SenderUnit',
      payFlexCode: '1050',
      errorMessage: 'Kontrol başarısız. Gönderici Etiketi hatalı girilmiştir.',
    });

    expect(el.textContent).toContain('answer (code 1050): Kontrol başarısız.');
    expect(el.textContent).not.toContain('1050-SenderUnit');
    expect(el.textContent).toContain('help');
    expect(el.textContent).toContain('invoicing.accountHelp');
  });

  it('draws the figures of an order held after a refusal, and none for one held as unissuable', () => {
    const line = { kind: 'Goods', name: 'Ring', amount: 100, vatPercent: 20, vat: 20 } as const;
    const figures = { ...invoice().figures, total: 120, lines: [line] };

    expect(
      render({ status: 'Deferred', figures }).el.querySelector('app-invoice-figures'),
    ).not.toBeNull();
    expect(render({ status: 'Deferred' }).el.querySelector('app-invoice-figures')).toBeNull();
  });

  it("keeps saying why an order was held: the refusal in PayFlex's words, or why it cannot be invoiced", () => {
    const line = { kind: 'Goods', name: 'Ring', amount: 100, vatPercent: 20, vat: 20 } as const;
    const figures = { ...invoice().figures, total: 120, lines: [line] };

    const refused = render({
      status: 'Deferred',
      figures,
      errorCode: '1200',
      payFlexCode: '1200',
      errorMessage: 'Alıcı hatalı.',
    });
    expect(refused.el.textContent).toContain('answer (code 1200): Alıcı hatalı.');

    const unissuable = render({
      status: 'Deferred',
      errorCode: 'Invoicing.Invoice.UnsupportedCurrency',
    });
    expect(unissuable.el.textContent).toContain('invoicing.help.Unissuable.currency');
  });

  it('warns whoever may act that ikas closed an order whose invoice stands — until it is dealt with', () => {
    const open = render({ status: 'Issued', closure: 'PartiallyRefunded', closureOpen: true });
    expect(open.el.textContent).toContain('invoicing.closure.warning');

    const handled = render({ status: 'Issued', closure: 'PartiallyRefunded', closureOpen: false });
    expect(handled.el.textContent).not.toContain('invoicing.closure.warning');

    const reader = render(
      { status: 'Issued', closure: 'PartiallyRefunded', closureOpen: true },
      false,
    );
    expect(reader.el.textContent).not.toContain('invoicing.closure.warning');
  });

  it("sends only a live invoice's closure to the accountant — a demo or test one GİB never received", () => {
    for (const mode of ['PayFlexLive', 'PayFlexTest', 'Simulation'] as const) {
      const { el } = render({ mode, status: 'Issued', closure: 'Refunded', closureOpen: true });

      expect(el.textContent).toContain(`invoicing.closure.warning.${mode}`);
      for (const other of ['PayFlexLive', 'PayFlexTest', 'Simulation'].filter((m) => m !== mode)) {
        expect(el.textContent).not.toContain(`invoicing.closure.warning.${other}`);
      }
    }
  });

  it('says an order ikas closed in full needs no invoice — not how to put a refusal right', () => {
    for (const status of ['Failed', 'Unissuable', 'Deferred'] as const) {
      const { el } = render({
        status,
        closure: 'Cancelled',
        errorCode: status === 'Unissuable' ? 'Invoicing.Invoice.UnsupportedCurrency' : null,
        errorMessage: status === 'Failed' ? 'Kontrol başarısız.' : null,
      });

      expect(el.textContent).toContain('invoicing.help.noInvoiceNeeded');
      expect(el.textContent).not.toContain('invoicing.refused');
      expect(el.textContent).not.toContain('invoicing.accountHelp');
      expect(el.textContent).not.toContain('invoicing.help.Unissuable');
    }

    // A part closed one still needs its invoice — from elsewhere, which is the next thing to say.
    const partly = render({ status: 'Failed', closure: 'PartiallyCancelled', errorMessage: 'x' });
    expect(partly.el.textContent).not.toContain('invoicing.help.noInvoiceNeeded');
  });

  it('says an order ikas closed in part is invoiced elsewhere — never that a fix in ikas and a retry would do', () => {
    for (const status of ['Failed', 'Unissuable', 'Deferred'] as const) {
      const { el } = render({
        status,
        closure: 'PartiallyRefunded',
        errorCode: status === 'Unissuable' ? 'Invoicing.Invoice.UnsupportedCurrency' : null,
        errorMessage: status === 'Failed' ? 'Kontrol başarısız.' : null,
      });

      expect(el.textContent).toContain('invoicing.help.partlyClosed');
      expect(el.textContent).not.toContain('invoicing.refused');
      expect(el.textContent).not.toContain('invoicing.accountHelp');
      expect(el.textContent).not.toContain('invoicing.help.Unissuable.currency');
    }
  });

  it('names no code PayFlex never gave', () => {
    const { el } = render({
      status: 'Failed',
      errorCode: null,
      errorMessage: 'Kontrol başarısız.',
    });

    expect(el.textContent).toContain('answer: Kontrol başarısız.');
    expect(el.textContent).not.toContain('(code');
  });
});
