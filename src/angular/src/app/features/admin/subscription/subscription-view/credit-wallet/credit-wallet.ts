import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { applyWhen, form, max, maxLength, min } from '@angular/forms/signals';
import { AiStudioCreditsService } from '@core/api/ai-studio-credits/ai-studio-credits.service';
import type {
  CreateCreditPurchaseCommand,
  CreditTransactionDto,
  CreditTransactionType,
  GetLedgerParams,
  GrantAiStudioCreditsCommand,
  PaymentMethod,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { TableState, ToastHelper } from '@core/ui';
import { EmptyState } from '@shared/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag, TagSeverity } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import { creditLotTone, getPaymentMethodLabel } from '../../subscription.utils';
import { CreditPackages } from '../credit-packages/credit-packages';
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
    SIGNAL_FORM,
    CreditPackages,
    DatePipe,
    DecimalPipe,
    ButtonDirective,
    FloatLabel,
    InputText,
    Select,
    TableModule,
    Tag,
    Textarea,
    FormsModule,
    SelectButton,
    EmptyState,
  ],
  providers: [TableState],
  templateUrl: './credit-wallet.html',
})
export class CreditWallet {
  protected readonly creditWallet = inject(CreditWalletStore);
  private readonly client = inject(AiStudioCreditsService);
  private readonly toast = inject(ToastHelper);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  /** Credit movement ledger, paged server-side. */
  readonly ledgerTable = inject(TableState<CreditTransactionDto>);

  /**
   * Which top-up form the single card shows.
   *
   * The two used to be separate cards, which read as two jobs when it is one — putting credits in a
   * wallet — and only ever one of them is filled in per visit. They stay two `form()` trees because
   * they post to different endpoints with different rules; only the container merged.
   */
  protected readonly topUpMode = signal<'purchase' | 'gift'>('purchase');

  protected readonly topUpModeOptions = computed(() => [
    { label: this.t('aiStudioCredits.mode.purchase'), value: 'purchase' as const },
    { label: this.t('aiStudioCredits.mode.gift'), value: 'gift' as const },
  ]);

  /**
   * Ledger movement-type filter; null is every type.
   *
   * Sent to the server rather than applied here: the table is paged, so a client-side filter would
   * only ever narrow the 25 rows already fetched and would report a total that counts the rest.
   */
  readonly typeFilter = signal<CreditTransactionType | null>(null);

  /** Every type plus an "all" entry. Derived from {@link transactionSeverity}, which the compiler
   * already forces to cover the union — so a new movement type cannot appear here unmapped. */
  readonly typeFilterOptions = computed(() => [
    { label: this.t('aiStudioCredits.filterAllTypes'), value: null },
    ...(Object.keys(this.transactionSeverity) as CreditTransactionType[]).map((value) => ({
      label: this.t(`aiStudioCredits.type.${value}`),
      value,
    })),
  ]);

  /**
   * The batches behind the current balance.
   *
   * This list cannot grow without bound, which is the thing it looks like it would: the server returns
   * `UsableLots` — `Status == Active && ExpiresAt > now && RemainingCredits > 0` — so a batch leaves it
   * the moment it is spent out or its date passes. A wallet holds a handful, not a purchase history.
   *
   * Already expiry-ordered by `ActiveLots`, so no sort here: re-sorting a server guarantee just gives
   * the two places to disagree later. That order is also the spend order — credits are drained
   * soonest-expiring first — which is why the top row is the one that matters.
   */
  readonly lots = computed(() => this.creditWallet.balance()?.lots ?? []);

  /** What the batches add up to — the same figure the Overview card shows, stated here so the reader
   * does not have to add the rows up to see that these ARE the balance. */
  readonly lotsTotal = computed(() => this.creditWallet.balance()?.totalCredits ?? 0);

  protected readonly lotTone = creditLotTone;

