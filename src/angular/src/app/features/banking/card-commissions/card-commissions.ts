import { Component, computed, inject, linkedSignal, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { applyEach, disabled, form, type FieldTree } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import type { BankCardCommissionsDto, CardCommissionRowDto } from '@core/api/models';
import { MAX_COMMISSION_RATE, MAX_INSTALMENTS } from '@core/constants';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { STICKY_CARD_FOOTER, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { atMost, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { ValidationMessage } from '@shared/forms/validation-message';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';

/**
 * One run's rate while it is being edited. Null while its box is empty: `p-inputnumber` hands over
 * no figure for an emptied box, and a model that could not hold one would take it as a zero and send
 * it. Null is what `requiredWhenTouched` refuses.
 */
interface RateDraft {
  readonly instalments: number;
  rate: number | null;
}

/** One terminal's sheet while it is being edited. */
interface SheetDraft {
  readonly vaultId: number;
  readonly bankAccountName: string;
  rows: RateDraft[];
  /**
   * The run this sheet's "add" control is offering, or null while it offers none. The sheet's own,
   * so two sheets open side by side on a desk each keep their choice; and a field of the form like
   * any other box on the page, so the page holds one kind of control. It is never sent:
   * `CardCommissions.save` spells out what is.
   */
  pendingRun: number | null;
}

/**
 * Every terminal's sheet, as the one thing "Kaydet" sends. An object around the array rather than
 * the array itself: the server keys a refusal `sheets[0].rows[2].rate`, and `submitToApi` walks that
 * path from the form's root.
 */
interface CommissionSheets {
  sheets: SheetDraft[];
}

/**
 * A row as the command takes it. Asked only inside the form's submit action, which runs on a sheet
 * with no refusal on it: `submit()` marks every box touched before it reads validity, so an emptied
 * one holds the save back. An empty rate here is therefore a fault to stop on, never a figure to
 * make up.
 */
function ratedRow({ instalments, rate }: RateDraft): CardCommissionRowDto {
  if (rate === null) throw new Error('A commission run with no rate reached the save.');

  return { instalments, rate };
}

/** Every run a terminal can sell: tek çekim up to the longest the domain allows. */
const ALL_RUNS: readonly number[] = Array.from(
  { length: MAX_INSTALMENTS },
  (_, index) => index + 1,
);

/**
 * The runs a sheet does not hold yet.
 *
 * <p>A run already on the sheet is not offered again — two rows for 6 taksit are two answers to one
 * question, and the counter would take whichever came back first.</p>
 */
function unclaimedRuns(taken: readonly number[]): number[] {
  return ALL_RUNS.filter((run) => !taken.includes(run));
}

/**
 * What each of the tenant's POS terminals charges, per instalment run.
 *
 * <p><b>Why this screen exists.</b> The rate was typed by hand into every card line, so two sellers
 * could book the same bank and the same run at different percentages and the day's commission figure
 * was only ever as good as the typing. Set here once, the tender dialog fills it in — and the sheet
 * doubles as the list of runs that bank actually sells, replacing a hard-coded `[1,2,3,6,9,12]` that
 * both offered runs the tenant could not honour and hid the ones it could.</p>
 *
 * <p><b>Only the rate is a setting.</b> Who bears the commission stays a per-sale question, decided
 * at the counter — `CommissionBearer`'s own docblock is emphatic that it is a negotiation and not a
 * tenant policy, and nothing here is allowed to answer it in advance.</p>
 *
 * <p><b>One form, saved at once</b>, on `ValuationSettings`' reasoning: a tenant comparing 3 taksit
 * against 6 before deciding what to offer is editing one thing, and landing half of it leaves the
 * counter quoting a spread nobody chose. Every terminal's rows are one Signal Form
 * ({@link commissionForm}), so a refusal — the form's own or the server's — is said under the box it
 * is about.</p>
 *
 * <p><b>A rate over the ceiling is refused, never moved.</b> The ceiling is the form's rule
 * (`atMost`), not the box's: told it as `[max]` — which Angular's own `max()` would also do —
 * PrimeNG's number box moved a typed 150 to 99,99 as focus left it, and that was saved as the run's
 * rate. A box is told only `[min]="0"`; a rate over the ceiling stays in it as typed and the sheet
 * is not sent while one is on it. An emptied box is refused the same way, once it has been
 * touched.</p>
 */
@Component({
  selector: 'app-card-commissions',
  imports: [
    ButtonDirective,
    Card,
    EmptyState,
    InputNumber,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
    Select,
    SIGNAL_FORM,
    Skeleton,
  ],
  templateUrl: './card-commissions.html',
})
export class CardCommissions {
  private readonly api = inject(CardCommissionsService);
  private readonly toast = inject(ToastHelper);
  private readonly validation = inject(ValidationMessage);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();
  protected readonly stickyFooter = STICKY_CARD_FOOTER;

  // Toast suppressed: the template shows the failure inline with its own retry, and without this the
  // same failure would reach the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getCardCommissions(suppressErrors()),
  });

  private readonly saved = valueOr<BankCardCommissionsDto[], BankCardCommissionsDto[]>(
    this.resource,
    [],
  );

  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /** A tenant with no terminals has nothing to configure — it needs an account first, not a rate. */
  protected readonly hasAccounts = computed(() => this.saved().length > 0);

  /**
   * The form's model, seeded again by every answer from the server — the first load, the reload
   * after a save, and "vazgeç".
   *
   * <p>A plain computation, not one held back while the answer reads the same: "vazgeç" has to
   * restore the sheet even when nothing on the server moved. A fresh seed is fresh objects, and the
   * form follows a row by its object, so every box starts again untouched and with no refusal.</p>
   *
   * <p>Sheets and rows are copied rather than handed over: the form tags each object in an array to
   * follow it through an insert or a removal, and that bookkeeping is not the resource's to
   * carry.</p>
   */
  private readonly draft = linkedSignal<CommissionSheets>(() => ({
    sheets: this.saved().map((sheet) => ({
      vaultId: sheet.vaultId,
      bankAccountName: sheet.bankAccountName,
      rows: sheet.rows.map((row) => ({ ...row })),
      pendingRun: null,
    })),
  }));

  /**
   * The whole sheet as one form. A run's rate has to be there, and at most the domain ceiling
   * ({@link MAX_COMMISSION_RATE}, which the tender dialog refuses over too).
   *
   * <p>No least: each box's own `[min]="0"` keeps anything under nought from being typed, and moves
   * nothing, because nothing can be typed under it.</p>
   *
   * <p>A sheet's "add a run" picker is shut once the sheet holds every run there is — said here,
   * as the form's rule, because `[formField]` binds a control's disabled state itself.</p>
   */
  protected readonly commissionForm = form(
    this.draft,
    (path) =>
      applyEach(path.sheets, (sheet) => {
        disabled(sheet.pendingRun, {
          when: ({ valueOf }) =>
            unclaimedRuns(valueOf(sheet.rows).map((row) => row.instalments)).length === 0,
        });

        applyEach(sheet.rows, (row) => {
          requiredWhenTouched(row.rate);
          atMost(row.rate, MAX_COMMISSION_RATE);
        });
      }),
    {
      submission: {
        action: (field) => this.save(field),
        onInvalid: () => this.announceRefusal(),
      },
    },
  );

  /** Every run the sheet could offer, labelled once per language rather than per sheet per render. */
  private readonly allRuns = computed(() =>
    ALL_RUNS.map((run) => ({
      label: this.t('cardCommission.instalments', { count: run }),
      value: run,
    })),
  );

  /**
   * Which runs each terminal's sheet holds, in the order the sheets are drawn.
   *
   * <p>Compared by what it says, not by identity: a rate being typed writes the model on every key,
   * and without this each digit would hand every `p-select` a new list of options to reprocess.</p>
   */
  private readonly runsTaken = computed(
    () => this.draft().sheets.map((sheet) => sheet.rows.map((row) => row.instalments)),
    { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) },
  );

  /** The runs still unclaimed on each sheet, index-aligned with `commissionForm.sheets`. */
  protected readonly availableRuns = computed(() => {
    const runs = this.allRuns();

    return this.runsTaken().map((taken) => unclaimedRuns(taken).map((run) => runs[run - 1]));
  });

  /**
   * A run's name — "6 taksit" — read off {@link allRuns}, so a row asks for no translation of its own
   * on every pass. A run the list does not hold is still named rather than left blank.
   */
  protected runName(count: number): string {
    return this.allRuns()[count - 1]?.label ?? this.t('cardCommission.instalments', { count });
  }

  /**
   * Adds the run the sheet's picker is offering, kept in ascending order so the sheet reads the way a
   * rate card does, and hands the picker back empty — one write, so the row never appears beside a
   * picker still offering it.
   */
  protected addRow(accountId: number): void {
    this.updateSheet(accountId, (sheet) => {
      if (sheet.pendingRun === null) return sheet;

      const added: RateDraft = { instalments: sheet.pendingRun, rate: 0 };

      return {
        ...sheet,
        pendingRun: null,
        rows: [...sheet.rows, added].sort((a, b) => a.instalments - b.instalments),
      };
    });
  }

  /**
   * Drops a run from a sheet.
   *
   * No confirmation: nothing is written until save, and "vazgeç" restores the server's answer whole.
   */
  protected removeRow(accountId: number, instalments: number): void {
    this.updateSheet(accountId, (sheet) => ({
      ...sheet,
      rows: sheet.rows.filter((row) => row.instalments !== instalments),
    }));
  }

  /**
   * Throws the edits away and asks the server again.
   *
   * <p>One method for "vazgeç" and for the load error's retry, because on this screen they are the
   * same act: the form's model is a `linkedSignal` off the resource, so re-fetching is what restores
   * it. Two names for one `reload()` was two places to change when that stopped being true.</p>
   */
  protected reload(): void {
    this.resource.reload();
  }

  /**
   * One terminal's sheet, changed. The sheets around it and the rows left standing are the same
   * objects, so the form keeps what it knows of each — a box already touched stays touched when a
   * run is added above it.
   */
  private updateSheet(accountId: number, change: (sheet: SheetDraft) => SheetDraft): void {
    this.draft.update(({ sheets }) => ({
      sheets: sheets.map((sheet) => (sheet.vaultId === accountId ? change(sheet) : sheet)),
    }));
  }

  /**
   * Sends every terminal's sheet, and reloads on the server's yes.
   *
   * <p>`submitToApi` rather than a bare call: the server names the terminal, the run and the field it
   * refused (`sheets[0].rows[2].rate`), and this is what puts that message under the box that has to
   * change instead of flattening the sheet into one toast.</p>
   */
  private async save(field: FieldTree<CommissionSheets>) {
    // Mapped rather than sent whole: `SheetDraft` carries the bank's name for the heading and the
    // picker's pending run, and the command's own shape has room for neither. Spelled out because
    // TypeScript would not have said so — excess-property checking skips a variable, so the extra
    // fields would have ridden the wire.
    const sheets = this.draft().sheets.map(({ vaultId, rows }) => ({
      vaultId,
      rows: rows.map(ratedRow),
    }));

    const failure = await submitToApi(field, (options) =>
      this.api.saveCardCommissions({ sheets }, options),
    );
    if (failure) return failure;

    this.toast.success(this.t('cardCommission.saved'));
    this.reload();
    return undefined;
  }

  /**
   * Says the first refused rate again in a toast, with the terminal it belongs to.
   *
   * <p>The refusal is already under its own box, which is where it is read. But "Kaydet" sits at the
   * foot of the screen, and with several terminals on the sheet the box that held the save back can
   * be screens above it — a press that would otherwise change nothing and say nothing.</p>
   *
   * <p>Nothing is judged here: it reads what the form already found, and only when a save was held
   * back.</p>
   */
  private announceRefusal(): void {
    for (const sheet of this.commissionForm.sheets) {
      for (const row of sheet.rows) {
        const [refusal] = row.rate().errors();
        if (!refusal) continue;

        const said = this.validation.resolve(refusal, this.runName(row.instalments().value()));
        this.toast.error(`${sheet.bankAccountName().value()} · ${said}`);
        return;
      }
    }
  }
}
