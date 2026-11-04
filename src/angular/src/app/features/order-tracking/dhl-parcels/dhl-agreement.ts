import { Component, computed, input } from '@angular/core';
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
export type AgreementField = 'name' | 'city' | 'amount';

const SEVERITY_ICON = {
  success: 'pi pi-check',
  warn: 'pi pi-minus',
  danger: 'pi pi-times',
} as const satisfies Partial<Record<TagSeverity, string>>;

/**
 * What an offer shares with the parcel, three tags in a fixed order — the name, the province, the amount — one for each
 * rule the automatic match asks for. Each says what the order has, with an icon and a colour for how that reads against
 * DHL (✓ the same, − some of it, ✗ different); the field and the verdict in words are its tooltip and its label for a
 * screen reader. DHL's own name and province are in the parcel's row beside it; an amount that differs names DHL's
 * figure, because the person deciding needs the gap, not a cross. It draws no box of its own: the tags sit in the line
 * of whoever holds it, or — asked for one rule with {@link only} — in a cell of their own, so that down the rows the
 * names, the provinces and the amounts each stand under the last.
 */
@Component({
  selector: 'app-dhl-agreement',
  imports: [Tag],
  host: { class: 'contents' },
  template: `
    @for (row of shown(); track row.field) {
      <p-tag
        [value]="row.text"
        [severity]="row.severity"
        [icon]="row.icon"
        [pt]="tagPt"
        [attr.title]="row.hint"
        [attr.aria-label]="row.hint + ': ' + row.text"
      />
    }
  `,
})
export class DhlAgreement {
  protected readonly t = injectT();
  protected readonly tagPt = CARRIER_TAG_PT.wrap;
  private readonly money = injectMoney();

  readonly suggestion = input.required<DhlSuggestionDto>();
  /** One rule's tag only — the desk table places the name over the province and the amount beside; none draws all three in a line. */
  readonly only = input<AgreementField>();
  /** What DHL collected at the door for the parcel. */
  readonly doorAmount = input.required<number>();

  protected readonly shown = computed(() => {
    const only = this.only();
    return only ? this.rows().filter((row) => row.field === only) : this.rows();
  });

  private readonly rows = computed(() => {
    const offer = this.suggestion();
    const [first] = offer.orders;
    const nameSeverity = NAME_SEVERITY[offer.name];
    const citySeverity = offer.cityAgrees ? 'success' : 'danger';
    const amountSeverity = offer.amountAgrees ? 'success' : 'danger';
    // Several orders of one customer in one box add up to DHL's figure: each one's, then the sum.
    const figures = offer.orders.map((o) => orderAmountText(o, this.t, this.money)).join(' + ');
    const ours =
      offer.orders.length > 1 ? `${figures} = ${this.money(offer.ordersAmount)}` : figures;
    const same = this.t('orderTracking.dhl.agree.same');
    const different = this.t('orderTracking.dhl.agree.different');
    const hint = (field: AgreementField, verdict: string) =>
      `${this.t(`orderTracking.dhl.agree.field.${field}`)}: ${verdict}`;
    return [
      {
        field: 'name',
        text: first?.customerName ?? '',
        hint: hint('name', this.t(`orderTracking.dhl.agree.name.${offer.name}`)),
        severity: nameSeverity,
        icon: SEVERITY_ICON[nameSeverity],
      },
      {
        field: 'city',
        text: first?.city ?? '',
        hint: hint('city', offer.cityAgrees ? same : different),
        severity: citySeverity,
        icon: SEVERITY_ICON[citySeverity],
      },
      {
        field: 'amount',
        text: offer.amountAgrees
          ? ours
          : this.t('orderTracking.dhl.agree.amountNo', {
              ours,
              dhl: this.money(this.doorAmount()),
            }),
        hint: hint('amount', offer.amountAgrees ? same : different),
        severity: amountSeverity,
        icon: SEVERITY_ICON[amountSeverity],
      },
    ] satisfies {
      field: AgreementField;
      text: string;
      hint: string;
      severity: TagSeverity;
      icon: string;
    }[];
  });
}
