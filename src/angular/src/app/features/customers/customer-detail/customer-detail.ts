import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { CustomersService } from '@core/api/customers/customers.service';
import type { CustomerDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { GramPipe } from '@shared/pipes/gram.pipe';
import { StatCard, StatIcon } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tab, TabList, Tabs } from 'primeng/tabs';
import { Tag } from 'primeng/tag';
import { CollectionDialog } from '../collection-dialog/collection-dialog';
import { CustomerCrmPanel } from './customer-crm-panel/customer-crm-panel';
import { CustomerEntries } from './customer-entries/customer-entries';
import { CustomerNotes } from './customer-notes/customer-notes';
import { CustomerFormDialog } from '../customer-form-dialog/customer-form-dialog';
import { balanceToneClass, SettlementPipe } from '@shared/valuables/settlement';
import { whatsappUrl } from '@shared/ui';

type DetailTab = 'notes' | 'entries' | 'crm';

/**
 * The customer card — 360 above, the relationship underneath.
 *
 * Built for a phone first: balances stack into one column, the tabs scroll sideways rather than
 * wrapping, and the one action a jeweler comes here to take — record a collection — sits in a bar
 * pinned to the bottom of the viewport instead of under a long page.
 *
 * Two resources, not one. The card and the 360 summary change on different events: editing an
 * address invalidates the card alone, and taking a collection invalidates the summary alone. One
 * combined fetch would refetch both every time and still be wrong about which is stale.
 */
@Component({
  selector: 'app-customer-detail',
  imports: [
    DatePipe,
    GramPipe,
    ButtonDirective,
    Card,
    Message,
    Skeleton,
    Tabs,
    TabList,
    Tab,
    Tag,
    StatCard,
    StatIcon,
    SettlementPipe,
    CustomerNotes,
    CustomerEntries,
    CustomerCrmPanel,
    CustomerFormDialog,
    CollectionDialog,
  ],
  templateUrl: './customer-detail.html',
})
export class CustomerDetail {
  private readonly customers = inject(CustomersService);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly session = inject(SessionStore);
  protected readonly t = injectT();

  /** Bound from `/customers/:id` by `withComponentInputBinding()`. */
  readonly id = input.required<string>();

  protected readonly customerId = computed(() => Number(this.id()));

  private readonly cardResource = rxResource({
    params: () => ({ id: this.customerId() }),
    stream: ({ params }) => this.customers.getCustomerById(params.id),
  });

  private readonly summaryResource = rxResource({
    params: () => ({ id: this.customerId() }),
    stream: ({ params }) => this.customers.getCustomer360(params.id, {}),
  });

  protected readonly card = computed(() => this.cardResource.value());
  protected readonly summary = computed(() => this.summaryResource.value());

  protected readonly loading = computed(
    () => this.cardResource.isLoading() && this.card() === undefined,
  );

  protected readonly failed = computed(
    () => this.cardResource.status() === 'error' && this.card() === undefined,
  );

  protected readonly balanceTone = balanceToneClass;

  /** A phone number is a WhatsApp conversation in this trade, so the card offers it directly. */
  protected readonly whatsappHref = computed(() => {
    const phone = this.card()?.phoneNumber;
    return phone ? whatsappUrl(phone) : null;
  });

  protected readonly activeTab = signal<DetailTab>('notes');

  protected readonly editVisible = signal(false);
  protected readonly collectionVisible = signal(false);

  /** The dialog edits the card it is given, so it only opens once one has loaded. */
  protected readonly editable = computed<CustomerDto | null>(() => this.card() ?? null);

  protected onEdited(): void {
    this.cardResource.reload();
  }

  /** A collection moves the balances, which live on both reads. */
  protected onPosted(): void {
    this.summaryResource.reload();
    this.cardResource.reload();
  }

  protected deleteCustomer(): void {
    const card = this.card();
    if (!card) return;

    // The helper owns the dialog, the call and the success toast. A rejected delete — an unsettled
    // account, which is the usual one — is reported by the error interceptor with the balance named
    // in it, so there is nothing useful to add here.
    this.confirm.confirmDelete(() => this.customers.deleteCustomer(card.id), {
      message: this.t('customer.deleteConfirm', { name: card.fullName }),
      successMessage: this.t('customer.deleteSuccess'),
      onSuccess: () => void this.router.navigate(['/customers']),
    });
  }
}
