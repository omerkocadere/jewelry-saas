import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
} from '@angular/core';
import { form, maxLength, min, required } from '@angular/forms/signals';
import type {
  DisplayCurrency,
  ResetVaultCostBasisCommand,
  VaultPositionRowDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, submitToApi } from '@shared/forms';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';

/** A month, near enough. Re-basing more often than this is managing the figures, not measuring them. */
const RECENT_RESET_DAYS = 30;

/**
 * Declare what one valuable is held at from now on.
 *
 * <p><b>The difference is shown before it is booked, never after.</b> Raising a basis banks unrealised
 * gain and lowering it books a loss, and either way that figure lands in the shop's realised profit.
 * A dialog that took the new number and said nothing would let a jeweler erase a good month without
 * ever seeing what they erased — so the sentence above the button states the amount, in has and in
 * money, and the button cannot be reached without passing it.</p>
 *
 * <p><b>Money in, has out.</b> The jeweler types what they quote — a price per gram, or for cash the
 * rate their lira came in at — and the conversion happens here, in front of them. The command carries
 * only has, because the domain keeps one scale.</p>
 */
@Component({
  selector: 'app-vault-cost-reset-dialog',
  imports: [
    AppDialog,
    FineGramPipe,
    FloatLabel,
    InputNumber,
    InputText,
    Message,
    SettlementPipe,
    SIGNAL_FORM,
  ],
  templateUrl: './vault-cost-reset-dialog.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VaultCostResetDialog {
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(VaultsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly row = input<VaultPositionRowDto | null>(null);
  readonly label = input('');

  /**
   * How much is held, already in its own unit — "₺92.000,00", "20,00 gr", "4 adet".
   *
   * <p>Formatted by the caller, which owns the {@link ValuableNamer} that knows a çeyrek is counted
   * and a drawer of lira is money. Interpolating the raw decimal printed "Elde: 92000" beside a
   * field asking for a rate in lira.</p>
   */
  readonly quantityText = input('');
  readonly pureGoldRate = input<number | null>(null);
  readonly currency = input<DisplayCurrency | undefined>(undefined);
  readonly saved = output<void>();

  /**
   * Whether the jeweler is being asked for an entry rate rather than a unit price.
   *
   * <p>"₺1 cost me 0,000145 has" is unreadable. The same fact as "the lira in this drawer came in at
   * 6.900 a gram" is the number they negotiated at, and the one they compare with today's.</p>
   */
  protected readonly isCash = computed(() => this.row()?.kind === 'Cash');

  /**
   * The money the field is denominated in.
   *
   * <p><b>A cash row is quoted in its own currency, not the shop's.</b> "The dollars in this drawer
   * came in at 250 a gram" is 250 <i>dollars</i>, and printing a ₺ in front of it — on the field, on
   * the market button, on the card behind them — states a figure wrong by the whole cross rate. Every
   * other valuable is priced per gram or per piece in the tenant's own money, which is what
   * {@link currency} carries.</p>
   */
  protected readonly fieldCurrency = computed(() =>
    this.isCash() ? (this.row()?.currency ?? this.currency()) : this.currency(),
  );

  /** What today's market would put this valuable at, in the same unit the field asks for. */
  protected readonly marketUnit = computed(() => {
    const row = this.row();
    const rate = this.pureGoldRate();

    if (!row || rate === null || row.quantity <= 0 || !row.marketPureGold) return null;

    // Cash is asked the other way round — how much of THIS row's money bought a gram of has — so it
    // is the holding over its own has value, never the tenant-currency rate. Handing a dollar drawer
    // the lira rate declared a basis wrong by the cross rate, and the anchor it writes is permanent.
    return this.isCash() ? row.quantity / row.marketPureGold : (row.marketPureGold / row.quantity) * rate;
  });

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      unitCost: this.currentUnit(),
      reason: '',
    }),
  });

  /**
   * What the valuable is held at now, in the unit the field asks for — the field's starting value.
   *
   * <p><b>Empty when the server withheld <c>unitCostPureGold</c>.</b> A row whose cost covers part of
   * the holding has no average to offer, and offering one anyway is worse here than on the card
   * behind it: a pre-filled figure is the one the jeweler confirms. The drawer holding 92.000 ₺ with
   * 42.000 costed would have opened this dialog with 15.333 ₺/g already typed in. Blank, with the
   * market button beside it, is the honest start.</p>
   */
  private currentUnit(): number | null {
    const row = this.row();
    const rate = this.pureGoldRate();
    const unit = row?.unitCostPureGold;

    if (!row || rate === null || unit === null || unit === undefined || unit <= 0) return null;

    return this.isCash() ? 1 / unit : unit * rate;
  }

  /** The figure the command will carry: the whole holding's cost, in has. */
  protected readonly newPureGoldCost = computed(() => {
    const row = this.row();
    const rate = this.pureGoldRate();
    const unit = this.draft().unitCost;

    if (!row || rate === null || unit === null || unit <= 0) return null;

    // Cash is priced by how many lira bought a gram; everything else by what a unit of it cost.
    return this.isCash() ? row.quantity / unit : (unit * row.quantity) / rate;
  });

  /**
   * Whether this is the first cost ever declared for the valuable.
   *
   * <p>An opening balance, not a period close — and it books nothing. There is no earlier basis it
   * moved away from, and the zero it would otherwise be measured against is the absence of an answer
   * rather than an answer of nothing. Without this a shop entering its opening stock would book the
   * entire value of its vaults as profit earned on day one. The server applies the same rule; this
   * is what stops the dialog promising a figure the server will not write.</p>
   */
  protected readonly isOpening = computed(() => this.row()?.isAnchored === false);

  /**
   * What confirming will book as realised, signed. Positive banks a gain; negative books a loss.
   *
   * <p><c>null</c> on an opening declaration, which books nothing at all.</p>
   */
  protected readonly difference = computed(() => {
    const row = this.row();
    const next = this.newPureGoldCost();

    if (!row || next === null || this.isOpening()) return null;

    return next - row.pureGoldCost;
  });

  protected readonly differenceMoney = computed(() => {
    const rate = this.pureGoldRate();
    const difference = this.difference();

    return rate !== null && difference !== null ? difference * rate : null;
  });

  /**
   * Whether this valuable was re-based within the last month.
   *
   * <p>Not a block — a shop closing two short periods in a row is doing something legitimate. It is a
   * sentence, shown while somebody is about to do it again, because that is the only moment it can
   * change anyone's mind.</p>
   */
  protected readonly recentlyReset = computed(() => {
    const at = this.row()?.anchoredAt;
    if (!at) return false;

    const days = (Date.now() - new Date(at).getTime()) / 86_400_000;

    return days >= 0 && days < RECENT_RESET_DAYS;
  });

  protected useMarket(): void {
    const market = this.marketUnit();
    if (market === null) return;

    this.draft.update((draft) => ({ ...draft, unitCost: Math.round(market * 100) / 100 }));
  }

  protected readonly resetForm = form(
    this.draft,
    (path) => {
      // Zero would settle the valuable at no cost at all, which is a different intent and belongs to
      // an emptied drawer rather than to a price box. The command still accepts it; this screen does
      // not offer it.
      min(path.unitCost, 0.01);
      required(path.reason);
      maxLength(path.reason, 200);
    },
    {
      submission: {
        action: async (field) => {
          const row = this.row();
          const cost = this.newPureGoldCost();

          if (!row || cost === null) return undefined;

          const command: ResetVaultCostBasisCommand = {
            kind: row.kind,
            currency: row.currency,
            purity: row.purity,
            goldCoinId: row.goldCoinId,
            // Six decimals, the precision the anchor is stored at. Three threw away the rate the
            // jeweler had just typed: 92.000 TL at 7.000 is 13,142857... has, and 13,143 reads back
            // as 6.999,92.
            pureGoldCost: Math.round(cost * 1e6) / 1e6,
            reason: this.draft().reason.trim(),
          };

          const failure = await submitToApi(field, (o) => this.api.resetCostBasis(command, o));

          if (failure) return failure;

          this.toast.success(this.t('vaultPosition.costUpdated'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
