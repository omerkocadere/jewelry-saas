import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form, maxLength, type FieldTree } from '@angular/forms/signals';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type { InvoicingSettingsDto, UpdateInvoicingSettingsCommand } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, runBusy, STICKY_CARD_FOOTER, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM, requiredWhen, requiredWhenTouched, submitForBody } from '@shared/forms';
import { laborShareBounds } from '@shared/invoicing/labor-share';
import { LaborShareWarning } from '@shared/invoicing/labor-share-warning/labor-share-warning';
import { LoadError, PageHeader } from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { format, startOfToday, subDays } from 'date-fns';
import { AccordionModule } from 'primeng/accordion';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom, tap } from 'rxjs';

/** The seller as its text boxes hold it: what may be left out is empty rather than null. */
interface SellerDraft {
  title: string;
  taxNumber: string;
  taxOffice: string;
  addressLine: string;
  district: string;
  city: string;
  phone: string;
  email: string;
  webAddress: string;
}

/** The rule, the seller and the carrier as the form edits them — the percent empty until the owner sets it. */
interface RuleDraft {
  laborSharePercent: number | null;
  /** What an online order's invoice calls what was sold. */
  onlineItemName: string;
  seller: SellerDraft;
  carrier: { title: string; taxNumber: string };
}

/** One of the seller's or the carrier's text boxes: its field, and what sets its input apart from the rest. */
interface PartyField {
  readonly id: string;
  /** The label's key — the error under the box names the field by it too. */
  readonly label: string;
  readonly field: FieldTree<string>;
  /** Across both columns, once the container is wide enough for two. */
  readonly wide?: boolean;
  readonly type?: 'tel' | 'email' | 'url';
  readonly inputmode?: 'numeric';
  readonly placeholder?: string;
}

/** How many days back the automatic run may start from — the server's `MaxDaysBack`, which refuses more. */
const AUTO_FROM_MAX_DAYS_BACK = 5;

function draftOf(settings: InvoicingSettingsDto | null): RuleDraft {
  return {
    laborSharePercent: settings?.laborSharePercent ?? null,
    onlineItemName: settings?.onlineItemName ?? '',
    seller: {
      title: settings?.seller.title ?? '',
      taxNumber: settings?.seller.taxNumber ?? '',
      taxOffice: settings?.seller.taxOffice ?? '',
      addressLine: settings?.seller.addressLine ?? '',
      district: settings?.seller.district ?? '',
      city: settings?.seller.city ?? '',
      phone: settings?.seller.phone ?? '',
      email: settings?.seller.email ?? '',
      webAddress: settings?.seller.webAddress ?? '',
    },
    carrier: {
      title: settings?.carrier.title ?? '',
      taxNumber: settings?.carrier.taxNumber ?? '',
    },
  };
}

/** An optional box as the server takes it: what was typed, or nothing. */
const orNull = (text: string): string | null => text.trim() || null;

/**
 * Fatura Ayarları — how the tenant invoices what it sells, at the counter and online. The owner's alone.
 *
 * <p>Two things, each saved on its own: <b>the rule</b> with the seller every invoice names, and — for a tenant
 * with online orders — <b>automatic invoicing</b>.</p>
 *
 * <p><b>Where the invoices go and the PayFlex account behind them are not here.</b> The account is the tenant's
 * own at PayFlex, opened through Innova and handed to us, and whether its invoices are real is not the tenant's
 * to decide: both are set by the platform, per tenant (<code>TenantInvoicingDialog</code>). The owner is told only
 * what it can act on — that a fiş cannot be invoiced yet, and why the automatic run stopped.</p>
 *
 * <p><b>What only an online order's invoice needs is asked only of a tenant that has online orders</b>: the
 * web address, the carrier, the workmanship share as a must, the internet-sale prefix, the automatic run.
 * A counter-only tenant is shown none of them — it has no site and ships nothing — and one with only the
 * online orders is not asked for the counter's prefix. The server takes either shape; which fields this
 * screen insists on is the plan's question, and the plan is the client's to read.</p>
 *
 * <p>Every change answers with the settings as they now are, and the screen takes them as its own: what
 * the server kept is what is shown, never what was typed at it.</p>
 */
