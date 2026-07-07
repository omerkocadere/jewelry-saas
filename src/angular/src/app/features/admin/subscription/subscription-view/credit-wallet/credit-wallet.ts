import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal, WritableSignal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  AiStudioCreditsClient,
  CreateCreditPurchaseCommand,
  CreditPackageDto,
  CreditTransactionDto,
  CreditTransactionType,
  GrantAiStudioCreditsCommand,
  PaymentMethod,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { TableState, ToastHelper } from '@core/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import { EMPTY, finalize, Observable, of } from 'rxjs';
import { CreditWalletStore } from './credit-wallet.store';

/**
 * AI+ tab panel: SuperAdmin prepaid purchase form + credit movement ledger.
 *
 * Reads/writes the shared {@link CreditWalletStore} provided by the host (subscription-view),
 * so a recorded purchase here also refreshes the Overview balance card.
 */
@Component({
  selector: 'app-credit-wallet',
  imports: [
    ReactiveFormsModule,
    DatePipe,
    DecimalPipe,
    ButtonModule,
    Card,
    FloatLabel,
    InputText,
    Select,
    TableModule,
    Tag,
    Textarea,
  ],
  providers: [TableState],
  templateUrl: './credit-wallet.html',
})
export class CreditWallet {
  protected readonly creditWallet = inject(CreditWalletStore);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly client = inject(AiStudioCreditsClient);
  private readonly toast = inject(ToastHelper);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  /**
   * Ledger table state — server-side pagination via TableState.
   * `resolvedTenantId` signal is tracked directly inside `params()` via `withSignalFilter`.
   * No effect(), no FormGroup bridge needed.
   */
  readonly ledgerTable = inject(TableState<CreditTransactionDto>);

  /** Proper computed Signal — Angular tracks this inside TableState.params(). */
  private readonly ledgerFilter = computed(() => ({
    tenantId: this.creditWallet.resolvedTenantId() ?? null,
  }));

  protected readonly isSubmitting = signal(false);

  private readonly packagesResource = rxResource({
    stream: () => (this.sessionStore.isSuperAdmin() ? this.client.getPackages(true) : of([])),
  });

  readonly packages = computed<CreditPackageDto[]>(() => this.packagesResource.value() ?? []);

  readonly packageOptions = computed(() =>
    this.packages().map((p) => ({
      label: p.name,
      credits: p.credits,
      price: p.price,
      value: p.id,
    })),
  );

  private readonly paymentMethodIcon: Record<PaymentMethod, string> = {
    Manual: 'pi pi-user',
    BankTransfer: 'pi pi-building-columns',
    CreditCard: 'pi pi-credit-card',
  };

  getPaymentIcon(method: PaymentMethod): string {
    return this.paymentMethodIcon[method] ?? 'pi pi-circle';
  }

  // Payment method choices mirror subscription payments so the unified money journal is consistent.
  readonly paymentMethodOptions = computed<{ label: string; value: PaymentMethod }[]>(() => [
    { label: this.t('subscription.paymentMethod.manual'), value: 'Manual' },
    { label: this.t('subscription.paymentMethod.bankTransfer'), value: 'BankTransfer' },
    { label: this.t('subscription.paymentMethod.creditCard'), value: 'CreditCard' },
  ]);

  readonly purchaseForm = this.fb.group({
    packageId: [null as number | null, Validators.required],
    paymentMethod: ['Manual' as PaymentMethod, Validators.required],
    transactionReference: [undefined as string | undefined],
    notes: [undefined as string | undefined],
  });

  /** Gift form ("üyelere özel hediye"): free promo credits, no Payment row — defaults mirror the
   * welcome-gift config (150 credits / 30 days) so a manual gift feels like the same product gesture. */
  readonly giftForm = this.fb.group({
    credits: [150, [Validators.required, Validators.min(1), Validators.max(10000)]],
    validityDays: [30, [Validators.required, Validators.min(1), Validators.max(730)]],
    note: [undefined as string | undefined, Validators.maxLength(200)],
  });

  protected readonly isGifting = signal(false);

  constructor() {
    // Signal tracked directly in params() — no effect(), no FormGroup, no patchValue().
    // Pattern mirrors subscription-view's rxResource({ params: () => [this.tenantId()] }).
    this.ledgerTable
      .withPageSize(25)
      .withSignalFilter(this.ledgerFilter)
      .connectSource((f, args) =>
        f.tenantId == null ? EMPTY : this.client.getLedger(f.tenantId, ...args),
      );

    // A bank transfer requires its dekont / gateway reference — mirror the backend validator client-side.
    this.purchaseForm.controls.paymentMethod.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe((method) => {
        const ref = this.purchaseForm.controls.transactionReference;
        if (method === 'BankTransfer') ref.addValidators(Validators.required);
        else ref.removeValidators(Validators.required);
        ref.updateValueAndValidity();
      });
  }

  /** Maps a ledger transaction type to a localized label + tag severity. */
  typeMeta(type: CreditTransactionType): {
    label: string;
    severity: NonNullable<Tag['severity']>;
  } {
    const label = this.t(`aiStudioCredits.type.${type}`);
    let severity: NonNullable<Tag['severity']> = 'info';
    if (type === 'Consumption' || type === 'Expiry') severity = 'danger';
    else if (type === 'Purchase' || type === 'Refund' || type === 'PromoGrant')
      severity = 'success';
    return { label, severity };
  }

  recordPurchase(): void {
    this.purchaseForm.markAllAsTouched();
    const tenantId = this.creditWallet.tenantId();
    const value = this.purchaseForm.getRawValue();
    if (this.purchaseForm.invalid || tenantId == null || value.packageId == null) return;

    const command: CreateCreditPurchaseCommand = {
      tenantId,
      packageId: value.packageId,
      paymentMethod: value.paymentMethod,
      transactionReference: value.transactionReference ?? null,
      notes: value.notes ?? null,
    };

    this.submit(this.isSubmitting, this.client.createPurchase(command), 'aiStudioCredits.purchaseSuccess', () =>
      this.purchaseForm.reset(),
    );
  }

  recordGift(): void {
    this.giftForm.markAllAsTouched();
    const tenantId = this.creditWallet.tenantId();
    const value = this.giftForm.getRawValue();
    if (this.giftForm.invalid || tenantId == null) return;

    const command: GrantAiStudioCreditsCommand = {
      tenantId,
      credits: value.credits,
      validityDays: value.validityDays,
      note: value.note ?? null,
    };

    this.submit(this.isGifting, this.client.createGrant(command), 'aiStudioCredits.giftSuccess', () =>
      this.giftForm.reset(),
    );
  }

  /** Shared submit tail for both forms above: loading signal, toast, form reset, wallet + ledger reload. */
  private submit(
    loading: WritableSignal<boolean>,
    call$: Observable<unknown>,
    successKey: string,
    resetForm: () => void,
  ): void {
    loading.set(true);
    call$.pipe(finalize(() => loading.set(false))).subscribe({
      next: () => {
        this.toast.success(this.t(successKey));
        resetForm();
        this.creditWallet.reload();
        this.ledgerTable.reload();
      },
    });
  }
}