  /** SuperAdmin's top-up dropdown. `packages` itself lives on {@link CreditWalletStore} — shared with
   *  {@link CreditPackages}, which renders the same catalog as a price list for everyone else. */
  readonly packageOptions = computed(() =>
    this.creditWallet.packages().map((p) => ({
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

  // Payment method choices mirror subscription payments — labels come from the same shared helper
  // (subscription.utils.ts) every other payment-method display in the app uses, so the two can't drift.
  private static readonly PAYMENT_METHODS: PaymentMethod[] = [
    'Manual',
    'BankTransfer',
    'CreditCard',
  ];
  readonly paymentMethodOptions = computed<{ label: string; value: PaymentMethod }[]>(() =>
    CreditWallet.PAYMENT_METHODS.map((value) => ({
      label: getPaymentMethodLabel(this.t, value),
      value,
    })),
  );

  private static purchaseDefaults() {
    return {
      packageId: null as number | null,
      paymentMethod: 'Manual' as PaymentMethod,
      transactionReference: '',
      notes: '',
    };
  }

  private readonly purchase = signal(CreditWallet.purchaseDefaults());

  readonly purchaseForm = form(
    this.purchase,
    (path) => {
      requiredWhenTouched(path.packageId);
      requiredWhenTouched(path.paymentMethod);
      maxLength(path.transactionReference, 200);
      maxLength(path.notes, 1000);

      // A bank transfer requires its dekont / gateway reference — mirrors the backend validator.
      // `applyWhen` and not `required({ when })`, because the gate on `required` here is `touched`.
      applyWhen(
        path.transactionReference,
        ({ valueOf }) => valueOf(path.paymentMethod) === 'BankTransfer',
        (reference) => requiredWhenTouched(reference),
      );
    },
    {
      submission: {
        action: async (field) => {
          const value = this.purchase();
          const command: CreateCreditPurchaseCommand = {
            // Non-null by the template guard (the card only renders for a selected tenant) and by
            // validation — `submit()` touches the tree before it reads validity.
            tenantId: this.creditWallet.tenantId()!,
            packageId: value.packageId!,
            paymentMethod: value.paymentMethod,
            transactionReference: value.transactionReference || null,
            notes: value.notes || null,
          };

          const failure = await submitToApi(field, (o) => this.client.createPurchase(command, o));
          if (failure) return failure;

          this.onRecorded('aiStudioCredits.purchaseSuccess');
          // Value *and* touched: `submit()` marked the whole tree touched, so clearing the package
          // alone would reopen the form already red. No dialog here, so `ResetOnDialogClose`
          // never runs and this is the documented way to put a page form back to new.
          field().reset(CreditWallet.purchaseDefaults());
          return undefined;
        },
      },
    },
  );

  /** Gift form ("üyelere özel hediye"): free promo credits, no Payment row — defaults mirror the
   * welcome-gift config (150 credits / 30 days) so a manual gift feels like the same product gesture. */
  private static giftDefaults() {
    return { credits: 150, validityDays: 30, note: '' };
  }

  private readonly gift = signal(CreditWallet.giftDefaults());

  readonly giftForm = form(
    this.gift,
    (path) => {
      requiredWhenTouched(path.credits);
      min(path.credits, 1);
      max(path.credits, 10000);

      requiredWhenTouched(path.validityDays);
      min(path.validityDays, 1);
      max(path.validityDays, 730);

      maxLength(path.note, 200);
    },
    {
      submission: {
        action: async (field) => {
          const value = this.gift();
          const command: GrantAiStudioCreditsCommand = {
            tenantId: this.creditWallet.tenantId()!,
            credits: value.credits,
            validityDays: value.validityDays,
            note: value.note || null,
          };

          const failure = await submitToApi(field, (o) => this.client.createGrant(command, o));
          if (failure) return failure;

          this.onRecorded('aiStudioCredits.giftSuccess');
          field().reset(CreditWallet.giftDefaults());
          return undefined;
        },
      },
    },
  );

  /**
   * The tenant *is* this table's criteria — it is the only thing that selects ledger rows, and
   * `criteria` is what `TableState.first` resets on. Read from inside `params` instead, the table
   * would refetch but keep its offset: the host is `@defer`-mounted once and kept alive, so paging
   * to page 3 of one tenant's ledger and then opening another would ask for that tenant's page 3.
   *
   * `debounceMs: 0` because this is a picked tenant, not a field someone types into.
   */
  private readonly ledgerCriteria = computed(() => ({
    tenantId: this.creditWallet.resolvedTenantId(),
    // In `criteria` and not `params`, so changing the filter also sends the table back to page 1 —
    // otherwise narrowing to one type while on page 3 asks for a page the filtered set may not have.
    type: this.typeFilter(),
  }));

  constructor() {
    this.ledgerTable.withPageSize(25).connectSource({
      criteria: this.ledgerCriteria,
      debounceMs: 0,
      // Undefined until a SuperAdmin picks a tenant — nothing to ask for, so the table stays idle.
      params: (f, page): GetLedgerParams | undefined =>
        f.tenantId === undefined
          ? undefined
          : { ...page, TenantId: f.tenantId, Type: f.type ?? undefined },
      fetch: (params) => this.client.getLedger(params),
    });
  }

  // Exhaustive Record (not if/else) so the compiler flags any new CreditTransactionType left unmapped.
  private readonly transactionSeverity: Record<CreditTransactionType, TagSeverity> = {
    Consumption: 'danger',
    Expiry: 'danger',
    Purchase: 'success',
    Refund: 'success',
    PromoGrant: 'success',
  };

  /** Maps a ledger transaction type to a localized label + tag severity. */
  typeMeta(type: CreditTransactionType): {
    label: string;
    severity: TagSeverity;
  } {
    return {
      label: this.t(`aiStudioCredits.type.${type}`),
      severity: this.transactionSeverity[type],
    };
  }

  /** Shared success tail for both forms: the wallet balance and the ledger both moved. */
  private onRecorded(successKey: string): void {
    this.toast.success(this.t(successKey));
    this.creditWallet.reload();
    this.ledgerTable.reload();
  }
}
