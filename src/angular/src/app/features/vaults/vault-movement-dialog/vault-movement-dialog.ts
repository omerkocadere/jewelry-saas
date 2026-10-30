import { NgTemplateOutlet } from '@angular/common';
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
  untracked,
} from '@angular/core';
import { form, maxLength, validate } from '@angular/forms/signals';
import type {
  RecordVaultMovementCommand,
  VaultMovementType,
  VaultSummaryDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { atLeast, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import {
  holdingsOf,
  injectQuantityInput,
  valuableRefOf,
  ValuableNamer,
  type ValuableRef,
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
import { correctionShortfall, TAKES_OUT, withoutEntry } from './correction';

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

/**
 * Record a movement against a drawer: what it started with, something put in, something taken out,
 * or something the tenant spent — one valuable, or several at once.
 *
 * <p><b>Several valuables, one movement.</b> "3 çeyrek, 10 yarım, 2 tam" is one opening balance, and
 * it lands as one transaction in the drawer's history with a line per valuable. The lines are filled
 * the counter's way — kind button, tray, tap — by {@link ValuableEntryPanel}, and they are the whole
 * of what is sent.</p>
 *
 * <p><b>A quantity and nothing else.</b> None of these is a trade, so none of them earns or loses the
 * tenant anything: there is no price to ask, no rate to type and no value to carry. What the drawer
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
 * types apply: the balance it already had when the tenant started, money paid in or taken out that no
 * fiş, transfer or collection brought, and a bank charge.</p>
 *
 * <p><b>"Düzelt" is this same dialog, opened on the wrong entry.</b> Given {@link corrects} it starts
 * from what was typed — type, valuables, date, note — and saving records the right entry and takes the
 * wrong one back in one request (`replaces`). The ledger is never edited: the wrong entry stays in the
 * history, marked cancelled, and the right one is an entry of its own.</p>
 *
 * <p>No upper bound on an amount: the server takes any quantity above nought, and a bank account's
 * opening balance is routinely more than the ₺9.999.999,99 a product price is capped at.</p>
 */
@Component({
  selector: 'app-vault-movement-dialog',
  imports: [
    AppDialog,
    NgTemplateOutlet,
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
      // A bank account's entry is one line of its own money, so its amount is that line's. A drawer's
      // entry fills the palette instead, and seeding the amount box a drawer never shows left rules
      // running on a value nobody could see or fix. Read untracked: which box the entry fills is
      // settled by the vault it opens on, and a reload of that vault must not reset what was typed.
      amount:
        entry && untracked(this.account) !== null
          ? (entry.lines[0]?.quantity ?? null)
          : (null as number | null),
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
   * The drawer as it will stand once the wrong entry is taken back — the server posts that undo in
   * the same save, arrivals first — or as it stands, for an ordinary entry.
   */
  private readonly settled = computed(() =>
    withoutEntry(holdingsOf(this.vault()), this.corrects()),
  );

  /**
   * What the drawer can give, while this movement takes out of it. A withdrawal of a çeyrek the
   * drawer does not hold is greyed before it is tapped rather than refused after "kaydet"; what is
   * put in is never capped by what is already there.
   *
   * <p>A correction is measured against {@link settled}: a ₺500 withdrawal being corrected to ₺4.600
   * may take the ₺500 it took back out again.</p>
   */
  protected readonly stock = computed(() => (this.takesOut() ? this.settled() : null));

  /** A figure typed in the entry's box and not yet added — see `ValuableEntryPanel.holdingChange`. */
  protected readonly holding = signal(false);

  /**
   * What is sent: the palette's lines, or a bank account's amount as its one line.
   *
   * <p>Whatever figure the amount box holds is that line, a typed 0 included: the form refuses a
   * zero, and it can only say so once "kaydet" may be pressed over it. Read as no line at all, a 0
   * would leave the button greyed with nothing on screen to say why.</p>
   */
  private readonly sent = computed<readonly ValuableLine[]>(() => {
    const account = this.account();
    if (account === null) return this.lines();

    const amount = this.draft().amount;

    return amount === null ? [] : [lineOf(account, amount, this.namer)];
  });

  /** Nothing to record until a line exists, and nothing while a typed figure waits to be added. */
  protected readonly canSubmit = computed(() => this.sent().length > 0 && !this.holding());

  /**
   * A valuable of the wrong entry the drawer could not cover once the correction is saved — see
   * {@link correctionShortfall}, which says why the cap on {@link stock} cannot catch it.
   */
  private readonly shortfall = computed(() => {
    const entry = this.corrects();

    return entry === null
      ? null
      : correctionShortfall(this.settled(), entry, this.sent(), this.takesOut());
  });

  protected readonly movementForm = form(
    this.draft,
    (path) => {
      maxLength(path.description, 500);

      // A correction the drawer cannot cover, said before "kaydet" rather than refused after it.
      validate(path, () => {
        const short = this.shortfall();

        return short === null
          ? undefined
          : {
              kind: 'correctionExceedsVaultStock',
              missing: `${this.namer.label(short.ref)} ${this.namer.quantity(short.ref, short.missing)}`,
            };
      });

      // A bank account's amount. Null — a drawer's entry, or a box not yet filled — passes both.
      //
      // `atLeast`, not `min`: `min` also hands the bound to the box, which turns a typed 0 into
      // 0,01 as focus leaves it and records that — a movement of a kuruş nobody typed. The box keeps
      // `[min]="0"`, which only keeps the minus sign out.
      atLeast(path.amount, 0.01);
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
