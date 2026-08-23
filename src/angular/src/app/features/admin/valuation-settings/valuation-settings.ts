import { Component, computed, inject, LOCALE_ID, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { lastValueFrom } from 'rxjs';
import type { CoinMarginDto, ScrapRateDto } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { PageHeader } from '@shared/ui';
import { getKaratFinenessMark, getKaratLabel } from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';

/**
 * The shop's margin on metal: the milyem it buys and sells scrap at, and how far outside the market
 * quote it trades each coin.
 *
 * <p><b>Why this screen exists at all.</b> A jeweler takes 22K scrap in at around 890‰, not its 916‰
 * hallmark, and that 26‰ gap is the profit on the trade. Until these are set the pricing path falls
 * back to the hallmark on both sides, which is a shop buying and selling metal at exactly what it is
 * worth — correct arithmetic, and no margin.</p>
 *
 * <p><b>Coins work the other way round.</b> Their price comes from the market, not from the gold in
 * them, so the two figures here widen the provider's spread rather than build a price. Zero is a
 * working default: the shop then trades at exactly what the market quotes. Coins no provider carries
 * — reşat and hamit — take no margin at all, because there is no quote for one to widen.</p>
 *
 * <p>The whole sheet saves at once. These numbers are a spread, and landing half an edit leaves the
 * shop trading on a pair nobody chose.</p>
 */
@Component({
  selector: 'app-valuation-settings',
  imports: [FormsModule, ButtonDirective, InputNumber, Message, Skeleton, PageHeader],
  templateUrl: './valuation-settings.html',
})
export class ValuationSettings {
  private readonly api = inject(ValuationSettingsService);
  private readonly toast = inject(ToastHelper);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getValuationSettings(),
  });

  protected readonly isLoading = computed(() => this.resource.isLoading());
  protected readonly isError = computed(() => this.resource.status() === 'error');
  protected readonly saving = signal(false);

  /**
   * The edit buffer, re-seeded whenever the server answer changes.
   *
   * Copies rather than binding the resource's own arrays: `p-inputnumber` writes through on every
   * keystroke, and mutating the resource value in place would make "discard and reload" impossible.
   */
  protected readonly scrapRates = linkedSignal<ScrapRateDto[]>(() =>
    (this.resource.value()?.scrapRates ?? []).map((r) => ({ ...r })),
  );

  protected readonly coinMargins = linkedSignal<CoinMarginDto[]>(() =>
    (this.resource.value()?.coinMargins ?? []).map((m) => ({ ...m })),
  );

  /**
   * Coins split by whether anyone quotes them.
   *
   * <p>Kept apart rather than flagged in place: a margin field beside a coin that has no quote is a
   * control that does nothing, and a jeweler who types into it has been misled. The unquoted ones get
   * a line of explanation instead of two inputs.</p>
   */
  protected readonly quotedCoins = computed(() => this.coinMargins().filter((m) => m.isQuoted));
  protected readonly unquotedCoins = computed(() => this.coinMargins().filter((m) => !m.isQuoted));

  /** Gold and silver are two trades; a shop that buys neither should not scroll past the other. */
  protected readonly goldRates = computed(() => this.scrapRates().filter((r) => !this.isSilver(r.purity)));
  protected readonly silverRates = computed(() => this.scrapRates().filter((r) => this.isSilver(r.purity)));

  /** `925` and friends are silver; everything at or under 24 is a gold karat. */
  private isSilver(purity: string): boolean {
    return Number(purity.replace('K', '')) > 24;
  }

  protected readonly karatLabel = getKaratLabel;

  /**
   * The hallmark, in milyem — 916 for 22K.
   *
   * <p>Printed beside each row so the gap the shop is taking is visible by comparison. The buying
   * figure alone says nothing: 0,890 is a good margin against 916 and a loss against 875, and the
   * jeweler should not have to remember which purity they are looking at.</p>
   */
  protected readonly hallmark = getKaratFinenessMark;

  protected coinName(code: string): string {
    return this.t(`goldCoin.${code}`);
  }

  /**
   * Sends the sheet as it stands.
   *
   * <p>`lastValueFrom`, not a resource: this is a command, and a resource would abort the write if
   * the user navigated away mid-save, leaving the server state unknown.</p>
   */
  protected async save(): Promise<void> {
    if (this.saving()) return;

    this.saving.set(true);
    try {
      await lastValueFrom(
        this.api.saveValuationSettings({
          scrapRates: this.scrapRates(),
          coinMargins: this.coinMargins(),
        }),
      );

      this.toast.success(this.t('valuationSettings.saved'));
      this.resource.reload();
    } catch {
      // The global error interceptor owns the message for a rejected save.
    } finally {
      this.saving.set(false);
    }
  }

  /** Throws away the edits and shows what the server holds. */
  protected discard(): void {
    this.resource.reload();
  }
}
