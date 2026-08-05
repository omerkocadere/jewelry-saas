import { computed, inject, Service } from '@angular/core';
import { injectT } from '@core/i18n';
import { SessionStore, SubscriptionStore } from '@core/state';
import { alertAppearance, type AlertSeverity } from '@shared/constants/alert-severity.constants';
import type { ButtonSeverity } from 'primeng/types/button';
import type { MessageSeverity } from 'primeng/types/message';

/**
 * The severities a subscription warning can take.
 *
 * The intersection is the point, not a narrowing for its own sake: the value has to be nameable
 * both to PrimeNG's `<p-message>` and to the design system's alert table, so the one field can
 * drive the component *and* pick the icon. (It resolves to 'error' | 'warn' | 'info' | 'success' —
 * PrimeNG's 'secondary'/'contrast' and the design system's 'help' carry no meaning here.)
 */
type SubscriptionSeverity = AlertSeverity & MessageSeverity;

/** How a subscription warning should look, in the vocabulary of the components that draw it. */
export interface SubscriptionAlertLook {
  /** Typed as the *button*'s union, because that is the control it drives: the banner's call to
   *  action. It was `BadgeSeverity`, which happens to be a subset and so compiled, but named a
   *  component this value never reaches. */
  severity: ButtonSeverity;
  messageSeverity: SubscriptionSeverity;
  icon: string;
}

/**
 * One row of the table in {@link SubscriptionAlert.look}.
 *
 * The icon defaults to the design system's glyph for that severity
 * (`shared/constants/alert-severity.constants`)
 * rather than being spelled out per status, so a subscription warning and a dialog of the same
 * severity cannot draw two different icons. They already did: Overdue drew `pi-exclamation-triangle`
 * where every other `warn` surface in the app draws `pi-exclamation-circle`.
 *
 * Still overridable, because one case genuinely earns it — see the Inactive branch.
 */
function lookFor(
  severity: ButtonSeverity,
  messageSeverity: SubscriptionSeverity,
  icon = alertAppearance(messageSeverity).icon,
): SubscriptionAlertLook {
  return { severity, messageSeverity, icon };
}

/** The words for a subscription warning, already localized. */
export interface SubscriptionAlertText {
  title: string;
  message: string;
}

/**
 * Turns the raw subscription state into something a view can render: a severity, an icon and
 * localized copy.
 *
 * This lived in `SubscriptionStore` — roughly half of it — which made the single authority on "may
 * this tenant edit anything" also the authority on which icon the banner draws, dragged Transloco
 * and two PrimeNG type imports into `core/state`, and meant a banner redesign edited a state file.
 *
 * It sits in `core/layout` rather than beside either view because both of its consumers —
 * `subscription-banner` and `notification-bell` — are siblings here, and the two must not drift:
 * the bell's dot colour is derived from the same severity the banner paints.
 */
@Service()
export class SubscriptionAlert {
  private readonly store = inject(SubscriptionStore);
  private readonly session = inject(SessionStore);
  private readonly t = injectT();

  /**
   * Whether the current user can act on the warning, as opposed to merely being subject to it.
   *
   * Both surfaces show the *state* to everyone — a StoreStaff on a suspended tenant is about to hit
   * refusals on every write and deserves to know why — but only a TenantAdmin gets the call to
   * action. `/payment` is built entirely from `GET subscriptions/tenant/{id}`, which the backend
   * restricts to TenantAdmin/SuperAdmin, so the "Make Payment" button was routing every other role
   * to a page that answers 403 and renders empty.
   *
   * Not a route guard on `/payment`: the 402 handler in `ApiErrorHandler` sends *every* role there
   * when a tenant lapses, so a guard bouncing them to /home would bounce them straight back on that
   * page's first request. The page itself is role-aware instead.
   */
  readonly canPay = this.session.isTenantAdmin;

  /**
   * Severity by lifecycle stage:
   * - Active (pre-expiry): info — a gentle reminder
   * - Overdue (grace period): warn — payment needed soon
   * - Suspended / Inactive: danger — access is already limited or gone
   *
   * The icons follow from the severity ({@link lookFor}); only Inactive names its own.
   */
  readonly look = computed<SubscriptionAlertLook>(() => {
    switch (this.store.status()) {
      case 'Overdue':
        return lookFor('warn', 'warn');
      case 'Suspended':
        return lookFor('danger', 'error');
      case 'Inactive':
        // The one icon override in the app: Suspended and Inactive are both `error`, and the glyph
        // is the only thing telling "read-only, still recoverable" from "access has ended".
        return lookFor('danger', 'error', 'pi pi-ban');
      // 'Active' is the pre-expiry warning, and doubles as the fallback for any status we don't
      // recognise — an unknown state should nag quietly, not shout.
      default:
        return lookFor('info', 'info');
    }
  });

  /**
   * The banner's title and body. The backend sends state, the frontend words it — that way the copy
   * follows the user's language rather than whatever locale the server happened to run in.
   */
  readonly text = computed<SubscriptionAlertText>(() => {
    const status = this.store.status();
    const days = this.store.daysRemaining();
    const isTrial = this.store.isTrial();

    switch (status) {
      case 'Active': {
        // Only worth saying anything in the last few days before renewal.
        if (days === null || days > 5) return { title: '', message: '' };

        const prefix = isTrial ? 'trialExpiring' : 'active';
        return {
          title: this.#t(`${prefix}Title`),
          message: this.#t(this.#byDays(prefix, days), { days }),
        };
      }

      case 'Overdue':
        // Inside the grace period we can say how long is left; past it we only know it has run out.
        if (days === null || days < 0) {
          return { title: this.#t('overdueTitle'), message: this.#t('overdueMessage') };
        }
        return {
          title: this.#t('overdueWithDaysTitle'),
          message: this.#t(this.#byDays('overdueWithDays', days), { days }),
        };

      case 'Suspended':
        return { title: this.#t('suspendedTitle'), message: this.#t('suspendedMessage') };

      case 'Inactive': {
        const prefix = isTrial ? 'trialExpired' : 'inactive';
        return { title: this.#t(`${prefix}Title`), message: this.#t(`${prefix}Message`) };
      }

      default:
        return { title: '', message: '' };
    }
  });

  /** Every key in this view model is under the same namespace, so it is spelled once. */
  #t(key: string, params?: Record<string, unknown>): string {
    return this.t(`subscription.banner.${key}`, params);
  }

  /**
   * Picks the plural form. Turkish has no plural agreement here, but "today" and "tomorrow" read as
   * wrong when rendered as "in 0 days" / "in 1 days", so the count still selects three variants.
   */
  #byDays(prefix: string, days: number): string {
    if (days === 0) return `${prefix}TodayMessage`;
    if (days === 1) return `${prefix}OneDayMessage`;
    return `${prefix}Message`;
  }
}
