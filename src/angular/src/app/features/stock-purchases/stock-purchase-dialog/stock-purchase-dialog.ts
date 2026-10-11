import { Component, computed, inject, linkedSignal, LOCALE_ID, model, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { applyEach, form, maxError, maxLength, validate } from '@angular/forms/signals';
import type { CounterpartyOptionDto } from '@core/api/models';
import { StockPurchasesService } from '@core/api/stock-purchases/stock-purchases.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { atLeast, atMost, requiredWhenTouched, SIGNAL_FORM, submitForBody } from '@shared/forms';
import { isMetalUnit } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { getKaratLabel } from '@shared/utils/product-helpers';
import { ALLOYED_GOLD_KARATS } from '@shared/valuables/valuable';
import { storeQualifiedName } from '@shared/valuables/vault-option';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { LABOUR_UNITS } from '../labour';
import { PurchaseTotals } from '../purchase-totals/purchase-totals';
import { SupplierSelect } from '../supplier-select/supplier-select';
import {
  freshDraft,
  lineAfter,
  MAX_LINES,
  previewLineOf,
  toCommand,
  type PurchaseDraft,
} from './purchase-draft';
import { previewPurchase } from './purchase-preview';

/** The most a line's labour may be in milyem — `StockPurchaseLine.MaxFineLabourRate`, typed whole. */
const MAX_MILYEM = 999;

/**
 * Records goods bought by weight from a workshop or a wholesaler: who from, into which drawer, and
 * a line per rate — so many grams at a hallmark, at so much labour.
 *
 * <p><b>The lines are what is typed; the figures under them are only read.</b> What the purchase
 * will owe is worked out live from the lines (`previewPurchase`) so the jeweler can check it against
 * the slip in their hand before saving — and none of it is sent. The server computes the has and the
 * labour of every line again, and what it writes is what the account is debited with.</p>
 *
 * <p><b>Never edited, only cancelled</b>, so there is no edit mode: a wrong purchase is cancelled on
 * its own page and the right one is recorded beside it.</p>
 *
 * <p>375 px first: a line is three short rows on a phone and one row from `lg`, and the save button
 * is the dialog's own footer, which stays under the thumb however many lines scroll above it.</p>
 */
@Component({
  selector: 'app-stock-purchase-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    DatePicker,
    FloatLabel,
    InputNumber,
    InputText,
    PurchaseTotals,
    Select,
    SIGNAL_FORM,
    SupplierSelect,
    Textarea,
  ],
  templateUrl: './stock-purchase-dialog.html',
})
export class StockPurchaseDialog {
  /** Feeds `p-inputnumber`, so a typed comma follows the app's locale and not the browser's. */
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(StockPurchasesService);
  private readonly vaultsApi = inject(VaultsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();

  /** The id of the purchase just recorded. The parent decides where that takes the user. */
  readonly recorded = output<number>();

  protected readonly maxLines = MAX_LINES;

  /**
   * The last day a delivery can be dated: today. The server refuses a future date
   * (`StockPurchase.OccurredAt.InFuture`); the calendar offers none.
   */
  protected readonly lastDay = computed(() => {
    // Read for the dependency alone: the list stays open at the counter across midnight, and each
    // opening is a chance to notice that today has moved.
    this.visible();

    return new Date();
  });

  // ── The drawer the goods go into ─────────────────────────────────────────

  /**
   * The drawers this person works, read only while the dialog is open. Not suppressed: the dialog
   * has no inline error state for it, so the interceptor's toast is its only report.
   */
  private readonly vaultsResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.vaultsApi.getMyVaults(),
  });

  private readonly vaults = valueOr(this.vaultsResource, []);

  /** Drawers only: goods are taken into a drawer, and the server refuses a bank account. */
  private readonly drawers = computed(() => this.vaults().filter((v) => v.kind === 'Drawer'));

  /**
   * The drawers by name, with the store beside each once they span more than one — an admin looking
   * across two branches has to see which one the goods will land in. Named as the till names them.
   */
  protected readonly drawerOptions = computed(() => {
    const drawers = this.drawers();
    const nameOf = storeQualifiedName(drawers);

    return drawers.map((drawer) => ({ value: drawer.id, label: nameOf(drawer) }));
  });

  /** The drawer the dialog starts on: the only one there is, or none — then it is picked. */
  private readonly onlyDrawerId = computed(() => {
    const drawers = this.drawers();

    return drawers.length === 1 ? drawers[0].id : null;
  });

  // ── The form ─────────────────────────────────────────────────────────────

  /**
   * The form's model: a fresh purchase each time the dialog opens.
   *
   * <p>Held through the close — `p-dialog` keeps its content mounted while it animates out, and a
   * model reset on the way out would empty the lines in front of the user. And because the drawer
   * list lands a moment after the dialog opens, the lone drawer is filled in when it does, without
   * touching anything typed meanwhile or a drawer already picked.</p>
   */
  private readonly draft = linkedSignal<{ open: boolean; startOn: number | null }, PurchaseDraft>({
    source: () => ({ open: this.visible(), startOn: this.onlyDrawerId() }),
    computation: (source, previous) => {
      if (!previous) return freshDraft(source.startOn);
      if (!source.open) return previous.value;
      if (!previous.source.open) return freshDraft(source.startOn);

      return previous.value.vaultId === null && source.startOn !== null
        ? { ...previous.value, vaultId: source.startOn }
        : previous.value;
    },
  });

  protected readonly purchaseForm = form(
    this.draft,
    (path) => {
      // Mirrors `RecordStockPurchaseCommandValidator`, so the jeweler reads a refusal under the box
      // rather than after a round trip.
      requiredWhenTouched(path.counterpartyId);
      requiredWhenTouched(path.vaultId);
      maxLength(path.notes, 1000);

      applyEach(path.lines, (line) => {
        requiredWhenTouched(line.purity);

        // A scale reading: positive, to the two decimals a jeweler's scale gives.
        requiredWhenTouched(line.grams);
        atLeast(line.grams, 0.01);
        atMost(line.grams, MAX_MONEY_AMOUNT);

        // Required, and zero is an answer: goods bought without labour are typed as 0, not fallen
        // into by leaving the box empty.
        requiredWhenTouched(line.labourRate);
        atLeast(line.labourRate, 0);
        // The ceiling follows the unit beside the box. Milyem is a fraction below one on the wire —
        // 1.000 typed here would be a whole gram of has for every gram bought.
        validate(line.labourRate, ({ value, valueOf }) => {
          const typed = value();
          if (typed === null) return undefined;

          const most = isMetalUnit(valueOf(line.labourUnit)) ? MAX_MILYEM : MAX_MONEY_AMOUNT;

          return typed > most ? maxError(most) : undefined;
        });
        // Milyem is whole. The box stops a comma being typed in that unit, but a rate typed in
        // dollars stays in the box when the unit is switched under it — 3,75 is not a milyem.
        validate(line.labourRate, ({ value, valueOf }) => {
          const typed = value();

          return typed !== null && isMetalUnit(valueOf(line.labourUnit)) && !Number.isInteger(typed)
            ? { kind: 'wholeMilyem', message: this.t('stockPurchase.labourWholeMilyem') }
            : undefined;
        });

        // Optional: a line nobody counted names no pieces. Counted, it is at least one.
        atLeast(line.pieceCount, 1);
        maxLength(line.description, 500);
      });
    },
    {
      submission: {
        action: async (field) => {
          const command = toCommand(this.draft(), new Date());

          // The body is the new purchase's id.
          const sent = await submitForBody(field, (o) => this.api.recordStockPurchase(command, o));
          if (sent.failure) return sent.failure;

          this.toast.success(this.t('stockPurchase.recorded'));
          this.visible.set(false);
          this.recorded.emit(sent.body);

          return undefined;
        },
      },
    },
  );

  // ── The supplier ─────────────────────────────────────────────────────────

  /**
   * The picked card, kept in step with the id the form holds — the picker shows a customer, the
   * command names an id, and `counterpartyId` is where a server refusal of the card lands.
   *
   * <p>`idBackedSelection`'s own rule — an id that arrives from anywhere but a pick clears the card
   * rather than leaving the old name up — written out here because that helper wants the field's
   * signal handed over as this class is built, and the field cannot be reached then: its model reads
   * `visible`, a required input that is not bound yet (NG0952). Linked to the draft instead, nothing
   * is read until the template asks.</p>
   */
  protected readonly supplier = linkedSignal<number | null, CounterpartyOptionDto | null>({
    source: () => this.draft().counterpartyId,
    computation: (id, previous) => (previous?.value?.id === id ? previous.value : null),
  });

  /**
   * The card first, then the id: on that path the previous card *is* the new one, so it survives
   * the id changing under it.
   *
   * <p>A pick — or clearing the box — is this field's only gesture, so it is also what marks it
   * touched: the picker reports no blur, and without this a cleared supplier would stay silent until
   * the save was pressed.</p>
   */
  protected pickSupplier(customer: CounterpartyOptionDto | null): void {
    const field = this.purchaseForm.counterpartyId();

    this.supplier.set(customer);
    field.value.set(customer?.id ?? null);
    field.markAsTouched();
  }

  // ── The lines ────────────────────────────────────────────────────────────

  // Jewellery is made at an alloyed hallmark; 24 ayar is gram altın, which a delivery is not.
  protected readonly purityOptions = ALLOYED_GOLD_KARATS.map((value) => ({
    value,
    label: getKaratLabel(value),
  }));

  protected readonly labourUnitOptions = computed(() =>
    labelledOptions(this.t, LABOUR_UNITS, 'stockPurchase.labourUnit'),
  );

  /** Whether a line's labour is quoted in milyem — the box takes whole numbers then. */
  protected readonly isMilyem = isMetalUnit;

  protected readonly canAddLine = computed(() => this.draft().lines.length < MAX_LINES);

  /** A purchase is at least one line, so the last one cannot be taken away. */
  protected readonly canRemoveLine = computed(() => this.draft().lines.length > 1);

  protected addLine(): void {
    if (!this.canAddLine()) return;

    this.draft.update((draft) => ({
      ...draft,
      lines: [...draft.lines, lineAfter(draft.lines.at(-1))],
    }));
  }

  protected removeLine(index: number): void {
    if (!this.canRemoveLine()) return;

    this.draft.update((draft) => ({
      ...draft,
      lines: draft.lines.filter((_, i) => i !== index),
    }));
  }

  // ── What it comes to ─────────────────────────────────────────────────────

  /** The summary under the lines, as it stands with what has been typed. Never sent. */
  protected readonly preview = computed(() =>
    previewPurchase(this.draft().lines.map(previewLineOf)),
  );
}
