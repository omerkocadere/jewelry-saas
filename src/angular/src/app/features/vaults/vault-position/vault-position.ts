import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type {
  DisplayCurrency,
  SettlementUnit,
  ValuableRefDto,
  VaultPositionRowDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { FineGramPipe, SettlementPipe, signToneClass } from '@shared/money';
import { EmptyState, Explain, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog, quantitySuffixKey, ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { VaultCostResetDialog } from '../vault-cost-reset-dialog/vault-cost-reset-dialog';

/**
 * What one unit of a valuable cost, ready to print.
 *
 * <p>The currency travels with the figure because it is not always the shop's: a cash row is quoted
 * in the money that is in the drawer.</p>
 */
interface UnitCostView {
  readonly label: string;
  readonly help: string;
  readonly value: number;
  readonly currency: SettlementUnit | DisplayCurrency | undefined;
  readonly per: string;
}

/**
 * ⭐ "Kasamda ne var, kaça mal oldu, bugün satsam ne kazanırım."
 *
 * <p><b>Every figure is in has, and that is what makes them comparable.</b> Metal held in fine gold
 * does not change value when gold moves — 1,521 g is 1,521 g whatever a gram costs today. Cash does:
 * 120.000 ₺ was 17,391 has when it came in and is 15,789 has once gold rises, and the shop lost that
 * by holding money instead of metal. Putting both on one scale is the only way a jeweler can see
 * which of the two happened.</p>
 *
 * <p><b>Across every drawer, never one.</b> Cost belongs to the shop; quantity belongs to a çekmece.
 * Carrying gold from the depo to the counter would otherwise read as the counter buying it.</p>
 *
 * <p><b>An incomplete row says so rather than printing a plausible number.</b> Three separate things
 * make a figure untrustworthy — no cost was ever declared, a movement went unsealed during a feed
 * outage, or the replay disagrees with the drawer's own balance — and the server states all three.
 * A screen that showed the number anyway would be wrong in the one way nobody notices.</p>
 *
 * <p>375 px first: one card per valuable, stacking, each carrying its own figures and its own way in
 * to a cost update. No table — a position is a handful of unlike rows (grams, pieces, lira) and a
 * table of them needs a column per unit.</p>
 */
@Component({
  selector: 'app-vault-position',
  imports: [
    ButtonDirective,
    Message,
    Skeleton,
    FineGramPipe,
    SettlementPipe,
    EmptyState,
    Explain,
    GuideDrawer,
    LoadError,
    PageHeader,
    VaultCostResetDialog,
  ],
  templateUrl: './vault-position.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VaultPosition {
  /** Positive is better — the ordinary rule, and the inverse of a balance's colouring. */
  protected readonly signTone = signToneClass;

  private readonly api = inject(VaultsService);
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  // Injected but not read here: the cards name their coins through `ValuableNamer`, and the catalog
  // has to be in flight before the first card paints or every coin row renders as "unknown" and
  // then flips.
  private readonly catalog = inject(GoldCoinCatalog);

  // Toast suppressed: the template shows a failure inline, and without this the same failure hits
  // the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getPosition(suppressErrors()),
  });

  // `valueOr`, never `value() ?? null`: in Angular 22 `value()` THROWS while the resource is in an
  // error state, so the fallback never runs and the throw aborts change detection — the screen freezes
  // on its skeleton and the error panel never renders. Hoisted to a field because it builds a
  // computed, and calling it inside another one would rebuild it on every evaluation.
  protected readonly position = valueOr(this.resource, null);

  protected readonly rows = computed(() => this.position()?.rows ?? []);
  protected readonly totals = computed(() => this.position()?.totals ?? null);
  protected readonly pureGoldRate = computed(() => this.position()?.pureGoldRate ?? null);
  protected readonly currency = computed(() => this.position()?.currency);

  protected readonly isLoading = computed(
    () => this.resource.isLoading() || this.catalog.isLoading(),
  );
  protected readonly isError = computed(() => this.resource.status() === 'error');
  protected readonly isEmpty = computed(
    () => !this.isLoading() && !this.isError() && this.rows().length === 0,
  );

  protected reload(): void {
    this.resource.reload();
  }

  /**
   * The rows with everything the card prints, resolved once.
   *
   * <p>Every one of these was a method call in the template — `label(row)` twice per card, each
   * allocating a `ValuableRefDto`, plus a `warnings(row)` whose fresh array made `@for` re-diff on
   * every check of the view. A position of fifteen valuables is a hundred-odd calls and forty-odd
   * allocations per pass, for figures that only change when the payload does.</p>
   *
   * <p>The same shape the rest of this screen's neighbours already use — `toMovementRows`, the rank
   * list's `view`, the goods panel's `sides`.</p>
   */
  protected readonly cards = computed(() =>
    this.rows().map((row) => ({
      row,
      label: this.label(row),
      quantity: this.quantity(row),
      costHelp: this.costHelp(row),
      unitCost: this.unitCost(row),
      updateLabel: this.updateLabel(row),
      warnings: this.warnings(row),
    })),
  );

  // ── Naming a row ─────────────────────────────────────────────────────

  /** The four columns back into the shape the namer and the command both take. */
  private asset(row: VaultPositionRowDto): ValuableRefDto {
    return {
      assetKey: row.assetKey,
      kind: row.kind,
      currency: row.currency,
      purity: row.purity,
      goldCoinId: row.goldCoinId,
    };
  }

  private label(row: VaultPositionRowDto): string {
    return this.namer.label(this.asset(row));
  }

  private quantity(row: VaultPositionRowDto): string {
    return this.namer.quantity(this.asset(row), row.quantity);
  }

  /**
   * The help behind a row's cost line.
   *
   * <p>Money is the one kind whose cost needs explaining before it can be read: a drawer of lira has
   * no purchase price, it has a rate it came in at, and a jeweler reading "Maliyet 6,000 HAS" over
   * 92.000 ₺ is owed the sentence that says why money is on this screen at all.</p>
   */
  private costHelp(row: VaultPositionRowDto): string {
    return row.kind === 'Cash' ? 'vaultPosition.help.cashCost' : 'vaultPosition.help.cost';
  }

  /**
   * What the button on the card offers to change.
   *
   * <p>Cash is not held at a cost, it is held at a rate: "the lira in this drawer came in at 7.000 a
   * gram". A button reading "maliyeti güncelle" over a drawer of money asks a question the trade has
   * no answer to, and the dialog it opens already asks the right one.</p>
   */
  private updateLabel(row: VaultPositionRowDto): string {
    return this.t(row.kind === 'Cash' ? 'vaultPosition.updateRate' : 'vaultPosition.updateCost');
  }

  /**
   * What one unit cost, in money — the figure a jeweler actually quotes.
   *
   * <p><b>Cash is asked the other way round.</b> "₺1 cost me 0,000145 has" is unreadable; the same
   * fact stated as an entry rate — "the lira in this drawer came in at 6.900 a gram" — is the number
   * they negotiated at and the one they compare against today's. Every other valuable is a price per
   * gram or per piece, which is how it was bought.</p>
   *
   * <p>Null while nothing has been declared — a unit cost of zero would read as metal acquired for
   * free — and null while the row is incomplete, which the server answers by withholding
   * <c>unitCostPureGold</c> itself. A cost covering part of the holding divided by all of it is not
   * a rough average, it is a number about nothing: 92.000 ₺ with only 42.000 costed read as an
   * entry rate of 15.333 ₺/g against a gold price of 7.000.</p>
   *
   * <p>The rate is needed only to price a gram or a piece. Cash inverts the server's own figure and
   * needs none, so an entry rate still shows while the feed is down.</p>
   *
   * <p><b>The denominator is printed, not implied.</b> "₺6.230,00" beside a card headed 20,00 gr was
   * read as a price for the fine gold inside rather than for the gram on the scale, and the two
   * differ by the hallmark. Cash gets none: an entry rate is already a rate per gram of has, and
   * "/gr" beside it would name the wrong gram.</p>
   */
  private unitCost(row: VaultPositionRowDto): UnitCostView | null {
    const unit = row.unitCostPureGold;

    if (unit === null || unit === undefined || unit <= 0) return null;

    if (row.kind === 'Cash') {
      return {
        label: this.t('vaultPosition.entryRate'),
        help: 'vaultPosition.help.entryRate',
        value: 1 / unit,
        // The row's own money, never the shop's. `unitCostPureGold` is has per unit of THIS drawer's
        // currency, so its reciprocal is dollars a gram on a dollar row — printed with a ₺ it is a
        // figure out by the whole cross rate, on the screen whose job is saying what the shop paid.
        currency: row.currency ?? this.currency(),
        per: '',
      };
    }

    const rate = this.pureGoldRate();
    const suffix = quantitySuffixKey(row.kind);

    if (rate === null) return null;

    return {
      label: this.t('vaultPosition.unitCost'),
      help: 'vaultPosition.help.unitCost',
      value: unit * rate,
      currency: this.currency(),
      per: suffix === null ? '' : ` / ${this.t(suffix)}`,
    };
  }

  /**
   * Why a row's figures cannot be read at face value, in the order a jeweler can act on.
   *
   * <p>"Never costed" comes first because it is the one they fix themselves, with the button on the
   * same card. A reconciliation failure is last and is a bug, not a task.</p>
   *
   * <p><b>At most two, never three.</b> A valuable that has never been costed has no costed
   * movements either, so counting them is the same fact in a second sentence: the reader is told
   * the figures are missing, then told the total looks low, and does the one thing either would
   * have prompted. The movement count earns its place only once an anchor exists and something
   * after it was written without a cost.</p>
   */
  private warnings(row: VaultPositionRowDto): string[] {
    const messages: string[] = [];

    if (!row.isAnchored) messages.push(this.t('vaultPosition.warn.noAnchor'));

    if (row.isAnchored && row.unsealedMovementCount > 0) {
      messages.push(this.t('vaultPosition.warn.unsealed', { count: row.unsealedMovementCount }));
    }

    if (!row.reconcilesWithLedger) messages.push(this.t('vaultPosition.warn.unreconciled'));

    return messages;
  }

  // ── Re-basing one valuable ───────────────────────────────────────────

  // The row stays set while the dialog animates out, so its fields do not blank mid-transition.
  protected readonly resetTarget = signal<VaultPositionRowDto | null>(null);

  /**
   * The dialog's heading, resolved once per target rather than on every check.
   *
   * <p>Both figures are the card's own, so they go through the same helpers the cards do — a second
   * spelling here would let the dialog name a row differently from the card that opened it.</p>
   */
  protected readonly resetLabels = computed(() => {
    const row = this.resetTarget();

    return row === null
      ? { label: '', quantity: '' }
      : { label: this.label(row), quantity: this.quantity(row) };
  });
  protected readonly resetVisible = signal(false);

  protected openReset(row: VaultPositionRowDto): void {
    this.resetTarget.set(row);
    this.resetVisible.set(true);
  }

  protected onReset(): void {
    this.resource.reload();
  }
}
