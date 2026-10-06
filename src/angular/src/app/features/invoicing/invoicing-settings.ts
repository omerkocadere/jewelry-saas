import { DatePipe } from '@angular/common';
import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form, maxLength, type FieldTree } from '@angular/forms/signals';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  InvoicingMode,
  InvoicingSettingsDto,
  UpdateInvoicingSettingsCommand,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, runBusy, STICKY_CARD_FOOTER, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM, requiredWhen, requiredWhenTouched, submitToApi } from '@shared/forms';
import { laborShareBounds } from '@shared/invoicing/labor-share';
import { LoadError, PageHeader } from '@shared/ui';
import { AccordionModule } from 'primeng/accordion';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom, tap } from 'rxjs';
import { PayFlexAccountDialog } from './payflex-account-dialog/payflex-account-dialog';

/** Three missed turns of the five-minute run, and the owner is told it is not running. */
const AUTO_STALE_AFTER_MS = 15 * 60_000;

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

/** The seller or the carrier: a section of the form, its heading and its boxes. */
interface Party {
  readonly id: string;
  readonly title: string;
  readonly hint?: string;
  readonly fields: readonly PartyField[];
}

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
 * Fatura Ayarları — how the shop invoices what it sells, at the counter and online. The owner's alone.
 *
 * <p>Four things, each saved on its own: <b>where invoices go</b> (the demo, PayFlex's test environment,
 * live — the last locked unless this server issues real invoices), <b>the rule</b> with the seller every
 * invoice names, <b>the PayFlex account</b>, and — for a shop with online orders — <b>automatic
 * invoicing</b>.</p>
 *
 * <p><b>What only an online order's invoice needs is asked only of a shop that has online orders</b>: the
 * web address, the carrier, the workmanship share as a must, the internet-sale prefix, the automatic run.
 * A counter-only shop is shown none of them — it has no site and ships nothing — and one with only the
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
    DatePipe,
    FloatLabel,
    FormsModule,
    InputNumber,
    InputText,
    LoadError,
    Message,
    PageHeader,
    PayFlexAccountDialog,
    SelectButton,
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

  /** The shop takes online orders: their invoices name a site and a carrier, and may be issued by a run. */
  protected readonly online = computed(() => this.session.canUseModule('Marketplace'));

  /**
   * The ikas section is folded: most shops never touch it. It opens by itself while the product name
   * is still empty, because a required box hidden inside a folded panel would refuse the save with
   * no error in sight. Re-derived only when the saved name changes, never while it is typed.
   */
  protected readonly onlineOpen = linkedSignal<string | null>(() =>
    this.online() && !this.settings()?.onlineItemName ? 'online' : null,
  );

  /** The shop sells at the counter: its fişler are invoiced from here too. */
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

  // ── where invoices go ────────────────────────────────────────────────────

  /**
   * The three modes. A PayFlex one is open only with an account for its environment — the server would
   * refuse it otherwise — and live only where this server issues real invoices.
   */
  protected readonly modeOptions = computed(() => {
    const settings = this.settings();
    const account = settings?.payFlexAccount?.environment;
    return [
      { value: 'Simulation', label: this.t('invoicing.mode.Simulation'), disabled: false },
      {
        value: 'PayFlexTest',
        label: this.t('invoicing.mode.PayFlexTest'),
        disabled: account !== 'Test',
      },
      {
        value: 'PayFlexLive',
        label: this.t('invoicing.mode.PayFlexLive'),
        disabled: !settings?.liveAllowed || account !== 'Live',
      },
    ];
  });

  /** The control's value: moved at once, put back if the owner thinks again or the server refuses. */
  protected readonly mode = linkedSignal<InvoicingMode>(
    () => this.settings()?.mode ?? 'Simulation',
  );
  protected readonly changingMode = signal(false);

  /**
   * At once — unless automatic invoicing is on, which a new mode switches off: that is asked first, or
   * the shop's orders would quietly stop being invoiced.
   */
  protected changeMode(mode: InvoicingMode): void {
    const settings = this.settings();
    if (!settings || mode === settings.mode) return;

    const previous = settings.mode;
    this.mode.set(mode);
    if (!settings.autoIssueEnabled) {
      void this.applyMode(mode, previous);
      return;
    }

    this.confirm.confirmAction(() => this.api.changeInvoicingMode({ mode }).pipe(tap(this.keep)), {
      header: this.t('invoicing.mode.autoOff.title'),
      message: this.t('invoicing.mode.autoOff.message'),
      successMessage: this.t(`invoicing.mode.changed.${mode}`),
      severity: 'warn',
      acceptLabel: this.t('invoicing.mode.autoOff.accept'),
      acceptIcon: 'pi pi-arrow-right-arrow-left',
      onDismiss: () => this.mode.set(previous),
    });
  }

  private async applyMode(mode: InvoicingMode, previous: InvoicingMode): Promise<void> {
    const applied = await runBusy(
      this.changingMode,
      () => lastValueFrom(this.api.changeInvoicingMode({ mode }).pipe(tap(this.keep))),
      () => this.toast.success(this.t(`invoicing.mode.changed.${mode}`)),
    );
    // Refused, and reported by the global interceptor: the control goes back to what the shop still has.
    if (!applied) this.mode.set(previous);
  }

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
      // What every invoice prints is required of every shop, as `UpdateInvoicingSettingsCommandValidator`
      // requires it. What only an online order's invoice needs, the server leaves open — a counter-only
      // shop has none of it — and is required here of a shop that takes online orders. The tax numbers'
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

          const failure = await submitToApi(field, (o) =>
            this.api.updateInvoicingSettings(command, o).pipe(tap(this.keep)),
          );
          if (failure) return failure;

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

  private readonly carrier: Party = {
    id: 'invoicing-carrier',
    title: 'invoicing.carrier.title',
    hint: 'invoicing.carrier.hint',
    fields: [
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
    ],
  };

  /** The seller — and, for a shop with online orders, its site and the carrier that ships them. */
  protected readonly parties = computed<readonly Party[]>(() => {
    const online = this.online();
    const seller: Party = {
      id: 'invoicing-seller',
      title: 'invoicing.seller.title',
      fields: online ? [...this.sellerFields, this.webAddressField] : this.sellerFields,
    };
    return online ? [seller, this.carrier] : [seller];
  });

  // ── the PayFlex account ──────────────────────────────────────────────────

  protected readonly accountOpen = signal(false);

  /**
   * The ways the shop sells that the saved account cannot number an e-Arşiv for. The server takes an
   * account with one e-Arşiv prefix — a shop may only invoice one way through PayFlex — so a shop that
   * sells both ways can save one that leaves the other unable to issue. Said here, to the owner: at the
   * counter it is a stock officer who would meet the refusal, and they cannot change the account.
   */
  protected readonly unnumbered = computed<readonly ('counter' | 'online')[]>(() => {
    const account = this.settings()?.payFlexAccount;
    if (!account) return [];

    return [
      ...(this.counter() && !account.counterEArchivePrefix ? (['counter'] as const) : []),
      ...(this.online() && !account.onlineEArchivePrefix ? (['online'] as const) : []),
    ];
  });

  protected removeAccount(): void {
    this.confirm.confirmAction(() => this.api.removePayFlexAccount().pipe(tap(this.keep)), {
      header: this.t('invoicing.payflex.remove.title'),
      message: this.t('invoicing.payflex.remove.message'),
      successMessage: this.t('invoicing.payflex.remove.success'),
      severity: 'error',
      acceptLabel: this.t('common.remove'),
      acceptIcon: 'pi pi-times-circle',
      acceptSeverity: 'danger',
    });
  }

  protected accountSaved(settings: InvoicingSettingsDto): void {
    this.keep(settings);
  }

  // ── automatic invoicing — the online orders' ─────────────────────────────

  protected readonly savingAuto = signal(false);

  protected readonly autoHelpOpen = signal(false);

  /** What the "?" beside the card's title explains, one line each. */
  protected readonly autoHelpPoints = ['when', 'which', 'late', 'refused', 'halt', 'safe'] as const;

  /**
   * The run has not got past a moment for longer than three of its turns take — while it is on and not
   * halted, something keeps it from running. Judged when the settings load: a page left open is
   * reloaded by its owner, not on a timer.
   */
  protected readonly autoStale = computed(() => {
    const settings = this.settings();
    if (!settings?.autoIssueEnabled || settings.autoIssueHalt || !settings.autoIssueCheckedUntil)
      return false;
    return Date.now() - new Date(settings.autoIssueCheckedUntil).getTime() > AUTO_STALE_AFTER_MS;
  });

  /**
   * Switched on behind a confirm that names what starts — every paid order placed from now on is invoiced
   * without anyone pressing anything. A button, not a switch: a switch flipped on and then cancelled would
   * go on showing "on" for a run that never started.
   */
  protected turnAutoOn(): void {
    this.confirm.confirmAction(
      () => this.onlineApi.setInvoiceAutoIssue({ enabled: true }).pipe(tap(this.keep)),
      {
        header: this.t('invoicing.auto.confirm.title'),
        message: this.t(`invoicing.auto.confirm.message.${this.settings()?.mode ?? 'Simulation'}`),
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
