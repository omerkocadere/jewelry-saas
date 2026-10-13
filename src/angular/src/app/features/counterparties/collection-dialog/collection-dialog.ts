import {
  Component,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
  untracked,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, submit, validate } from '@angular/forms/signals';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CurrentAccountEntryType,
  LedgerDirection,
  LinkedAnswer,
  PostCurrentAccountEntryCommand,
  SettlementUnit,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { isApprovalRequired } from '@shared/compliance/approval';
import { IdentificationFlow } from '@shared/compliance/identification-flow';
import { IdentityDialog } from '@shared/compliance/identity-dialog/identity-dialog';
import { LinkedQuestionDialog } from '@shared/compliance/linked-question-dialog/linked-question-dialog';
import {
  atLeast,
  requiredWhen,
  requiredWhenTouched,
  SIGNAL_FORM,
  submitToApi,
} from '@shared/forms';
import { isMetalUnit, settlementUnitOptions } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { defaultDrawerId } from '@shared/valuables/default-drawer';
import { RememberedDrawer } from '@shared/valuables/remembered-drawer';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import type { CardKind } from '../card-kind';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';

/**
 * What a person may post by hand. A sale or a purchase is a consequence of a document — the backend
 * refuses one typed straight onto the ledger, and offering it here would be an option that only
 * ever produces an error.
 */
const POSTABLE_TYPES: CurrentAccountEntryType[] = [
  'Collection',
  'Payment',
  'Adjustment',
  'OpeningBalance',
];

/**
 * The two that genuinely go either way, and so must be told which. They are also the two that move a
 * balance with no money changing hands, which is why the counter does not post them — the server
 * refuses them to anyone who cannot manage the store.
 */
const TWO_WAY_TYPES = new Set<CurrentAccountEntryType>(['Adjustment', 'OpeningBalance']);

interface EntryDraft {
  entryType: CurrentAccountEntryType;
  unit: SettlementUnit;
  amount: number | null;
  direction: LedgerDirection | null;
  vaultId: number | null;
  /**
   * Null while the box is empty: the date picker writes null when its text is cleared to be retyped,
   * or when what was typed is not a date. Null is what `requiredWhenTouched` refuses.
   */
  occurredAt: Date | null;
  description: string;
}

/**
 * What each kind of card opens on. The shop takes money from a customer and pays a supplier, so the
 * movement it posts there nine times in ten is the one this names — and the other is one tap away. A
 * supplier's card that opened on "Tahsilat" made the shop's own payment a collection: the money went
 * into the drawer, and the debt to the supplier grew instead of shrinking.
 */
const OPENS_ON: Record<CardKind, CurrentAccountEntryType> = {
  customer: 'Collection',
  supplier: 'Payment',
};

const freshDraft = (vaultId: number | null, entryType: CurrentAccountEntryType): EntryDraft => ({
  entryType,
  unit: 'TRY',
  amount: null,
  direction: null,
  vaultId,
  occurredAt: new Date(),
  description: '',
});

/**
 * Post one movement to a customer's current account: money over the counter, money out, a
 * correction, or the balance a customer walked in with.
 *
 * The amount is always a positive magnitude — direction comes from what kind of movement it is,
 * never from a minus sign. That is the ledger's own rule, and it is here because a sign typed into
 * a box is the single easiest way to reverse a balance in silence.
 *
 * <p><b>Money always lands somewhere.</b> A collection or a payment names the drawer it went through
 * or the bank account a havale reached, and the dialog opens on the store's own kasa, so the seller
 * standing at the counter sends it without choosing anything. It used to be optional, and ₺100.000
 * recorded with the box left empty settled a debt and reached no till: the count came out over and
 * nothing said why.</p>
 */
@Component({
  selector: 'app-collection-dialog',
  imports: [
    AppDialog,
    DatePicker,
    FloatLabel,
    IdentityDialog,
    InputNumber,
    LinkedQuestionDialog,
    Message,
    Select,
    Textarea,
    SIGNAL_FORM,
  ],
  templateUrl: './collection-dialog.html',
})
export class CollectionDialog {
  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(CurrentAccountsService);
  private readonly vaults = inject(VaultsService);
  private readonly bankAccounts = inject(BankAccountsService);
  private readonly session = inject(SessionStore);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly counterpartyId = input.required<number>();
  readonly counterpartyName = input<string>('');

  /** Whose card this is: decides which movement the dialog opens on — see {@link OPENS_ON}. */
  readonly kind = input<CardKind>('customer');

  readonly posted = output<void>();

  /**
   * The customer's identity, or the question whether earlier transactions are linked, when a collection or a payment
   * reaches the threshold (Tedbirler Yön. md. 5). Only the server can say so: it adds the customer's earlier
   * transactions up. Each answer posts the same entry again with what was taken, and the server judges it again.
   */
  protected readonly identification = new IdentificationFlow();

