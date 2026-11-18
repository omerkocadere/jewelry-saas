import { Component, input, model, output } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { ProductDto, ProductState, UserProfileDto } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { AppRoles } from '@core/constants';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { ProductFormDialog } from '@features/products/product-form-dialog/product-form-dialog';
import { QuickSaleDialog } from '@features/products/quick-sale-dialog/quick-sale-dialog';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ProductDetail } from './product-detail';

/** The edit dialog is always mounted; its own form and lookups are another spec's business. */
@Component({ selector: 'app-product-form-dialog', template: '' })
class FormDialogStub {
  readonly visible = model(false);
  readonly productId = input<number | null>(null);
  readonly saved = output<void>();
}

/** Mounted beside a "Sat" button that can be pressed; its drawers are another spec's business. */
@Component({ selector: 'app-quick-sale-dialog', template: '' })
class QuickSaleStub {
  readonly visible = model(false);
  readonly productId = input<number>();
  readonly storeId = input<number>();
  readonly priced = input<boolean>();
  readonly productLabel = input<string>();
  readonly saved = output<void>();
  readonly sellAtTill = output<void>();
}

/** A 22-ayar ring of ten grams on the shelf of store 3: its has is 9,16 g. */
function ring(isOwner: boolean, state: ProductState = 'Active'): ProductDto {
  return {
    id: 11,
    code: 'YZK-00011',
    state,
    pricingMode: 'GramBased',
    metalType: 'Gold',
    purity: '22K',
    grossWeight: 10,
    netWeight: 10,
    storeId: 3,
    storeName: 'Avcılar',
    categoryName: 'Yüzük',
    price: 70_000,
    currencyCode: 'TRY',
    images: [],
    isOwner,
  } as unknown as ProductDto;
}

/** Signed in with one role; a tenant role stands in store 3, the platform in none. */
function signedInAs(role: string): UserProfileDto {
  return {
    id: 1,
    email: 'someone@example.com',
    firstName: 'A',
    lastName: 'B',
    fullName: 'A B',
    roles: [role],
    isDeleted: false,
    tenantId: role === AppRoles.SuperAdmin ? null : 5,
    storeId: role === AppRoles.SuperAdmin ? null : 3,
    isImpersonating: false,
    enabledModules: ['Core'],
    complianceEnabled: false,
  } as UserProfileDto;
}

/** The detail page (not the drawer) of `product`, for a session in `role`. Labels read as their keys. */
async function render(role: string, product: ProductDto): Promise<HTMLElement> {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      providePrimeNG({}),
      provideTranslocoTesting(),
      // Never asked: the page is handed the product, so its resource stays idle.
      { provide: ProductsService, useValue: {} },
      { provide: ConfirmDialogHelper, useValue: {} },
    ],
  });
  TestBed.overrideComponent(ProductDetail, {
    remove: { imports: [ProductFormDialog, QuickSaleDialog] },
    add: { imports: [FormDialogStub, QuickSaleStub] },
  });
  await TestBed.compileComponents();
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  TestBed.inject(SessionStore).setUser(signedInAs(role));

  const fixture = TestBed.createComponent(ProductDetail);
  fixture.componentRef.setInput('productSeed', product);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

/** Each way the page could let its reader change the piece: edit, render in AI Studio, sell. */
function writeActions(page: HTMLElement): string[] {
  return [
    ...page.querySelectorAll('[aria-label="productDetail.editProduct"]'),
    ...page.querySelectorAll('[aria-label="productDetail.aiStudio"]'),
    ...[...page.querySelectorAll('button')].filter((b) =>
      /productDetail\.(sell|markAsAvailable|editProduct)/.test(b.textContent ?? ''),
    ),
  ].map((el) => el.outerHTML);
}

/**
 * The fine-metal row and the owner's actions are two different grants. The owner's admins have both; the
 * platform reads every tenant's has and owns no tenant's piece, so it keeps the row and gets none of the
 * writes; another tenant gets neither.
 */
describe('ProductDetail — who reads the has, and who may change the piece', () => {
  it('a platform admin reads another tenant’s has and is offered no way to change the piece', async () => {
    const page = await render(AppRoles.SuperAdmin, ring(false));

    expect(page.textContent).toContain('productDetail.fineGoldWeight');
    expect(page.textContent).toContain('9.16');
    expect(writeActions(page)).toEqual([]);
  });

  it('a platform admin opens another tenant’s draft read-only', async () => {
    const page = await render(AppRoles.SuperAdmin, ring(false, 'Draft'));

    expect(page.textContent).toContain('productDetail.unpublished');
    expect(page.textContent).not.toContain('productDetail.draftMessage');
    expect(writeActions(page)).toEqual([]);
  });

  it('another tenant’s admin reads neither the has nor a way to change the piece', async () => {
    const page = await render(AppRoles.TenantAdmin, ring(false));

    expect(page.textContent).not.toContain('productDetail.fineGoldWeight');
    expect(writeActions(page)).toEqual([]);
  });

  it('the owner’s admin reads the has and may edit and sell the piece', async () => {
    const page = await render(AppRoles.TenantAdmin, ring(true));

    expect(page.textContent).toContain('productDetail.fineGoldWeight');
    expect(page.querySelector('[aria-label="productDetail.editProduct"]')).not.toBeNull();
    expect(page.textContent).toContain('productDetail.sell');
  });
});