@Component({
  selector: 'app-invoicing-settings',
  imports: [
    AccordionModule,
    ButtonDirective,
    Card,
    DatePicker,
    DatePipe,
    FloatLabel,
    FormsModule,
    InputNumber,
    InputText,
    LaborShareWarning,
    LoadError,
    Message,
    NgTemplateOutlet,
    PageHeader,
    SIGNAL_FORM,
    Skeleton,
  ],
  templateUrl: './invoicing-settings.html',
})
export class InvoicingSettings {
  private readonly api = inject(InvoicingService);
  private readonly onlineApi = inject(MarketplaceInvoicingService);
  private readonly session = inject(SessionStore);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);
  protected readonly stickyFooter = STICKY_CARD_FOOTER;

  /** The tenant takes online orders: their invoices name a site and a carrier, and may be issued by a run. */
  protected readonly online = computed(() => this.session.canUseModule('Marketplace'));

  /**
   * The ikas section is folded: most tenants never touch it. It opens by itself while the product name
   * or the carrier is still empty, because a required box hidden inside a folded panel would refuse the
   * save with no error in sight. Re-derived only when whether those three are saved changes — read off
   * {@link onlineComplete}, a boolean — never while they are typed, and never because another card's
   * save handed the page a new settings object that says the same.
   */
  protected readonly onlineOpen = linkedSignal<string | null>(() =>
    this.online() && !this.onlineComplete() ? 'online' : null,
  );

  /**
   * The product name and the carrier are all saved. A boolean, so a save that leaves them as they were
   * — turning the automatic run off, say — does not fold the panel the owner has just opened.
   */
  private readonly onlineComplete = computed(() => {
    const settings = this.settings();
    return !!settings?.onlineItemName && !!settings.carrier.title && !!settings.carrier.taxNumber;
  });

  /** The tenant sells at the counter: its fişler are invoiced from here too. */
  protected readonly counter = computed(() => this.session.canUseModule('Core'));

  /** Suppressed: the page draws its own load error, with its retry. */
  private readonly settingsResource = rxResource({
    stream: () => this.api.getInvoicingSettings(suppressErrors()),
  });

  protected readonly settings = valueOr(this.settingsResource, null);
  protected readonly loading = this.settingsResource.isLoading;
  protected readonly loadFailed = computed(() => !!this.settingsResource.error());

  protected reload(): void {
    this.settingsResource.reload();
  }

  /** What every command answers with: the settings as the server now has them. */
  private readonly keep = (settings: InvoicingSettingsDto) => this.settingsResource.set(settings);

  // ── the rule, the seller, the carrier ────────────────────────────────────

  /**
   * The rule, the seller and the carrier as saved — by value: every card's save answers with the whole
   * settings, and a new object for the mode, the account or the run must not count as a new rule.
   */
  private readonly savedRule = computed(() => draftOf(this.settings()), {
    equal: (a, b) => JSON.stringify(a) === JSON.stringify(b),
  });

  /**
   * Re-seeded when the saved rule itself changes — this card's own save, or the page's first read — so the
   * form shows what the server kept, and what the owner is typing survives a save on another card.
   */
  private readonly ruleDraft = linkedSignal(() => this.savedRule());

  protected readonly ruleForm = form(
    this.ruleDraft,
    (path) => {
      // What every invoice prints is required of every tenant, as `UpdateInvoicingSettingsCommandValidator`
      // requires it. What only an online order's invoice needs, the server leaves open — a counter-only
      // tenant has none of it — and is required here of a tenant that takes online orders. The tax numbers'
      // digits and the web address's shape are the server's to police. The share's bounds are said here
      // as well: they were the box's own, and a box moves a figure to its bound instead of refusing it.
      laborShareBounds(path.laborSharePercent);

      requiredWhenTouched(path.seller.title);
      requiredWhenTouched(path.seller.taxNumber);
      requiredWhenTouched(path.seller.taxOffice);
      requiredWhenTouched(path.seller.addressLine);
      requiredWhenTouched(path.seller.district);
      requiredWhenTouched(path.seller.city);

      const online = () => this.online();
      requiredWhen(path.laborSharePercent, online, 'required');
      requiredWhen(path.onlineItemName, online, 'required');
      // An invoice line's room, as the server's validator holds it.
      maxLength(path.onlineItemName, 100);
      requiredWhen(path.seller.webAddress, online, 'required');
      requiredWhen(path.carrier.title, online, 'required');
      requiredWhen(path.carrier.taxNumber, online, 'required');
    },
    {
      submission: {
        action: async (field) => {
          const { laborSharePercent, onlineItemName, seller, carrier } = this.ruleDraft();
          const command: UpdateInvoicingSettingsCommand = {
            laborSharePercent,
            onlineItemName,
            seller: {
              ...seller,
              phone: orNull(seller.phone),
              email: orNull(seller.email),
              webAddress: orNull(seller.webAddress),
            },
            carrier: { title: orNull(carrier.title), taxNumber: orNull(carrier.taxNumber) },
          };

          const sent = await submitForBody(field, (o) =>
            this.api.updateInvoicingSettings(command, o),
          );
          if (sent.failure) return sent.failure;

          this.keep(sent.body);
          this.toast.success(this.t('invoicing.rule.saved'));
          return undefined;
        },
      },
    },
  );

  /** The seller's boxes, in the order the invoice prints them. The site is an online order's invoice's. */
  private readonly sellerFields: readonly PartyField[] = [
    {
      id: 'sellerTitle',
      label: 'invoicing.seller.name',
      field: this.ruleForm.seller.title,
      wide: true,
    },
    {
      id: 'sellerTaxNumber',
      label: 'invoicing.seller.taxNumber',
      field: this.ruleForm.seller.taxNumber,
      inputmode: 'numeric',
    },
    {
      id: 'sellerTaxOffice',
      label: 'invoicing.seller.taxOffice',
      field: this.ruleForm.seller.taxOffice,
    },
    {
      id: 'sellerAddress',
      label: 'invoicing.seller.address',
      field: this.ruleForm.seller.addressLine,
      wide: true,
    },
    {
      id: 'sellerDistrict',
      label: 'invoicing.seller.district',
      field: this.ruleForm.seller.district,
    },
    {
      id: 'sellerCity',
      label: 'invoicing.seller.city',
      field: this.ruleForm.seller.city,
    },
    {
      id: 'sellerPhone',
      label: 'invoicing.seller.phone',
      field: this.ruleForm.seller.phone,
      type: 'tel',
    },
    {
      id: 'sellerEmail',
      label: 'invoicing.seller.email',
      field: this.ruleForm.seller.email,
      type: 'email',
    },
  ];

  private readonly webAddressField: PartyField = {
    id: 'sellerWeb',
    label: 'invoicing.seller.webAddress',
    field: this.ruleForm.seller.webAddress,
    type: 'url',
    placeholder: 'https://',
    wide: true,
  };

  /** The seller's boxes — and, for a tenant with online orders, its site. */
  protected readonly sellerBoxes = computed<readonly PartyField[]>(() =>
    this.online() ? [...this.sellerFields, this.webAddressField] : this.sellerFields,
  );

  /** Who carries an online order's goods: inside the ikas panel, since only those invoices name a carrier. */
  protected readonly carrierBoxes: readonly PartyField[] = [
    {
      id: 'carrierTitle',
      label: 'invoicing.carrier.name',
      field: this.ruleForm.carrier.title,
    },
    {
      id: 'carrierTaxNumber',
      label: 'invoicing.carrier.taxNumber',
      field: this.ruleForm.carrier.taxNumber,
      inputmode: 'numeric',
    },
  ];

  // ── automatic invoicing — the online orders' ─────────────────────────────

  protected readonly savingAuto = signal(false);

  protected readonly autoHelpOpen = signal(false);

  /** What the "?" beside the card's title explains, one line each. */
  protected readonly autoHelpPoints = ['when', 'which', 'late', 'refused', 'halt', 'safe'] as const;

  /**
   * The day the run starts from, picked before it is switched on — empty for the moment it is: an owner who
   * switched it off for a while picks up the orders paid meanwhile.
   */
  protected readonly autoFrom = signal<Date | null>(null);

  // Read once, as the page opens; a page left open past midnight is refused by the server's own today.
  protected readonly autoFromFirst = subDays(startOfToday(), AUTO_FROM_MAX_DAYS_BACK);
  protected readonly autoFromLast = startOfToday();

  /**
   * Switched on behind a confirm that names what starts — every paid order placed from now, or from the
   * day picked, is invoiced without anyone pressing anything. A button, not a switch: a switch flipped on
   * and then cancelled would go on showing "on" for a run that never started.
   */
  protected turnAutoOn(): void {
    const from = this.autoFrom();
    const starts = from
      ? this.t('invoicing.auto.confirm.from.day', { day: format(from, 'dd.MM.yyyy') })
      : this.t('invoicing.auto.confirm.from.now');
    this.confirm.confirmAction(
      () =>
        this.onlineApi.setInvoiceAutoIssue({ enabled: true, fromDay: formatDay(from) }).pipe(
          tap(this.keep),
          tap(() => this.autoFrom.set(null)),
        ),
      {
        header: this.t('invoicing.auto.confirm.title'),
        message: `${starts} ${this.t(`invoicing.auto.confirm.message.${this.settings()?.mode ?? 'Simulation'}`)}`,
        successMessage: this.t('invoicing.auto.on'),
        severity: this.settings()?.mode === 'PayFlexLive' ? 'warn' : 'info',
        acceptLabel: this.t('invoicing.auto.confirm.accept'),
        acceptIcon: 'pi pi-bolt',
      },
    );
  }

  /** Off at once: stopping the run takes nothing back. */
  protected async turnAutoOff(): Promise<void> {
    await runBusy(
      this.savingAuto,
      () =>
        lastValueFrom(this.onlineApi.setInvoiceAutoIssue({ enabled: false }).pipe(tap(this.keep))),
      () => this.toast.success(this.t('invoicing.auto.off')),
    );
  }
}
