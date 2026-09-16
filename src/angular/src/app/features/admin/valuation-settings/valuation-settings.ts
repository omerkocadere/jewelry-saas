import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { Karat, ScrapRateDto } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { getKaratFinenessMark, getKaratLabel } from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom } from 'rxjs';

/** Which of a scrap row's three milyem a box writes. */
type ScrapFinenessSide = 'buy' | 'sell' | 'pure';

/**
 * The shop's margin on metal: the milyem it buys and sells scrap at.
 *
 * <p><b>Why this screen exists at all.</b> A jeweler takes 22K scrap in at around 890‰, not its 916‰
 * hallmark, and that 26‰ gap is the profit on the trade. Until these are set the pricing path falls
 * back to the hallmark on every figure, which is a shop buying and selling metal at exactly what it is
 * worth — correct arithmetic, and no margin.</p>
 *
 * <p><b>Three figures per hallmark, not two.</b> Alış and satış are prices; the has milyemi is what the
 * metal <i>is</i>, and it decides the drawer's has total and a fiş's profit on its own. A shop buying
 * 22K at 0,890 and booking it at 0,900 has written a milyem of profit the moment the metal crossed
 * the counter — which is the sentence printed over the sheet.</p>
 *
 * <p>Sarrafiye has its own screen: a coin is priced from the shop's has multipliers rather than from a
 * milyem on a weight, so the two sheets have nothing in common but the has rate they multiply.</p>
 *
 * <p>The whole sheet saves at once. These numbers are a spread, and landing half an edit leaves the
 * shop trading on a pair nobody chose.</p>
 */
@Component({
  selector: 'app-valuation-settings',
  imports: [
    ButtonDirective,
    FormsModule,
    GuideDrawer,
    InputNumber,
    LoadError,
    Message,
    PageHeader,
    Skeleton,
    Card,
  ],
  templateUrl: './valuation-settings.html',
})
export class ValuationSettings {
  private readonly api = inject(ValuationSettingsService);
  private readonly toast = inject(ToastHelper);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getValuationSettings(suppressErrors()),
  });

  /**
   * The server's answer, or nothing while it loads or after it fails.
   *
   * Through `valueOr` rather than `resource.value()?.…`: an errored resource throws from `value()`,
   * so the optional chain never runs. These two feed `linkedSignal`s that re-run on every reload,
   * which is exactly when a failure arrives — and the throw would land in change detection and take
   * the page down instead of showing the error panel `isError` is here for.
   */
  private readonly settings = valueOr(this.resource, undefined);

  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }
  protected readonly saving = signal(false);

  /**
   * The edit buffer, re-seeded whenever the server answer changes.
   *
   * Copies rather than binding the resource's own arrays: `p-inputnumber` writes through on every
   * keystroke, and mutating the resource value in place would make "discard and reload" impossible.
   */
  protected readonly scrapRates = linkedSignal<ScrapRateDto[]>(() =>
    (this.settings()?.scrapRates ?? []).map((r) => ({ ...r })),
  );

  protected readonly karatLabel = getKaratLabel;

  /**
   * The hallmark, in milyem — 916 for 22K.
   *
   * <p>Printed beside each row so the gap the shop is taking is visible by comparison. The buying
   * figure alone says nothing: 0,890 is a good margin against 916 and a loss against 875, and the
   * jeweler should not have to remember which purity they are looking at.</p>
   */
  protected readonly hallmark = getKaratFinenessMark;

  /**
   * Writes one fineness back through the signal, replacing the row rather than mutating it.
   *
   * <p><b>Why not `[(ngModel)]` straight onto the row.</b> A banana box here writes into an object
   * that happens to live inside the array, and the array's reference never changes — so
   * `scrapRates()` never notifies and nothing derived from it can ever recompute. The sheet worked
   * only because nothing was derived: the rows were only ever filtered by `purity`, which no edit
   * touches, and `save()` reads the buffer once at submit. The first derived value added to this screen
   * ({@link buysOverHallmark}) sat silent through every keystroke, which is how the shape showed
   * itself. Replacing the row is what makes the edit buffer a signal in fact and not just in type.</p>
   *
   * <p>A cleared field reads as null from `p-inputnumber`; it lands as 0 and the server's validator
   * refuses it, which is the honest place for "a fineness of nothing" to be caught.</p>
   */
  protected setScrapFineness(purity: Karat, side: ScrapFinenessSide, value: number | null): void {
    const fineness = value ?? 0;

    this.scrapRates.update((rows) =>
      rows.map((row) => {
        if (row.purity !== purity) return row;

        // Spelled out per side rather than written through a computed key: a `[field]:` spread of a
        // union widens the row's type and would let a renamed DTO field compile into a property
        // nothing reads.
        switch (side) {
          case 'buy':
            return { ...row, buyFineness: fineness };
          case 'sell':
            return { ...row, sellFineness: fineness };
          case 'pure':
            return { ...row, pureFineness: fineness };
        }
      }),
    );
  }

  /**
   * Hallmarks whose buying milyem pays for more metal than the mark contains.
   *
   * <p><b>A warning, never a block.</b> The server refuses a fineness outside 0–1 and nothing else,
   * deliberately: a shop may buy over the hallmark to win a customer, and that is a commercial
   * decision. What it must not do is stay quiet, because the fiş reports a purchase's earnings as
   * <c>book value − paid</c> — so a book value above the metal prints a gain on a trade that lost
   * metal, and the drawer is short by the difference with nothing on screen saying so.</p>
   *
   * <p>Buying only. Selling above the hallmark is the ordinary margin on a sale, not a shortfall.</p>
   */
  protected readonly buysOverHallmark = computed(() =>
    this.scrapRates()
      .filter((r) => Math.round(r.buyFineness * 1000) > this.hallmark(r.purity))
      .map((r) => this.karatLabel(r.purity))
      .join(', '),
  );

  /**
   * Sends the sheet as it stands.
   *
   * <p>`lastValueFrom`, not a resource: this is a command, and a resource would abort the write if
   * the user navigated away mid-save, leaving the server state unknown.</p>
   */
  protected async save(): Promise<void> {
    if (this.saving()) return;

    await runBusy(
      this.saving,
      () => lastValueFrom(this.api.saveValuationSettings({ scrapRates: this.scrapRates() })),
      () => {
        this.toast.success(this.t('valuationSettings.saved'));
        this.resource.reload();
      },
    );
  }

  /** Throws away the edits and shows what the server holds. */
  protected discard(): void {
    this.resource.reload();
  }
}
