import { Component, computed, inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { whatsappSupportUrl } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { CreditWalletStore } from '../credit-wallet/credit-wallet.store';

/**
 * The credit price list a jeweler actually sees.
 *
 * There was none: packages, prices and the per-image figure existed only in the SuperAdmin purchase form,
 * so the person deciding whether to buy had never seen a number. This is that comparison, and the only
 * place it lives — a price copied onto several screens is a price that will disagree with itself.
 *
 * <para>The call to action is WhatsApp, not a checkout, because there is no payment gateway: the vendor
 * takes payment out of band and mints the lot by hand in the AI+ tab. The package is named IN the message
 * so that conversation starts already knowing what was asked for. Showing prices without a door would be
 * worse than showing nothing — it manufactures intent and then strands it.</para>
 */
@Component({
  selector: 'app-credit-packages',
  // A custom element is inline until told otherwise, and the wallet page puts a rule and padding on its
  // direct children — both of which an inline box renders wrong.
  host: { class: 'block' },
  imports: [Card, ButtonDirective],
  templateUrl: './credit-packages.html',
})
export class CreditPackages {
  private readonly creditWallet = inject(CreditWalletStore);
  protected readonly t = injectT();

  /**
   * The tiers as rendered: saving against the entry tier, and which one to badge.
   *
   * <para>Unit price (`effectivePricePerCredit`, server-rounded) is used here and deliberately NOT
   * rendered. It is the sharpest way to find the step with the real discount, which is exactly what the
   * badge needs — but on the card it would be the third phrasing of one division, and the one that
   * invites a jeweler to weigh a jewelry render against a generic image generator at half a cent.</para>
   *
   * <para>The badge is DERIVED, not a flag on a row. The ladder is deliberately kinked — one step buys a
   * far bigger unit-price drop than the others — and the badged tier is simply the step with the largest
   * drop from the tier before it. Hardcoding an index would survive exactly until the next repricing and
   * then quietly recommend the wrong package.</para>
   *
   * <para>Savings are quoted against the entry tier rather than the previous one: "29% cheaper" only means
   * something against a fixed reference, and the entry price is the one every reader has already seen.</para>
   */
  protected readonly tiers = computed(() => {
    const sorted = [...this.creditWallet.packages()].sort((a, b) => a.credits - b.credits);
    const entry = sorted[0];
    if (!entry) return [];

    const entryUnit = entry.effectivePricePerCredit;

    let badgedIndex = -1;
    let biggestDrop = 0;
    for (let i = 1; i < sorted.length; i++) {
      const drop = sorted[i - 1].effectivePricePerCredit - sorted[i].effectivePricePerCredit;
      if (drop > biggestDrop) {
        biggestDrop = drop;
        badgedIndex = i;
      }
    }

    return sorted.map((p, index) => ({
      name: p.name,
      credits: p.credits,
      price: p.price,
      validityDays: p.validityDays,
      // Whole percent: a jeweler compares "29%" against "20%", and a decimal there reads as false precision.
      savingPercent:
        entryUnit === 0 ? 0 : Math.round((1 - p.effectivePricePerCredit / entryUnit) * 100),
      badged: index === badgedIndex,
      requestUrl: whatsappSupportUrl(
        this.t('aiStudioCredits.whatsappRequest', {
          package: p.name,
          credits: p.credits,
          price: this.money(p.price),
        }),
      ),
    }));
  });

  /** Prices are stored and quoted in USD (`CreditPackage.Price`). Whole dollars — every tier is one. */
  protected money(value: number): string {
    return `$${value.toFixed(0)}`;
  }
}
