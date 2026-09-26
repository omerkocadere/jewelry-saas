import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
  signal,
} from '@angular/core';
import { form, max, maxLength, min, validate } from '@angular/forms/signals';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import type {
  RecordVaultMovementCommand,
  VaultMovementType,
  VaultSummaryDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import {
  holdingsOf,
  injectQuantityInput,
  stockLess,
  tallyOf,
  valuableRefOf,
  ValuableNamer,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ValuableEntryPanel } from '../valuable-entry/valuable-entry';
import { lineOf, type ValuableLine } from '../valuable-lines/valuable-lines';
import type { HandTypedEntry } from '../vault-movements/transaction-rows';

/**
 * What a person may record against a drawer by hand. Everything else — a fiş line, a transfer, a
 * cancellation — is the consequence of a document, and the backend refuses one typed straight in.
 * Offering it here would be an option that only ever produces an error.
 */
const RECORDABLE_TYPES: VaultMovementType[] = [
  'OpeningBalance',
  'Deposit',
  'Withdrawal',
  'Expense',
];

/** The types that take out of the drawer — the only ones whose lines are capped by what it holds. */
const TAKES_OUT: ReadonlySet<VaultMovementType> = new Set(['Withdrawal', 'Expense']);

/**
 * Record a movement against a drawer: what it started with, something put in, something taken out,
 * or something the shop spent — one valuable, or several at once.
 *
 * <p><b>Several valuables, one movement.</b> "3 çeyrek, 10 yarım, 2 tam" is one opening balance, and
 * it lands as one transaction in the drawer's history with a line per valuable. The lines are filled
 * the counter's way — kind button, tray, tap — by {@link ValuableEntryPanel}, and they are the whole
 * of what is sent.</p>
 *
 * <p><b>A quantity and nothing else.</b> None of these is a trade, so none of them earns or loses the
 * shop anything: there is no price to ask, no rate to type and no value to carry. What the drawer
 * holds is worth what the Kasa screen says it is worth at today's rate.</p>
 *
 * <p>This is also how an admin puts a drawer right after a count: a count records the difference and
 * leaves the drawer alone, and the correction is a withdrawal or a deposit typed here, with the reason
 * in the description.</p>
 *
 * <p>Every quantity is a positive magnitude — direction comes from what kind of movement it is, never
 * from a minus sign. That is the drawer's own rule, and the tray cannot produce anything else.</p>
 *
 * <p><b>A bank account takes an amount, not the palette.</b> It holds exactly one valuable — its own
 * money (`Vault.Holds`) — so every other tile would be an option the server refuses. The same four
 * types apply: the balance it already had when the shop started, money paid in or taken out that no
 * fiş, transfer or collection brought, and a bank charge.</p>
 *
 * <p><b>"Düzelt" is this same dialog, opened on the wrong entry.</b> Given {@link corrects} it starts
 * from what was typed — type, valuables, date, note — and saving records the right entry and takes the
 * wrong one back in one request (`replaces`). The ledger is never edited: the wrong entry stays in the
 * history, marked cancelled, and the right one is an entry of its own.</p>
 */
@Component({
  selector: 'app-vault-movement-dialog',
  imports: [
    AppDialog,
    DatePicker,
    FloatLabel,
    InputNumber,
    Message,
    Select,
    Textarea,
    ValuableEntryPanel,
    SIGNAL_FORM,
  ],
  templateUrl: './vault-movement-dialog.html',
})
export class VaultMovementDialog {
  private readonly api = inject(VaultsService);
  private readonly toast = inject(ToastHelper);
  private readonly namer = inject(ValuableNamer);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly vault = input<VaultSummaryDto | null>(null);
  /** The wrong entry this one replaces — "Düzelt". Null for an ordinary new entry. */
  readonly corrects = input<HandTypedEntry | null>(null);
  readonly recorded = output<void>();

  /**
   * What the entry is seeded from — re-read on every open, and whenever the entry being corrected
   * changes: the dialog outlives any one movement.
   */
  private readonly seed = computed(() => ({ open: this.visible(), entry: this.corrects() }));

  private readonly draft = linkedSignal({
    source: this.seed,
    computation: ({ entry }) => ({
      movementType: entry?.movementType ?? ('Deposit' as VaultMovementType),
      occurredAt: entry ? new Date(entry.occurredAt) : new Date(),
      description: entry?.description ?? '',
      // A bank account's entry is one line of its own money, so its amount is that line's.
      amount: entry?.lines[0]?.quantity ?? (null as number | null),
    }),
  });

  /**
   * The one valuable a bank account holds — its own money — or null for a drawer, which takes the
   * palette.
   */
  protected readonly account = computed<ValuableRef | null>(() => {
    const vault = this.vault();

    return vault?.kind === 'Bank' && vault.currency
      ? valuableRefOf('Cash', { currency: vault.currency })
      : null;
  });

  /** The amount box's name — the account's money, "Türk Lirası", as a palette tile names it. */
  protected readonly accountLabel = computed(() => {
    const account = this.account();

    return account === null ? '' : this.namer.label(account);
  });

  protected readonly quantityInput = injectQuantityInput(
    () => 'Cash',
    () => this.account()?.currency ?? null,
  );

  /** The valuables of this movement — the wrong entry's when correcting one, none otherwise. */
  protected readonly lines = linkedSignal({
    source: this.seed,
    computation: ({ entry }): readonly ValuableLine[] =>
      entry?.lines.map(({ ref, quantity }) => lineOf(ref, quantity, this.namer)) ?? [],
  });

  /** "Hareket Ekle", or which entry is being corrected. */
  protected readonly title = computed(() => {
    const entry = this.corrects();

    return entry
      ? this.t('vaultMovements.correct.title', { number: entry.number })
      : this.t('vault.recordMovement');
  });

  protected readonly typeOptions = computed(() =>
    RECORDABLE_TYPES.map((value) => ({ value, label: this.t(`vault.movementType.${value}`) })),
  );

  /**
   * Whether this movement takes out of the drawer — its own signal, so a keystroke in the description
   * or a new date settles here as "no change" and never reaches {@link stock}, which would otherwise
   * rebuild the holdings and every kind button off them on each one.
   */
  private readonly takesOut = computed(() => TAKES_OUT.has(this.draft().movementType));

  /**
   * What the drawer can give, while this movement takes out of it. A withdrawal of a çeyrek the
   * drawer does not hold is greyed before it is tapped rather than refused after "kaydet"; what is
   * put in is never capped by what is already there.
   *
   * <p>A correction is measured against the drawer as it will stand once the wrong entry is taken
   * back — the server posts that undo in the same save, arrivals first. A ₺500 withdrawal being
   * corrected to ₺4.600 may take the ₺500 it took back out again.</p>
   */
  protected readonly stock = computed(() =>
    this.takesOut() ? withoutEntry(holdingsOf(this.vault()), this.corrects()) : null,
  );

  /** A figure typed in the entry's box and not yet added — see `ValuableEntryPanel.holdingChange`. */
  protected readonly holding = signal(false);

  /** What is sent: the palette's lines, or a bank account's amount as its one line. */
  private readonly sent = computed<readonly ValuableLine[]>(() => {
    const account = this.account();
    if (account === null) return this.lines();

    const amount = this.draft().amount;

    return amount ? [lineOf(account, amount, this.namer)] : [];
  });

  /** Nothing to record until a line exists, and nothing while a typed figure waits to be added. */
  protected readonly canSubmit = computed(() => this.sent().length > 0 && !this.holding());

  protected readonly movementForm = form(
    this.draft,
    (path) => {
      maxLength(path.description, 500);

      // A bank account's amount. Null — a drawer's entry, or a box not yet filled — passes all three.
      min(path.amount, 0.01);
      max(path.amount, MAX_MONEY_AMOUNT);
      validate(path.amount, ({ value }) => {
        const account = this.account();
        const amount = value();
        if (account === null || amount === null) return undefined;

        // Said before "kaydet" rather than refused after it: the message names what the account holds.
        const cap = this.stock()?.quantityOf(account);

        return cap === undefined || amount <= cap
          ? undefined
          : { kind: 'exceedsAccountBalance', available: this.namer.quantity(account, cap) };
      });
    },
    {
      submission: {
        action: async (field) => {
          const vault = this.vault();
          const lines = this.sent();

          if (!vault || lines.length === 0) return undefined;

          const draft = this.draft();
          const corrected = this.corrects();
          const command: RecordVaultMovementCommand = {
            vaultId: vault.id,
            movementType: draft.movementType,
            lines: lines.map(({ ref, quantity }) => ({ ...ref, quantity })),
            occurredAt: draft.occurredAt.toISOString(),
            description: draft.description || null,
            replaces: corrected?.transactionId ?? null,
          };

          const failure = await submitToApi(field, (o) =>
            this.api.recordMovement(vault.id, command, o),
          );

          if (failure) return failure;

          this.toast.success(
            corrected
              ? this.t('vaultMovements.correct.done', { number: corrected.number })
              : this.t('vault.movementRecorded'),
          );
          this.visible.set(false);
          this.recorded.emit();
          return undefined;
        },
      },
    },
  );
}

/**
 * The drawer as it will stand once `entry` is taken back: what it put in is no longer there to give,
 * and what it took out is.
 */
function withoutEntry(held: ValuableStock, entry: HandTypedEntry | null): ValuableStock {
  if (entry === null) return held;

  // What the entry added to the drawer — negative where it took out, so taking it back gives that back.
  const sign = TAKES_OUT.has(entry.movementType) ? -1 : 1;
  const added = entry.lines.map(({ ref, quantity }) => ({ ref, quantity: sign * quantity }));

  return stockLess(
    held,
    tallyOf(added, (line) => line.ref),
  );
}
