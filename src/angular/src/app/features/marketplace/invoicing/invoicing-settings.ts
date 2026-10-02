import { DatePipe } from '@angular/common';
import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, type FieldTree } from '@angular/forms/signals';
import { FormsModule } from '@angular/forms';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  InvoiceCarrierDto,
  InvoiceSellerDto,
  InvoicingMode,
  InvoicingSettingsDto,
  UpdateInvoicingSettingsCommand,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper, runBusy, STICKY_CARD_FOOTER, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { LoadError, PageHeader } from '@shared/ui';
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

/** The seller as its text boxes hold it: the optional phone and e-mail empty rather than null. */
type SellerDraft = Omit<InvoiceSellerDto, 'phone' | 'email'> & { phone: string; email: string };

/** The rule, the seller and the carrier as the form edits them — the percent empty until the owner sets it. */
interface RuleDraft {
  laborSharePercent: number | null;
  seller: SellerDraft;
  carrier: InvoiceCarrierDto;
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

/**
 * Fatura Ayarları — how the shop invoices its online orders. The owner's alone.
 *
 * <p>Four things, each saved on its own: <b>where invoices go</b> (the demo, PayFlex's test environment,
 * live — the last locked unless this server issues real invoices), <b>the rule</b> with the seller and
 * the carrier every invoice names, <b>the PayFlex account</b>, and <b>automatic invoicing</b>.</p>
 *
 * <p>Every change answers with the settings as they now are, and the screen takes them as its own: what
 * the server kept is what is shown, never what was typed at it.</p>
 */
@Component({
  selector: 'app-invoicing-settings',
  imports: [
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
  private readonly api = inject(MarketplaceInvoicingService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);
  protected readonly stickyFooter = STICKY_CARD_FOOTER;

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
      { value: 'Simulation', label: this.t('marketplace.invoicing.mode.Simulation'), disabled: false },
      {
        value: 'PayFlexTest',
        label: this.t('marketplace.invoicing.mode.PayFlexTest'),
        disabled: account !== 'Test',
      },
      {
        value: 'PayFlexLive',
        label: this.t('marketplace.invoicing.mode.PayFlexLive'),
        disabled: !settings?.liveAllowed || account !== 'Live',
      },
    ];
  });

