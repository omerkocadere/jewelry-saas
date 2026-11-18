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
import { form, maxLength } from '@angular/forms/signals';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import type {
  BankAccountDto,
  BankCardCommissionsDto,
  CommissionBearer,
  DisplayCurrency,
  Karat,
  PriceBasis,
  SettlementUnit,
  TenderKind,
} from '@core/api/models';
import { MAX_COMMISSION_RATE, MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { valueOr } from '@core/utils/resource-value';
import { atLeast, atMost, requiredWhen, requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { AppDialog, Explain } from '@shared/ui';
import {
  defaultPurity,
  kindLabelKey,
  needsCoin,
  ValuableNamer,
  valuableRefOf,
  type ValuableEntry,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import {
  allowsInstalments,
  cardSettlement,
  lineTotalOf,
  monthlyInstalmentOf,
  settlesAtABank,
  seededQuantity,
  tenderAsset,
  tenderValuableKind,
  type DraftTender,
  type LineLock,
} from '../shared/sale-draft';
import { ValuableLineFields } from '../shared/valuable-line-fields/valuable-line-fields';
import { injectValuableQuote } from '../shared/valuable-quote';

/**
 * The run every terminal takes, whatever its sheet says.
 *
 * <p><b>Tek çekim is not an instalment plan — it is the absence of one.</b> Nobody filling in what a
 * terminal charges *per instalment run* thinks to enter a row for it, and the sheets in the wild say
 * so: of this tenant's two terminals one carries a single-charge row and the other lists 3, 6 and 9.
 * Read as the whole menu, that second sheet took the commonest card sale a jeweller makes off the
 * screen altogether — the seller could not ring it up at any price.</p>
 *
 * <p>So it is offered unconditionally, and the sheet is left to answer only what it costs. A
 * terminal with no row for it opens with the rate blank for the seller to type, exactly as an
 * unconfigured terminal always has.</p>
 */
const SINGLE_CHARGE = 1;

/**
 * What else to offer when the chosen terminal has no commission sheet yet.
 *
 * <p>Not the list any bank sells — no list is, which is why the sheet exists. This is the smallest
 * set that keeps a tenant selling on the day it starts using the app, before anyone has been to
 * `/admin/card-commissions`. The rate stays blank and the seller types it, exactly as before.</p>
 *
 * <p>{@link SINGLE_CHARGE} is deliberately not repeated here. It is offered against every sheet,
 * configured or not, so a second listing would be a second place to change one rule.</p>
 */
const UNCONFIGURED_RUNS = [2, 3, 6, 9, 12] as const;

/**
 * What the card section of the dialog is showing.
 *
 * <p>One value, so the states cannot overlap or race — see {@link TenderDialog.cardStage}.</p>
 */
type CardStage = 'loading' | 'noTerminal' | 'chooseTerminal' | 'terms';

/**
 * What a line is seeded from: the opening, the kind pressed, the row or tile it opens for, and the
 * money the fiş is written in — which a new line opens in.
 */
interface TenderSeed {
  readonly visible: boolean;
  readonly kind: TenderKind;
  readonly editing: DraftTender | null;
  readonly start: ValuableEntry | null;
  readonly documentCurrency: DisplayCurrency;
  /** The tenant's only terminal, where this line would be booked at one — `TenderDialog.soleTerminal`. */
  readonly soleTerminal: number | null;
}

/** The line as its form holds it, every box of it — a box nobody has filled is null. */
interface TenderLine {
  readonly currency: SettlementUnit;
  readonly purity: Karat;
  readonly goldCoinId: number | null;
  readonly quantity: number | null;
  readonly basis: PriceBasis;
  readonly price: number | null;
  readonly instalments: number | null;
  readonly commissionRate: number | null;
  readonly commissionBearer: CommissionBearer | null;
  readonly settlementVaultId: number | null;
  readonly description: string;
}

/**
 * Whether two seeds are the same line being built: the same opening, on the same kind, for the
 * same row or tile, on a fiş in the same money. What may still differ is what the tenant's lists
 * have had time to say.
 */
function isSameLine(one: TenderSeed, other: TenderSeed): boolean {
  return (
    one.visible === other.visible &&
    one.kind === other.kind &&
    one.editing === other.editing &&
    one.start === other.start &&
    one.documentCurrency === other.documentCurrency
  );
}

/**
 * One line of what the till is taking in, asked in full — notes, a card slip, a wire, or metal over
 * the counter.
 *
 * <p><b>Where a tender needs more than a tap.</b> Metal and counter cash go in from the tray under the
 * kind buttons at the board's price. This dialog is what a card and a wire always open, because each
 * names an account and a card its terms; it is where a taken line is reopened to argue its price; and
 * it is where a tile nothing quotes arrives, through {@link start}, for the seller to price by hand.</p>
 *
 * <p>The kind is the icon the seller pressed, so it is never asked again; the picker is left with
 * the one detail that kind still needs.</p>
 *
 * <p>Pricing and the par-money rule live in {@link injectValuableQuote}, shared with the sell side —
 * they were duplicated here, and the copy had drifted. What stays here is what a <i>tender</i> is:
 * instalments, whose commission it is, and which account a wire landed in.</p>
 */
@Component({
  selector: 'app-tender-dialog',
  imports: [
    AppDialog,
    Explain,
    FloatLabel,
    InputNumber,
    Message,
    SIGNAL_FORM,
    Select,
    SelectButton,
    SettlementPipe,
    Skeleton,
    ValuableLineFields,
    ValuablePicker,
  ],
  templateUrl: './tender-dialog.html',
})
export class TenderDialog {
  // Read by the commission-rate input, which is this dialog's own field.
  protected readonly locale = inject(LOCALE_ID);
  private readonly bankAccounts = inject(BankAccountsService);
  private readonly cardCommissions = inject(CardCommissionsService);
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly tenderKind = input.required<TenderKind>();
  readonly currency = input.required<DisplayCurrency>();

  /**
   * The row being corrected, or null while a new one is being built.
   *
   * <p>Part of the re-seeding source as well as its input, so opening the dialog on a second row
   * while it is already up refills every field rather than leaving the first row's numbers
   * behind.</p>
   */
  readonly editing = input<DraftTender | null>(null);

  /**
   * The valuable a new line opens on, and how much of it — a tile tapped while nothing quoted it. See
   * the twin in `ItemDialog`.
   */
  readonly start = input<ValuableEntry | null>(null);

  /**
   * What to put in the amount box when a *new* money tender opens — what the customer still owes.
   *
   * <p>This is the line that closes most fişler: the goods are agreed and the figure to type is
   * already on the screen the seller is looking at. Only money, and only money in the document's
   * own currency — see {@link seededQuantity}.</p>
   */
  readonly suggestedQuantity = input<number | null>(null);

  /**
   * The basket's rate lock as this dialog is shown it — `SaleDraft.lineLock`: the lock its quote is
   * asked on and waits for, whether one is on its way, and whether the rate has to be renewed
   * first. One object of signals rather than three values handed down — see the twin in
   * `ItemDialog` for what the values cost, and for why what the quote says about its lock is said
   * to this object and not through an output.
   */
  readonly lock = input.required<LineLock>();

  /** The finished line — appended, or written back over the original, as the caller decides. */
  readonly saved = output<DraftTender>();

  protected readonly labelKey = kindLabelKey;

  /** The substance behind the instrument — a card slip and a banknote are both money. */
  protected readonly valuableKind = computed(() => tenderValuableKind(this.tenderKind()));

  protected readonly needsCard = computed(() => allowsInstalments(this.tenderKind()));

  /** What the line comes to, by whichever figure the seller chose to type. */
  protected readonly lineTotal = computed(() =>
    lineTotalOf(
      this.tenderForm.basis().value(),
      this.tenderForm.quantity().value(),
      this.tenderForm.price().value(),
    ),
  );

  /**
   * The two figures the amount box does not state: what to key into the terminal, and what the tenant
   * is left with. Null until there is a commission to apply — see {@link cardSettlement}.
   *
   * <p>Live off the form rather than computed on save, because it is the number the seller reads out
   * to the customer <i>while</i> agreeing the terms: switching the bearer from "Mağaza" to "Müşteri"
   * is exactly the moment the charge changes, and a figure that only appeared on the fiş would arrive
   * after the card had already been swiped.</p>
   */
  protected readonly settlement = computed(() =>
    cardSettlement(
      this.lineTotal(),
      this.tenderForm.commissionRate().value(),
      this.tenderForm.commissionBearer().value(),
    ),
  );

  /**
   * What each month costs, or null on a single charge.
   *
   * <p>Divides the <b>charged</b> figure, which on a customer-borne card is not the line — and it is
   * the charge the bank splits. Falls back to the line while there is no commission to apply, so a
   * 0% six-month run still prints its monthly figure: that is the number the customer asks for, and
   * it does not depend on anyone taking a cut.</p>
   */
  protected readonly monthly = computed(() =>
    monthlyInstalmentOf(
      this.settlement()?.charged ?? this.lineTotal(),
      this.tenderForm.instalments().value(),
    ),
  );

  protected readonly needsBank = computed(() => settlesAtABank(this.tenderKind()));

  /** Drives the dialog's own wording: a row being corrected is not a row being added. */
  protected readonly isEditing = computed(() => this.editing() !== null);

  /**
   * The tenant's only terminal, for a new line that settles at a bank — and null for every other
   * line: a row being corrected already carries what it was booked against, an account since closed
   * included; cash and metal name no bank; and a tenant with several terminals has a question to ask.
   *
   * <p>Naming a bank on every card line is right for a tenant with three POS and pure friction for the
   * many with one. A select holding a single option asks a question with one answer, so it is
   * answered — and the field stays on screen, because a tenant that adds a second terminal has to see
   * where the first one was going.</p>
   */
  private readonly soleTerminal = computed(() => {
    const options = this.accountOptions();

    return !this.isEditing() && this.needsBank() && options.length === 1 ? options[0].value : null;
  });

  private readonly draft = linkedSignal<TenderSeed, TenderLine>({
    // Re-seeded on the kind, the row and the tile as well as on open: pressing a different icon
    // while the dialog is up has to reset the karat and the price, or a scrap line silently becomes
    // a coin line at scrap's price — and moving to another row has to bring that row's own numbers
    // with it. The tenant's only terminal is read here too, and is the one source that re-seeds
    // nothing: see the computation.
    source: () => ({
      visible: this.visible(),
      kind: this.tenderKind(),
      editing: this.editing(),
      start: this.start(),
      documentCurrency: this.currency(),
      soleTerminal: this.soleTerminal(),
    }),
    computation: (seed, previous) => {
      // The account list landing under a line already begun — a cold till, "Kart" pressed in its
      // first second — is no reason to start that line over. Whatever has been typed stays, and
      // only the answer the list brought is written in.
      const line =
        previous !== undefined && isSameLine(previous.source, seed)
          ? previous.value
          : this.blankLine(seed);

      // The only terminal is part of the line from the pass it is seeded in. Written in afterwards
      // by an effect, it left a frame between the line and its one answer for the card section to
      // wait out — and every opening after the first had to bring that effect back to life.
      return line.settlementVaultId === null && seed.soleTerminal !== null
        ? { ...line, settlementVaultId: seed.soleTerminal }
        : line;
    },
  });

  /** The line a seed opens on, before the tenant's lists have said anything about it. */
  private blankLine({ editing, start, documentCurrency }: TenderSeed): TenderLine {
    if (editing !== null) {
      return {
        currency: editing.currency ?? 'TRY',
        purity: editing.purity ?? defaultPurity(this.valuableKind()),
        goldCoinId: editing.goldCoinId,
        quantity: editing.quantity,
        basis: editing.basis,
        price: editing.price,
        instalments: editing.card?.instalments ?? 1,
        commissionRate: editing.card?.commissionRate ?? null,
        commissionBearer: editing.card?.bearer ?? null,
        settlementVaultId: editing.settlementVaultId ?? null,
        description: editing.description ?? '',
      };
    }

    // The fiş's own money, not a hard-coded lira — see the twin note in `ItemDialog`. A USD tenant
    // opened every tender in TRY, which is never at par with its own document, so the box that is
    // meant to arrive holding what the customer still owes always came up empty.
    const currency: SettlementUnit = start?.ref.currency ?? documentCurrency;

    return {
      currency,
      // A tile names the karat; otherwise the kind names it outright — a gram altın tender opens on
      // 24K, a silver bar on 999. See `defaultPurity`.
      purity: start?.ref.purity ?? defaultPurity(this.valuableKind()),
      goldCoinId: start?.ref.goldCoinId ?? null,
      quantity:
        start?.quantity ??
        seededQuantity(this.valuableKind(), currency, documentCurrency, this.suggestedQuantity),
      basis: 'PerUnit',
      price: null,
      instalments: 1,
      commissionRate: null,
      // Deliberately unset. It used to open on "Mağaza", so a seller who typed a rate and saved
      // without touching the select silently signed the tenant up for the fee — on the one field
      // whose own docblock calls it "a real negotiation at the counter, not a setting". Asked
      // rather than assumed; `requiredWhen` below makes it a question the moment a rate exists.
      commissionBearer: null,
      settlementVaultId: null,
      description: '',
    };
  }

  protected readonly tenderForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.quantity);
      requiredWhenTouched(path.price);

      // `atLeast` and `atMost`, not `min` and `max`, for every bound here: those also hand the
      // bound to the box, which turns a figure typed outside it into the bound as focus leaves —
      // an amount of 0 became 0,01, a mistyped 20000000 became 9.999.999,99, and the line was
      // saved. A figure outside its bounds is refused, and stays as typed.
      atLeast(path.quantity, 0.01);
      // On a money tender the quantity *is* the amount — its unit price is 1 — so this is the box a
      // mistyped 20000000 lands in, and the server bounds it. Without the mirror the fiş was refused
      // after it was finished, with the error on the document rather than on the field.
      atMost(path.quantity, MAX_MONEY_AMOUNT);

      // Zero is allowed. A commission-free card and a gift are both real; negative would be a refund
      // smuggled into a tender line, where nothing reverses it.
      atLeast(path.price, 0);
      // Mirrors the ceiling `CompleteSaleDocumentCommandValidator` now applies to every line.
      atMost(path.price, MAX_MONEY_AMOUNT);
      maxLength(path.description, 500);

      // Gated on touched by `requiredWhen`: PrimeNG paints p-invalid straight from invalid(), so a
      // bare conditional validate turns the select red the moment the dialog opens on that shape.
      requiredWhen(path.goldCoinId, () => needsCoin(this.valuableKind()), 'coinRequired');
      requiredWhen(path.settlementVaultId, () => this.needsBank(), 'bankAccountRequired');
      // ── A card states its commission, under every condition ──
      //
      // Both, unconditionally, for any card line. Every earlier attempt at this was conditional —
      // required only once a sheet existed, or only once the rate was above zero — and each
      // condition turned out to be a door the line could still leave blank through: an unconfigured
      // terminal, or a rate that never filled because the terminal itself had not been answered.
      // A commission-free card is spelled `0`, which is a statement; blank is the absence of one,
      // and the fiş then records a card the tenant knows nothing about.
      //
      // With a sheet neither costs the seller anything: the rate arrives filled and the bearer is
      // the one genuine question at the counter.
      requiredWhen(path.commissionRate, () => this.needsCard(), 'commissionRateRequired');
      requiredWhen(path.commissionBearer, () => this.needsCard(), 'commissionBearerRequired');
      // The bounds are the form's, and the box is handed no ceiling at all. A bound on the input
      // clamps silently — as a `[max]` attribute, and just the same as `max()` here, which hands
      // its bound to the box — so a typed or pasted 150 became 99,99 and was saved with nothing
      // said. `atMost` refuses it: the 150 stays in the box and the message names the ceiling. The
      // box keeps `[min]="0"`, which only keeps the minus sign out.
      //
      // The ceiling mirrors `SaleTenderCardTerms.CommissionRateCeiling`, the same one the
      // commission sheet enforces — the input used to stop at 100 while the sheet stopped at
      // 99,99, and 100% is a rate no customer-borne line has an answer for.
      atLeast(path.commissionRate, 0);
      atMost(path.commissionRate, MAX_COMMISSION_RATE);
      // Kept alongside {@link instalmentFallback}, which is what actually makes it always answered.
      // The validator is the guarantee: a run this terminal does not sell must not leave the dialog,
      // whatever a future edit to the fallback does.
      requiredWhen(path.instalments, () => this.needsCard(), 'instalmentsRequired');
    },
    {
      // No API call — this appends to the in-memory basket — but the action still has to live here:
      // `FormRoot` only runs the framework's `submit()`, which marks the whole tree touched before
      // checking validity, when a submission action is configured. A hand-rolled `(submit)` on the
      // form fires without ever touching the fields, so an empty required box never turns red. This
      // dialog had exactly that, and its required boxes stayed white.
      submission: { action: async () => this.saveLine() },
    },
  );

  // The tenant is buying: a tender is metal or money walking in.
  /**
   * The money the line itself is in, for a cash line — the banknote the customer is handing over,
   * which is not necessarily the one the fiş is written in.
   */
  protected readonly assetCurrency = computed(() => this.draft().currency);

  protected readonly quote = injectValuableQuote(
    {
      visible: this.visible,
      kind: this.valuableKind,
      currency: this.assetCurrency,
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Buy',
      quoteIn: this.currency,
      lock: this.lock,
    },
    {
      value: computed(() => this.draft().price),
      /**
       * A line already in the basket counts as negotiated, and so does a lot price — see the twin
       * note in `ItemDialog`.
       *
       * <p>Without the second clause, opening a tender to fix its instalments would silently replace
       * the rate the two of them agreed with whatever the feed says now.</p>
       *
       * <p>A lot price is never the feed's to fill either. The quote answers "what is one gram
       * worth", which is a rate; writing it into a box the seller has switched to mean the whole
       * line would replace the 10.000 they agreed with a per-gram figure and call it a market
       * price.</p>
       */
      dirty: computed(
        () => this.tenderForm.price().dirty() || this.isEditing() || this.draft().basis === 'Lot',
      ),
      set: (price) => this.draft.update((draft) => ({ ...draft, price })),
    },
  );

  // ── Options ──────────────────────────────────────────────────
  /**
   * Every terminal's sheet.
   *
   * <p><b>Fetched with the counter, not with the first card line.</b> This dialog is mounted once per
   * POS screen, so the gate that used to sit here bought nothing — it did not save a request per
   * open, it only moved the one request to the moment the seller was waiting on it, which is what
   * made the answer arrive after the dialog had already drawn a guess. The counter is opened once and
   * sold from all day; the list is small and cached server-side under its own tag.</p>
   */
  private readonly commissions = rxResource({
    params: () => ({}),
    stream: () => this.cardCommissions.getCardCommissions(),
  });

  private readonly commissionSheets = valueOr<BankCardCommissionsDto[], BankCardCommissionsDto[]>(
    this.commissions,
    [],
  );

  /**
   * The one thing the card section is allowed to be at any instant.
   *
   * <p><b>Why a single state and not four conditions.</b> Everything under the terminal — the runs on
   * offer, the rate, whether a sheet exists at all — is read from two lists that arrive over the
   * wire, and from a draft that is re-seeded on open. Asking each question separately meant each one
   * answered from whatever had landed so far, so the section drew a true-for-now statement and then
   * replaced it: "pick a POS" over a line that already named one, "no sheet for this POS" over a
   * terminal whose sheet was still in flight, a fallback run list swapped for the real one under the
   * seller's finger. Every previous fix guarded one of those doors and left the others open.</p>
   *
   * <p>So <b>nothing is claimed until everything it depends on has settled</b>. `loading` outranks
   * every other answer. A tenant's only terminal is in the line from the pass that line is seeded in
   * ({@link soleTerminal}), so the list arriving and its one answer are never two frames. The
   * section therefore only ever makes one transition, from waiting to the answer, and never
   * contradicts itself.</p>
   */
  protected readonly cardStage = computed<CardStage>(() => {
    // Nothing is claimed while the panel is shut, and this is the half of the fix that is easy to
    // miss: `p-dialog` keeps its content alive between openings, so closing re-seeds the draft to a
    // blank new line and leaves the section sitting on "pick a POS" — off screen, but rendered. The
    // next opening then had to take that message away, and `p-message` animates its exit, so the
    // seller watched a prompt fade off a row that had named its terminal all along. A stage that is
    // only ever `loading` while closed has nothing to withdraw, and the skeleton it draws instead
    // does not animate.
    if (!this.visible()) return 'loading';

    if (this.accounts.isLoading() || this.commissions.isLoading()) return 'loading';

    if (this.accountOptions().length === 0) return 'noTerminal';

    return this.draft().settlementVaultId === null ? 'chooseTerminal' : 'terms';
  });

  /** The chosen terminal has no sheet, so the seller is typing the rate from memory. */
  protected readonly terminalUnconfigured = computed(
    () => this.cardStage() === 'terms' && this.sheet().length === 0,
  );

  /** The chosen terminal's rows. Empty until a bank is picked, or when it has no sheet. */
  private readonly sheet = computed(() => {
    const accountId = this.draft().settlementVaultId;
    if (accountId === null) return [];

    return this.commissionSheets().find((s) => s.vaultId === accountId)?.rows ?? [];
  });

  /**
   * The runs this terminal sells, plus whatever the row being corrected already says.
   *
   * <p><b>The row's own count is always in the list.</b> `p-selectbutton` with `allowEmpty` false and
   * no matching option renders nothing selected while the model still holds the value — so an 18-run
   * line opened for a price correction lost its instalments silently, and saving wrote back whatever
   * the seller happened to press next. A stored value is a fact about a fiş; the sheet is a menu.</p>
   *
   * <p>Falls back to {@link UNCONFIGURED_RUNS} while the terminal has no sheet, so a tenant still sells
   * on the day it installs the app.</p>
   */
  protected readonly instalmentOptions = computed(() => {
    const configured = this.sheet().map((row) => row.instalments);
    const offered = configured.length > 0 ? configured : [...UNCONFIGURED_RUNS];
    const editing = this.editing()?.card?.instalments;

    // The single charge first and unconditionally — see SINGLE_CHARGE. After it, what this terminal
    // sells, and then the stored run so a corrected row never points at an option that is not there.
    const runs = new Set<number>([SINGLE_CHARGE, ...offered]);
    if (editing != null) runs.add(editing);

    return [...runs].sort((a, b) => a - b).map((value) => ({ value, label: `${value}` }));
  });

  /** The sheet's answer for the run now selected, or null when it has nothing to say. */
  private readonly quotedRate = computed(() => {
    const instalments = this.draft().instalments;
    if (instalments === null) return null;

    return this.sheet().find((row) => row.instalments === instalments)?.rate ?? null;
  });

  /**
   * Fills the rate in from the sheet, and stops the moment the seller disagrees with it.
   *
   * <p>The same rule {@link injectValuableQuote} applies to a price: a figure a person typed is an
   * answer, and a feed must not overwrite an answer. `dirty` separates the two, which is also why a
   * row opened for correction is left alone — its rate came from a person once already.</p>
   *
   * <p><b>An unquoted run clears the box rather than leaving the last one's rate sitting in it.</b>
   * Now that {@link SINGLE_CHARGE} is offered against every sheet, a terminal can hold a run it has
   * no row for; without the clear, a seller moving from "3" to "1" on this tenant's own Kuveyt sheet
   * would have carried 4,50% onto a single charge and billed somebody for it. A rate the seller
   * typed is still an answer and is still left alone — that is what `dirty` is for.</p>
   *
   * <p><b>An effect, because the rule reads the form.</b> Whether the box has been typed in is the
   * form's own state, and a form's state cannot be read while its model is being derived — the form
   * reads that model to know its fields, so the two would chase each other. This therefore cannot
   * be part of {@link draft}'s own derivation, as {@link soleTerminal} is: it follows the model from
   * outside, tracks only the sheet's answer, and writes under `untracked` so its own write never
   * brings it back.</p>
   */
  private readonly quotedRateFill = effect(() => {
    const quoted = this.quotedRate();

    untracked(() => {
      if (this.isEditing() || this.tenderForm.commissionRate().dirty()) return;
      if (this.draft().commissionRate === quoted) return;

      this.draft.update((draft) => ({ ...draft, commissionRate: quoted }));
    });
  });

  protected readonly bearerOptions = computed(() =>
    (['Store', 'Customer'] as const).map((value) => ({
      value,
      label: this.t(`sale.commissionBearer.${value}`),
    })),
  );

  // With the counter, on {@link commissions}' reasoning: one request per POS screen either way, and
  // this way it is finished before anyone presses "Kart".
  private readonly accounts = rxResource({
    params: () => ({}),
    stream: () => this.bankAccounts.getBankAccounts(),
  });

  /**
   * Keeps the selected run inside what this terminal actually sells.
   *
   * <p>`p-selectbutton` with `allowEmpty` false and no matching option renders nothing selected while
   * the model still holds its value, so the seller sees an unanswered row and the fiş is written for
   * a run nobody chose. Snapping to the shortest offered run answers it outright and leaves the
   * seller one tap from any other.</p>
   *
   * <p>Rarely reached now that {@link SINGLE_CHARGE} is in every menu and every new line opens on
   * it. What is left is a run of null, and a stored run that has somehow left the list — kept as the
   * guard for those rather than deleted, because the failure it prevents is a fiş written for a
   * figure the seller never saw.</p>
   *
   * <p><b>An effect, because what moves the menu is this line's own terminal.</b> A linked signal
   * is derived again when its sources move, never on a write to itself — and the seller picking
   * another terminal is exactly such a write. So the run cannot be settled inside {@link draft}'s
   * derivation either; it is put right from outside, in the same pass.</p>
   *
   * <p>Not gated on `isEditing`, unlike {@link soleTerminal}: a stored run is always in
   * {@link instalmentOptions} by construction, so a row being corrected never matches this
   * condition — and if it somehow did, the row would be pointing at a run that no longer exists.</p>
   */
  private readonly instalmentFallback = effect(() => {
    const options = this.instalmentOptions();
    const chosen = this.draft().instalments;

    if (options.length === 0 || options.some((option) => option.value === chosen)) return;

    untracked(() => this.draft.update((draft) => ({ ...draft, instalments: options[0].value })));
  });

  /**
   * The tenant's usable accounts, or nothing at all when the list could not be fetched.
   *
   * Read through `valueOr`, not `value() ?? []`: an errored resource throws from `value()`, and a
   * throw here happens inside change detection — so a failed `/api/BankAccounts` aborted the render
   * of the whole POS screen, mid-sale, instead of leaving one select empty.
   */
  private readonly accountList = valueOr<BankAccountDto[], BankAccountDto[]>(this.accounts, []);

  protected readonly accountOptions = computed(() =>
    this.accountList()
      .filter((a) => a.isActive)
      .map((a) => ({ value: a.id, label: a.name })),
  );

  private chosenAccountLabel(settlementVaultId: number | null): string | null {
    if (settlementVaultId === null) return null;

    return this.accountOptions().find((o) => o.value === settlementVaultId)?.label ?? null;
  }

  private saveLine(): undefined {
    const draft = this.draft();
    if (draft.quantity === null || draft.price === null) return undefined;

    const kind = this.valuableKind();
    const card = this.needsCard();

    const asset: ValuableRef = valuableRefOf(kind, draft);
    const editing = this.editing();

    this.saved.emit({
      tenderKind: this.tenderKind(),
      currency: asset.currency,
      purity: asset.purity,
      goldCoinId: asset.goldCoinId,
      quantity: draft.quantity,
      basis: draft.basis,
      price: draft.price,
      // All three or none: a non-card has nowhere to put a commission, which is what stops one
      // being accepted and then dropped. The rate decides the bearer travels, as it always did.
      card:
        card && draft.commissionRate !== null && draft.commissionBearer !== null
          ? {
              instalments: draft.instalments,
              commissionRate: draft.commissionRate,
              bearer: draft.commissionBearer,
            }
          : null,
      settlementVaultId: this.needsBank() ? draft.settlementVaultId : null,
      description: draft.description || null,
      label: this.namer.label(asset),
      // What the tenant itself pays for one unit on the basket's lock — see the twin in `ItemDialog`.
      labelPrice: this.quote.labelOnSave(
        editing && { valuable: tenderAsset(editing), labelPrice: editing.labelPrice },
      ),
      // Resolved here because here is where the list already is. The basket prints it without
      // owning a copy of the tenant's banking, and a row keeps the name it was booked under even if
      // the account is closed later.
      bankAccountLabel: this.needsBank() ? this.chosenAccountLabel(draft.settlementVaultId) : null,
    });

    this.visible.set(false);
    return undefined;
  }
}