  /** The owner has to approve this customer before the entry can be posted (a screening held them). */
  protected readonly approvalHeld = linkedSignal<boolean, boolean>({
    source: this.visible,
    computation: () => false,
  });

  constructor() {
    // Nothing taken for one opening carries into the next.
    effect(() => {
      if (!this.visible()) untracked(() => this.identification.reset());
    });

    // "Not linked" answered a question about the sum that was asked about. Another amount is another sum.
    effect(() => {
      this.amount();
      this.unit();
      this.entryType();
      untracked(() => this.identification.forgetAnswer());
    });
  }

  protected onLinkedAnswer(answer: LinkedAnswer): void {
    if (this.identification.answerLinked(answer, this.counterpartyId()))
      void submit(this.entryForm);
  }

  protected onIdentified(verificationId: number): void {
    this.identification.identified(verificationId, this.counterpartyId());
    void submit(this.entryForm);
  }

  // ── Where the money can go ──────────────────────────────────────────────
  // Both only once the dialog opens: a list fetched behind a closed dialog is a request per screen
  // that renders one.

  private readonly vaultOptions = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.vaults.getVaultOptions(),
  });

  /** Names only, to every role — a seller records where a havale landed and never reads a balance. */
  private readonly accountsResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
    stream: () => this.bankAccounts.getBankAccounts(),
  });

  /**
   * Read through `valueOr`: an errored resource throws from `value()`, so `?? []` never runs and the
   * throw lands inside change detection, taking the dialog down instead of leaving the select empty.
   */
  private readonly vaultList = valueOr(this.vaultOptions, []);
  private readonly accountList = valueOr(this.accountsResource, []);

  /**
   * The drawers this person works — assigned to, or their own store's kasa. The same answer the post
   * asks the server for, so a drawer offered here is one the post will take.
   */
  private readonly drawers = computed(() =>
    this.vaultList().filter((v) => v.kind === 'Drawer' && v.canWork),
  );

  private readonly rememberedDrawer = inject(RememberedDrawer);

  /**
   * Where the dialog opens: the store's kasa, or for an admin across branches the drawer they last sold
   * from here — the same start the till makes, see {@link defaultDrawerId}.
   */
  private readonly startOn = computed(() =>
    defaultDrawerId(this.drawers(), this.rememberedDrawer.id()),
  );

  /**
   * The form's model. A `linkedSignal` on the dialog opening and on the drawer it starts on: a fresh
   * draft each time the dialog opens, on the movement the card's kind calls for, and — because the drawer list lands a moment after that — the
   * kasa filled in when it does, without touching anything the seller has typed meanwhile or a
   * drawer they already picked.
   */
  private readonly draft = linkedSignal<{ open: boolean; startOn: number | null }, EntryDraft>({
    source: () => ({ open: this.visible(), startOn: this.startOn() }),
    computation: (source, previous) =>
      previous && previous.source.open === source.open
        ? { ...previous.value, vaultId: previous.value.vaultId ?? source.startOn }
        : freshDraft(source.startOn, OPENS_ON[this.kind()]),
  });

  // The three fields the rest of the dialog is derived from, each its own signal: a keystroke in the
  // amount or the description changes none of them, so nothing below is rebuilt for it.
  private readonly entryType = computed(() => this.draft().entryType);
  private readonly amount = computed(() => this.draft().amount);
  private readonly unit = computed(() => this.draft().unit);
  private readonly vaultId = computed(() => this.draft().vaultId);

  /** Only the two correction types ask for a direction — see {@link TWO_WAY_TYPES}. */
  protected readonly needsDirection = computed(() => TWO_WAY_TYPES.has(this.entryType()));

  /**
   * Whether money changed hands, and so must name where it went.
   *
   * A correction moves no money, and a drawer has no row that means "has gram" — the customer hands
   * over 22-karat scrap, which is a different fact from the fine grams it settles, and the fiş is
   * what records it. The backend refuses a drawer for both, so the picker is not offered.
   */
  protected readonly canNameVault = computed(
    () => !this.needsDirection() && !isMetalUnit(this.unit()),
  );

  /**
   * The drawers first, then the shop's accounts in the entry's own currency. An account holds only
   * its own money, so a dollar account offered for a lira collection would be a choice that could
   * only be refused.
   */
  protected readonly vaultGroups = computed(() => {
    const unit = this.unit();

    return [
      {
        label: this.t('currentAccount.vaultGroup.drawers'),
        items: this.drawers().map((v) => ({ value: v.id, label: vaultOptionLabel(v) })),
      },
      {
        label: this.t('currentAccount.vaultGroup.bankAccounts'),
        items: this.accountList()
          .filter((a) => a.isActive && a.currency === unit)
          .map((a) => ({ value: a.id, label: a.name })),
      },
    ].filter((group) => group.items.length > 0);
  });

  /**
   * The vault the post names — only one still on offer. An account picked before the currency
   * changed is no longer a place this money can go; sending nothing lets the server say "pick one"
   * against the field that is now visibly empty.
   */
  private readonly namedVaultId = computed(() => {
    const vaultId = this.vaultId();
    const offered = this.vaultGroups().some((g) => g.items.some((i) => i.value === vaultId));

    return this.canNameVault() && offered ? vaultId : null;
  });

  /** Collections and payments for everyone; the supervised pair only for whoever manages the store. */
  protected readonly typeOptions = computed(() =>
    POSTABLE_TYPES.filter(
      (value) => this.session.canManageStore() || !TWO_WAY_TYPES.has(value),
    ).map((value) => ({
      value,
      label: this.t(`currentAccount.entryType.${value}`),
    })),
  );

  /**
   * Money for everyone; has and has gümüş only for whoever manages the store. A gram debt is settled on a
   * fiş, where the metal handed over is recorded — typed here it moves no drawer, so it is a correction
   * and the server refuses it to the counter like one.
   */
  protected readonly unitOptions = computed(() =>
    settlementUnitOptions(this.t).filter(
      (option) => this.session.canManageStore() || !isMetalUnit(option.value),
    ),
  );

  protected readonly directionOptions = computed(() =>
    (['Debit', 'Credit'] as LedgerDirection[]).map((value) => ({
      value,
      label: this.t(`currentAccount.direction.${value}`),
    })),
  );

  protected readonly entryForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.amount);
      // A positive magnitude only. A zero entry moves no balance and adds a line to every statement
      // from here on; a negative one is direction smuggled into the sign.
      //
      // `atLeast`, not `min`: `min` also hands the bound to the box, which turns a typed 0 into
      // 0,01 as focus leaves it and posts that — a kuruş collected that nobody typed. The box keeps
      // `[min]="0"`, which only keeps the minus sign out.
      atLeast(path.amount, 0.01);
      maxLength(path.description, 500);

      // The box opens on today, so it is only ever empty because the seller cleared it. Said under
      // the box rather than quietly posted as "now": the seller emptied it to type another day.
      requiredWhenTouched(path.occurredAt);

      // The server's rule, mirrored so the seller reads it under the box rather than after a round
      // trip. Normally already met: the kasa is filled in the moment the list lands.
      requiredWhen(path.vaultId, () => this.canNameVault(), 'vaultRequired');

      // Better a field error than a guess: neither debit nor credit is the safe default for a
      // correction, and the wrong guess reverses a balance with nothing downstream able to notice.
      validate(path.direction, ({ value, valueOf }) =>
        TWO_WAY_TYPES.has(valueOf(path.entryType)) && value() === null
          ? { kind: 'directionRequired' }
          : undefined,
      );
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();

          const counterpartyId = this.counterpartyId();
          const identified = this.identification.extrasFor(counterpartyId);
          this.approvalHeld.set(false);

          const command: PostCurrentAccountEntryCommand = {
            counterpartyId,
            unit: draft.unit,
            amount: draft.amount ?? 0,
            entryType: draft.entryType,
            // Sent only where it means something. The backend ignores it on the other types, but a
            // payload that claims a direction a Collection does not have reads as a bug later.
            direction: TWO_WAY_TYPES.has(draft.entryType) ? draft.direction : null,
            // Never null here — the form refuses an empty box before the action runs — but written
            // so a null could not throw inside a submit action, where the rejection is swallowed and
            // the dialog just sits there. The server reads null as "now".
            occurredAt: draft.occurredAt?.toISOString() ?? null,
            // Naming a vault moves it — see namedVaultId for what is sent when nothing valid is.
            vaultId: this.namedVaultId(),
            description: draft.description || null,
            identityVerificationId: identified.identityVerificationId,
            linkedAnswer: identified.linkedAnswer,
          };

          const failure = await submitToApi(
            field,
            (o) => this.api.postEntry(counterpartyId, command, o),
            (error) => {
              // The owner has to approve this customer first. Nothing was posted; the toast says it once and this
              // keeps saying it where the seller is looking.
              if (isApprovalRequired(error)) this.approvalHeld.set(true);
              // The customer's identity is asked for. Nothing was posted; the dialog that opens answers it, and its
              // answer posts this entry again.
              else this.identification.take(error);
            },
          );

          if (failure) return failure;

          this.toast.success(this.t('currentAccount.posted'));
          this.visible.set(false);
          this.posted.emit();
          return undefined;
        },
      },
    },
  );
}
