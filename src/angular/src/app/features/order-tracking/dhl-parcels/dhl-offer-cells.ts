import type { DhlSuggestionDto, NameAgreement } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import type { TagSeverity } from 'primeng/types/tag';
import type { MatchCell } from './dhl-match-table';
import { orderAmountText } from './dhl-orders';

const NAME_SEVERITY = {
  Same: 'success',
  Partial: 'warn',
  Near: 'warn',
  Different: 'danger',
} as const satisfies Record<NameAgreement, TagSeverity>;

const SEVERITY_ICON = {
  success: 'pi pi-check',
  warn: 'pi pi-minus',
  danger: 'pi pi-times',
} as const satisfies Partial<Record<TagSeverity, string>>;

/** The rules of the automatic match, each as the cell of its own column. */
export interface OfferCells {
  name: MatchCell;
  city: MatchCell;
  amount: MatchCell;
}

/**
 * What an offer shares with the parcel, one cell for each rule the automatic match asks for: the name, the province and
 * the amount. Each says what the order has, with an icon and a colour for how that reads against DHL (✓ the same, − some
 * of it, ✗ different); the field and the verdict in words are its hint. An amount that differs names DHL's figure,
 * because the person deciding needs the gap, not a cross.
 */
export function offerCells(
  offer: DhlSuggestionDto,
  doorAmount: number,
  t: TranslateFn,
  money: (amount: number) => string,
): OfferCells {
  const [first] = offer.orders;
  const hint = (field: 'name' | 'city' | 'amount', verdict: string) =>
    `${t(`orderTracking.dhl.agree.field.${field}`)}: ${verdict}`;
  const same = (agrees: boolean) =>
    t(agrees ? 'orderTracking.dhl.agree.same' : 'orderTracking.dhl.agree.different');

  const nameSeverity = NAME_SEVERITY[offer.name];
  const citySeverity = offer.cityAgrees ? 'success' : 'danger';
  const amountSeverity = offer.amountAgrees ? 'success' : 'danger';

  // Several orders of one customer in one box add up to DHL's figure: each one's, then the sum.
  const figures = offer.orders.map((o) => orderAmountText(o, t, money)).join(' + ');
  const ours = offer.orders.length > 1 ? `${figures} = ${money(offer.ordersAmount)}` : figures;

  return {
    name: {
      text: first?.customerName ?? '',
      hint: hint('name', t(`orderTracking.dhl.agree.name.${offer.name}`)),
      severity: nameSeverity,
      icon: SEVERITY_ICON[nameSeverity],
    },
    city: {
      text: first?.city ?? '',
      hint: hint('city', same(offer.cityAgrees)),
      severity: citySeverity,
      icon: SEVERITY_ICON[citySeverity],
    },
    amount: {
      text: offer.amountAgrees
        ? ours
        : t('orderTracking.dhl.agree.amountNo', { ours, dhl: money(doorAmount) }),
      hint: hint('amount', same(offer.amountAgrees)),
      severity: amountSeverity,
      icon: SEVERITY_ICON[amountSeverity],
    },
  };
}
