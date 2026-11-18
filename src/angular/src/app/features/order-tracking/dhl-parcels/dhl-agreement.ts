import { NgTemplateOutlet } from '@angular/common';
import { booleanAttribute, Component, computed, input } from '@angular/core';
import type { DhlSuggestionDto, NameAgreement } from '@core/api/models';
import { injectT } from '@core/i18n';
import { Tag } from 'primeng/tag';
import type { TagSeverity } from 'primeng/types/tag';
import { CARRIER_TAG_PT } from '../dhl-labels';
import { injectMoney, orderAmountText } from './dhl-orders';

const NAME_SEVERITY = {
  Same: 'success',
  Partial: 'warn',
  Near: 'warn',
  Different: 'danger',
} as const satisfies Record<NameAgreement, TagSeverity>;

/** The rules of the automatic match, in the order they are drawn. */
type AgreementField = 'name' | 'city' | 'amount';

const SEVERITY_ICON = {
  success: 'pi pi-check',
  warn: 'pi pi-minus',
  danger: 'pi pi-times',
} as const satisfies Partial<Record<TagSeverity, string>>;

interface AgreementTag {
  field: AgreementField;
  text: string;
  hint: string;
  severity: TagSeverity;
  icon: string;
}

/**
 * What an offer shares with the parcel, in two lines of the same shape for every offer: first who the order is for —
 * its name and its province — then what it costs, with a note when a person marked it shipped by hand and, in the list, when other offers are just
 * as good. One tag for each
 * rule the automatic match asks for, saying what the order has, with an icon and a colour for how that reads against
 * DHL (✓ the same, − some of it, ✗ different); the field and the verdict in words are its tooltip and its label for a
 * screen reader. DHL's own name and province are in the parcel's row beside it; an amount that differs names DHL's
 * figure, because the person deciding needs the gap, not a cross.
 */
@Component({
  selector: 'app-dhl-agreement',
  imports: [Tag, NgTemplateOutlet],
  host: { class: 'flex min-w-0 flex-col items-start gap-1' },
  template: `
    <span class="flex flex-wrap gap-1">
      @for (tag of who(); track tag.field) {
        <ng-container [ngTemplateOutlet]="chip" [ngTemplateOutletContext]="{ $implicit: tag }" />
      }
    </span>
    <span class="flex flex-wrap gap-1">
      <ng-container [ngTemplateOutlet]="chip" [ngTemplateOutletContext]="{ $implicit: amount() }" />
      @if (byHand()) {
        <p-tag
          severity="secondary"
          icon="pi pi-info-circle"
          [value]="t('orderTracking.dhl.shippedByHand')"
          [pt]="tagPt"
        />
      }
      @if (rivalsNote() && suggestion().rivals > 0) {
        <p-tag
          severity="warn"
          icon="pi pi-exclamation-triangle"
          [value]="t('orderTracking.dhl.rivals', { count: suggestion().rivals })"
          [pt]="tagPt"
          [attr.title]="t('orderTracking.dhl.rivalsHint')"
        />
      }
    </span>

    <ng-template #chip let-tag>
      <p-tag
        [value]="tag.text"
        [severity]="tag.severity"
        [icon]="tag.icon"
        [pt]="tagPt"
        [attr.title]="tag.hint"
        [attr.aria-label]="tag.hint + ': ' + tag.text"
      />
    </ng-template>
  `,
})
export class DhlAgreement {
  protected readonly t = injectT();
  protected readonly tagPt = CARRIER_TAG_PT.wrap;
  private readonly money = injectMoney();

  readonly suggestion = input.required<DhlSuggestionDto>();
  /** What DHL collected at the door for the parcel. */
  readonly doorAmount = input.required<number>();
  /**
   * Whether to say that other offers are just as good ({@link DhlSuggestionDto.rivals}): the list does, for the one offer
   * it shows; the sheet lists all of them, and each one saying so would only repeat it.
   */
  readonly rivalsNote = input(false, { transform: booleanAttribute });

  /** Whether a person marked one of the offered orders shipped by hand: its parcel is not DHL's yet. */
  protected readonly byHand = computed(() => this.suggestion().orders.some((o) => o.shippedByHand));

  private hint(field: AgreementField, verdict: string): string {
    return `${this.t(`orderTracking.dhl.agree.field.${field}`)}: ${verdict}`;
  }

  /** Who the order is for: its name and its province. */
  protected readonly who = computed((): AgreementTag[] => {
    const offer = this.suggestion();
    const [first] = offer.orders;
    const nameSeverity = NAME_SEVERITY[offer.name];
    const citySeverity = offer.cityAgrees ? 'success' : 'danger';
    return [
      {
        field: 'name',
        text: first?.customerName ?? '',
        hint: this.hint('name', this.t(`orderTracking.dhl.agree.name.${offer.name}`)),
        severity: nameSeverity,
        icon: SEVERITY_ICON[nameSeverity],
      },
      {
        field: 'city',
        text: first?.city ?? '',
        hint: this.hint(
          'city',
          this.t(
            offer.cityAgrees ? 'orderTracking.dhl.agree.same' : 'orderTracking.dhl.agree.different',
          ),
        ),
        severity: citySeverity,
        icon: SEVERITY_ICON[citySeverity],
      },
    ];
  });

  /** What the order costs at the door, against DHL's figure. */
  protected readonly amount = computed((): AgreementTag => {
    const offer = this.suggestion();
    const severity = offer.amountAgrees ? 'success' : 'danger';
    // Several orders of one customer in one box add up to DHL's figure: each one's, then the sum.
    const figures = offer.orders.map((o) => orderAmountText(o, this.t, this.money)).join(' + ');
    const ours =
      offer.orders.length > 1 ? `${figures} = ${this.money(offer.ordersAmount)}` : figures;
    return {
      field: 'amount',
      text: offer.amountAgrees
        ? ours
        : this.t('orderTracking.dhl.agree.amountNo', { ours, dhl: this.money(this.doorAmount()) }),
      hint: this.hint(
        'amount',
        this.t(
          offer.amountAgrees ? 'orderTracking.dhl.agree.same' : 'orderTracking.dhl.agree.different',
        ),
      ),
      severity,
      icon: SEVERITY_ICON[severity],
    };
  });
}
