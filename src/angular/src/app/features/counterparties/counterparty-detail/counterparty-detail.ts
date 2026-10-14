import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  numberAttribute,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import {
  balanceDirection,
  balanceToneClass,
  FinePipe,
  SettlementPipe,
  type BalanceDirection,
} from '@shared/money';
import { PhonePipe } from '@shared/phone';
import { LoadError, PageHeader, whatsappUrl } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Skeleton } from 'primeng/skeleton';
import { Tab, TabList, Tabs } from 'primeng/tabs';
import { Tag } from 'primeng/tag';
import { CARD_WORDING, cardKindOf, listRouteOf } from '../card-kind';
import { CollectionDialog } from '../collection-dialog/collection-dialog';
import { CounterpartyFormDialog } from '../counterparty-form-dialog/counterparty-form-dialog';
import { CounterpartyCrmPanel } from './counterparty-crm-panel/counterparty-crm-panel';
import { CounterpartyEntries } from './counterparty-entries/counterparty-entries';
import { CounterpartyNotes } from './counterparty-notes/counterparty-notes';
import { IdentificationRecords } from './identification-records/identification-records';

type DetailTab = 'notes' | 'entries' | 'crm' | 'identification';

/** Each direction of a balance as this card captions it, after the figure. */
const VERDICT: Record<BalanceDirection, string> = {
  owedToUs: 'counterparty.owesUs',
  owedByUs: 'counterparty.weOwe',
};

/**
 * The customer card — 360 above, the relationship underneath.
 *
 * Built for a phone first: who, balances and trade figures are one panel of key → value pairs, the
 * ledger tab opens first, the tabs scroll sideways rather than wrapping, and the one action a jeweler comes here to take — record a collection — sits in a bar
 * pinned to the bottom of the viewport instead of under a long page.
 *
 * Two resources, not one. The card and the 360 summary change on different events: editing an
 * address invalidates the card alone, and taking a collection invalidates the summary alone. One
 * combined fetch would refetch both every time and still be wrong about which is stale.
 */
@Component({
  selector: 'app-counterparty-detail',
  imports: [
    PageHeader,
    ButtonDirective,
    Card,
    CollectionDialog,
    CounterpartyCrmPanel,
    CounterpartyEntries,
    CounterpartyFormDialog,
    CounterpartyNotes,
    DatePipe,
    FinePipe,
    IdentificationRecords,
    LoadError,
    PhonePipe,
    SettlementPipe,
    Skeleton,
    Tab,
    TabList,
    Tabs,
    Tag,
  ],
  templateUrl: './counterparty-detail.html',
})
export class CounterpartyDetail {
  private readonly customers = inject(CounterpartiesService);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly session = inject(SessionStore);
  protected readonly t = injectT();

  /**
   * Bound from `/counterparties/:id` by `withComponentInputBinding()`. `numberAttribute` because a route
   * param arrives as a string.
   */
  readonly id = input.required({ transform: numberAttribute });

  protected readonly counterpartyId = this.id;

  // Toast suppressed on both: the template shows each failure inline with its own retry — the card's
  // in place of the page, the summary's in the balance card — and without this the same failure
  // would hit the user twice.
  private readonly cardResource = rxResource({
    params: () => ({ id: this.counterpartyId() }),
    stream: ({ params }) => this.customers.getCounterpartyById(params.id, suppressErrors()),
  });

  private readonly summaryResource = rxResource({
    params: () => ({ id: this.counterpartyId() }),
    stream: ({ params }) => this.customers.getCounterparty360(params.id, {}, suppressErrors()),
  });

  /** The ledger tab, while it is the one open — the other tabs keep it unmounted. */
  private readonly ledger = viewChild(CounterpartyEntries);

  // `valueOr`, not a bare `value()`: reading an errored resource throws, and these two are bound by
  // the template — the throw would land in change detection and blank the page rather than the card.
  protected readonly card = valueOr(this.cardResource, undefined);
  protected readonly summary = valueOr(this.summaryResource, undefined);

  protected readonly loading = computed(
    () => this.cardResource.isLoading() && this.card() === undefined,
  );

  protected readonly failed = computed(
    () => this.cardResource.status() === 'error' && this.card() === undefined,
  );

  /**
   * The summary's own failure, apart from the card's: with the card on screen it is the balance card
   * that says so and offers the retry, where a skeleton would have shimmered for good.
   */
  protected readonly summaryFailed = computed(() => this.summaryResource.status() === 'error');

  /** Both reads back the screen, so a retry has to bring back both. */
  protected reload(): void {
    this.cardResource.reload();
    this.summaryResource.reload();
  }

  protected reloadSummary(): void {
    this.summaryResource.reload();
  }

  protected readonly balanceTone = balanceToneClass;

  /** Who owes whom on one balance, as the caption after its figure says it. */
  protected verdict(balance: number): string {
    return this.t(VERDICT[balanceDirection(balance)]);
  }

  /** A phone number is a WhatsApp conversation in this trade, so the card offers it directly. */
  protected readonly whatsappHref = computed(() => {
    const phone = this.card()?.phoneNumber;
    return phone ? whatsappUrl(phone) : null;
  });

  /**
   * Whose card this is. Until the card lands it reads as a customer's — the kind every role may
   * open — and by then nothing that depends on it is drawn but the way back.
   */
  protected readonly kind = computed(() => cardKindOf(this.card()?.role ?? 'Customer'));

  /** The list this card belongs to: where the arrow leads, and where a delete lands. */
  protected readonly listRoute = computed(() => listRouteOf(this.kind()));

  /**
   * The identification records (kimlik tespiti) — the owner's, and a customer's: the endpoints are the owner's alone, and
   * the counter takes an identity from a customer, never from a supplier. An impersonated owner session sees them as the
   * owner does: support has to see the screen the owner is stuck on.
   */
  protected readonly identificationTab = computed(
    () => this.session.isTenantAdmin() && this.kind() === 'customer',
  );

  protected readonly activeTab = signal<DetailTab>('entries');

  protected readonly editVisible = signal(false);
  protected readonly collectionVisible = signal(false);

  protected onEdited(): void {
    this.cardResource.reload();
  }

  /**
   * A collection moves the balances and adds a line to the ledger — the summary's and the ledger
   * tab's, and nothing on the card itself: who it is, its tags, its dates and sizes, its limit are
   * untouched by a ledger entry, so the card is not read again.
   *
   * The ledger is asked from its first page, where a new movement lands (newest first). Left on its
   * old page, the balance above moved while the list under it showed no new row, and the seller read
   * that as a post that failed — and posted it again. Another tab open means no ledger is mounted,
   * and the next opening of it reads afresh anyway.
   */
  protected onPosted(): void {
    this.summaryResource.reload();
    this.ledger()?.reload();
  }

  protected deleteCounterparty(): void {
    const card = this.card();
    if (!card) return;

    // The helper owns the dialog, the call and the success toast. A rejected delete — an unsettled
    // account, which is the usual one — is reported by the error interceptor with the balance named
    // in it, so there is nothing useful to add here.
    this.confirm.confirmDelete(() => this.customers.deleteCounterparty(card.id), {
      message: this.t('counterparty.deleteConfirm', { name: card.fullName }),
      successMessage: this.t(CARD_WORDING[this.kind()].deleted),
      onSuccess: () => void this.router.navigate([this.listRoute()]),
    });
  }
}
