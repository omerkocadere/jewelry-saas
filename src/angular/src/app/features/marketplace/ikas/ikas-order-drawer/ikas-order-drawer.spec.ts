import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type { IkasOrderDetailDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, FileDownloadHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom, of, Subject } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { IkasOrderDrawer, type OrderInvoiceMove } from './ikas-order-drawer';

const order = {
  id: 'o-1',
  orderNumber: '1045',
  invoices: [],
  invoice: {
    status: 'Issued',
    mode: 'PayFlexLive',
    closure: 'PartiallyRefunded',
    closureHandledAt: null,
  },
} as unknown as IkasOrderDetailDto;

/**
 * The drawer tells its list twice that an invoice moved: once the moment our server answers — the lists read from our
 * own records may ask again at once — and once more with the order as ikas reads it now, which only the Siparişler row
 * needs and which takes ikas's time.
 */
describe('IkasOrderDrawer', () => {
  let readAgain: Subject<IkasOrderDetailDto>;
  let getIkasOrder: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    readAgain = new Subject<IkasOrderDetailDto>();
    getIkasOrder = vi.fn().mockReturnValueOnce(of(order)).mockReturnValueOnce(readAgain);

    // What the drawer draws is its children's specs' business: here it is one button that answers for the closure.
    TestBed.overrideComponent(IkasOrderDrawer, {
      set: { imports: [], template: '<button (click)="invoicing.handleClosure()"></button>' },
    });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideTranslocoTesting({}),
        {
          provide: MarketplaceIkasService,
          useValue: { getIkasOrder, handleIkasOrderClosure: () => of(undefined) },
        },
        { provide: ConfirmDialogHelper, useValue: { confirmAction: vi.fn() } },
        { provide: FileDownloadHelper, useValue: {} },
        { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
        { provide: NavigationStore, useValue: { isMobile: signal(false) } },
      ],
    });
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  });

  it('says the invoice moved as the server answers, and hands the order on once ikas is read', async () => {
    const fixture = TestBed.createComponent(IkasOrderDrawer);
    const recorded = vi.fn();
    const changed = vi.fn<(move: OrderInvoiceMove) => void>();
    fixture.componentInstance.recorded.subscribe(recorded);
    fixture.componentInstance.changed.subscribe(changed);
    fixture.componentRef.setInput('orderId', 'o-1');
    await fixture.whenStable();

    (fixture.nativeElement as HTMLElement).querySelector('button')!.click();
    await fixture.whenStable();

    // Our server has answered; ikas has not been read yet.
    expect(recorded).toHaveBeenCalledOnce();
    expect(changed).not.toHaveBeenCalled();

    readAgain.next(order);
    readAgain.complete();
    await fixture.whenStable();

    expect(recorded).toHaveBeenCalledOnce();
    expect(changed).toHaveBeenCalledExactlyOnceWith({ orderId: 'o-1', order });
  });
});