  /** The control's value: moved at once, put back if the owner thinks again or the server refuses. */
  protected readonly mode = linkedSignal<InvoicingMode>(() => this.settings()?.mode ?? 'Simulation');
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
      header: this.t('marketplace.invoicing.mode.autoOff.title'),
      message: this.t('marketplace.invoicing.mode.autoOff.message'),
      successMessage: this.t(`marketplace.invoicing.mode.changed.${mode}`),
      severity: 'warn',
      acceptLabel: this.t('marketplace.invoicing.mode.autoOff.accept'),
      acceptIcon: 'pi pi-arrow-right-arrow-left',
      onDismiss: () => this.mode.set(previous),
    });
  }

  private async applyMode(mode: InvoicingMode, previous: InvoicingMode): Promise<void> {
    const applied = await runBusy(
      this.changingMode,
      () => lastValueFrom(this.api.changeInvoicingMode({ mode }).pipe(tap(this.keep))),
      () => this.toast.success(this.t(`marketplace.invoicing.mode.changed.${mode}`)),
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
      // Mirrors `UpdateInvoicingSettingsCommandValidator`: every field the invoice prints is required;
      // the share's bounds, the tax numbers' digits and the web address's shape are the server's to police.
      requiredWhenTouched(path.laborSharePercent);
      requiredWhenTouched(path.seller.title);
      requiredWhenTouched(path.seller.taxNumber);
      requiredWhenTouched(path.seller.taxOffice);
      requiredWhenTouched(path.seller.addressLine);
      requiredWhenTouched(path.seller.district);
      requiredWhenTouched(path.seller.city);
      requiredWhenTouched(path.seller.webAddress);
      requiredWhenTouched(path.carrier.title);
      requiredWhenTouched(path.carrier.taxNumber);
    },
    {
      submission: {
        action: async (field) => {
          const { laborSharePercent, seller, carrier } = this.ruleDraft();
          const command: UpdateInvoicingSettingsCommand = {
            laborSharePercent: laborSharePercent ?? 0,
            seller: {
              ...seller,
              phone: seller.phone.trim() || null,
              email: seller.email.trim() || null,
            },
            carrier,
          };

          const failure = await submitToApi(field, (o) =>
            this.api.updateInvoicingSettings(command, o).pipe(tap(this.keep)),
          );
          if (failure) return failure;

          this.toast.success(this.t('marketplace.invoicing.rule.saved'));
          return undefined;
        },
      },
    },
  );

  /** The seller and the carrier, each box in the order the invoice prints it. */
  protected readonly parties: readonly Party[] = [
    {
      id: 'invoicing-seller',
      title: 'marketplace.invoicing.seller.title',
      fields: [
        {
          id: 'sellerTitle',
          label: 'marketplace.invoicing.seller.name',
          field: this.ruleForm.seller.title,
          wide: true,
        },
        {
          id: 'sellerTaxNumber',
          label: 'marketplace.invoicing.seller.taxNumber',
          field: this.ruleForm.seller.taxNumber,
          inputmode: 'numeric',
        },
        {
          id: 'sellerTaxOffice',
          label: 'marketplace.invoicing.seller.taxOffice',
          field: this.ruleForm.seller.taxOffice,
        },
        {
          id: 'sellerAddress',
          label: 'marketplace.invoicing.seller.address',
          field: this.ruleForm.seller.addressLine,
          wide: true,
        },
        {
          id: 'sellerDistrict',
          label: 'marketplace.invoicing.seller.district',
          field: this.ruleForm.seller.district,
        },
        {
          id: 'sellerCity',
          label: 'marketplace.invoicing.seller.city',
          field: this.ruleForm.seller.city,
        },
        {
          id: 'sellerPhone',
          label: 'marketplace.invoicing.seller.phone',
          field: this.ruleForm.seller.phone,
          type: 'tel',
        },
        {
          id: 'sellerEmail',
          label: 'marketplace.invoicing.seller.email',
          field: this.ruleForm.seller.email,
          type: 'email',
        },
        {
          id: 'sellerWeb',
          label: 'marketplace.invoicing.seller.webAddress',
          field: this.ruleForm.seller.webAddress,
          type: 'url',
          placeholder: 'https://',
          wide: true,
        },
      ],
    },
    {
      id: 'invoicing-carrier',
      title: 'marketplace.invoicing.carrier.title',
      hint: 'marketplace.invoicing.carrier.hint',
      fields: [
        {
          id: 'carrierTitle',
          label: 'marketplace.invoicing.carrier.name',
          field: this.ruleForm.carrier.title,
        },
        {
          id: 'carrierTaxNumber',
          label: 'marketplace.invoicing.carrier.taxNumber',
          field: this.ruleForm.carrier.taxNumber,
          inputmode: 'numeric',
        },
      ],
    },
  ];

  // ── the PayFlex account ──────────────────────────────────────────────────

  protected readonly accountOpen = signal(false);

  protected removeAccount(): void {
    this.confirm.confirmAction(() => this.api.removePayFlexAccount().pipe(tap(this.keep)), {
      header: this.t('marketplace.invoicing.payflex.remove.title'),
      message: this.t('marketplace.invoicing.payflex.remove.message'),
      successMessage: this.t('marketplace.invoicing.payflex.remove.success'),
      severity: 'error',
      acceptLabel: this.t('common.remove'),
      acceptIcon: 'pi pi-times-circle',
      acceptSeverity: 'danger',
    });
  }

  protected accountSaved(settings: InvoicingSettingsDto): void {
    this.keep(settings);
  }

  // ── automatic invoicing ──────────────────────────────────────────────────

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
    if (!settings?.autoIssueEnabled || settings.autoIssueHalt || !settings.autoIssueCheckedUntil) return false;
    return Date.now() - new Date(settings.autoIssueCheckedUntil).getTime() > AUTO_STALE_AFTER_MS;
  });

  /**
   * Switched on behind a confirm that names what starts — every paid order placed from now on is invoiced
   * without anyone pressing anything. A button, not a switch: a switch flipped on and then cancelled would
   * go on showing "on" for a run that never started.
   */
  protected turnAutoOn(): void {
    this.confirm.confirmAction(() => this.api.setInvoiceAutoIssue({ enabled: true }).pipe(tap(this.keep)), {
      header: this.t('marketplace.invoicing.auto.confirm.title'),
      message: this.t(`marketplace.invoicing.auto.confirm.message.${this.settings()?.mode ?? 'Simulation'}`),
      successMessage: this.t('marketplace.invoicing.auto.on'),
      severity: this.settings()?.mode === 'PayFlexLive' ? 'warn' : 'info',
      acceptLabel: this.t('marketplace.invoicing.auto.confirm.accept'),
      acceptIcon: 'pi pi-bolt',
    });
  }

  /** Off at once: stopping the run takes nothing back. */
  protected async turnAutoOff(): Promise<void> {
    await runBusy(
      this.savingAuto,
      () => lastValueFrom(this.api.setInvoiceAutoIssue({ enabled: false }).pipe(tap(this.keep))),
      () => this.toast.success(this.t('marketplace.invoicing.auto.off')),
    );
  }
}
