import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import type { BankCardCommissionsDto, SaveCardCommissionsCommand } from '@core/api/models';
import { MAX_INSTALMENTS } from '@core/constants';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CardCommissions } from './card-commissions';

/**
 * Two terminals: Garanti selling tek çekim at 1,5 % and six instalments at 8 %, and Akbank with no
 * run set yet — the server sends every active terminal, empty sheet and all.
 */
const SAVED: BankCardCommissionsDto[] = [
  {
    vaultId: 9,
    bankAccountName: 'Garanti',
    rows: [
      { instalments: 1, rate: 1.5 },
      { instalments: 6, rate: 8 },
    ],
  },
  { vaultId: 12, bankAccountName: 'Akbank', rows: [] },
];

/** What the server is sent for the fixture as it was loaded, Garanti's rows being the part that varies. */
const commandWith = (garantiRows: { instalments: number; rate: number }[]) => ({
  sheets: [
    { vaultId: 9, rows: garantiRows },
    { vaultId: 12, rows: [] },
  ],
});

type SaveCall = (command: SaveCardCommissionsCommand, options?: unknown) => Observable<unknown>;

/** What a spec reaches of the component itself: the form, to read which field a refusal landed on. */
interface Internals {
  commissionForm: FieldTree<{
    sheets: {
      vaultId: number;
      bankAccountName: string;
      rows: { instalments: number; rate: number | null }[];
      /** The "add a run" picker's choice — written here, since `p-select` draws its options in an overlay of its own. */
      pendingRun: number | null;
    }[];
  }>;
  availableRuns(): { value: number }[][];
}

async function render({
  terminals = SAVED,
  saveResult = () => of(undefined),
}: { terminals?: BankCardCommissionsDto[]; saveResult?: () => Observable<unknown> } = {}) {
  const saveCardCommissions = vi.fn<SaveCall>(() => saveResult());
  // A copy per read: the sheet edits its own rows, never the answer it was handed.
  const getCardCommissions = vi.fn(() =>
    of(terminals.map((sheet) => ({ ...sheet, rows: sheet.rows.map((row) => ({ ...row })) }))),
  );
  const toast = { success: vi.fn(), error: vi.fn() };

  await TestBed.configureTestingModule({
    imports: [CardCommissions],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      // The sentences read back here: a run's name, which bound a refused rate is told, and that one
      // is needed.
      provideTranslocoTesting({
        'cardCommission.instalments': '{{count}} taksit',
        'validation.max': '{{field}} <= {{max}}',
        'validation.required': '{{field}} is required',
      }),
      {
        provide: CardCommissionsService,
        useValue: { getCardCommissions, saveCardCommissions } as unknown as CardCommissionsService,
      },
      { provide: ToastHelper, useValue: toast },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the page is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(CardCommissions);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const host = fixture.nativeElement as HTMLElement;
  const component = fixture.componentInstance as unknown as Internals;

  return {
    host,
    component,
    sheets: component.commissionForm.sheets,
    saveCardCommissions,
    getCardCommissions,
    toast,
    settle,
    text: () => (host.textContent ?? '').replace(/\s+/g, ' '),
    // The sheet's "Kaydet", in the card's footer. The submit action answers some turns after the click — how many
    // is the action's own business — so the page is settled until the form says it is done, and
    // once more: what the action hands back only reaches the template on the pass after that.
    save: async () => {
      host.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();

      do await settle();
      while (component.commissionForm().submitting());

      await settle();
    },
  };
}

/** A rate box as PrimeNG drew it, by the id its label points at: `rate-{terminal}-{run}`. */
const rateInput = (host: HTMLElement, id = 'rate-9-6') =>
  host.querySelector<HTMLInputElement>(`[id="${id}"]`)!;

/** Every rate box on the page, in the order the sheet reads. */
const rateIds = (host: HTMLElement) =>
  [...host.querySelectorAll<HTMLInputElement>('input[id^="rate-"]')].map((input) => input.id);

/** A button by the words on it. */
const buttonSaying = (host: HTMLElement, words: string) =>
  [...host.querySelectorAll<HTMLButtonElement>('button')].find((button) =>
    button.textContent?.includes(words),
  )!;

/**
 * A rate typed through the box PrimeNG draws, bound to the sheet's form. Told the ceiling — as a
 * `[max]`, or by Angular's own `max()`, which hands it to the box — the box moved a typed 150 to
 * 99,99 as focus left it, and on Enter, and "Kaydet" stored that: the rate the counter then filled in
 * on every card sale of the run. The box is told `[min]="0"` only; the form refuses a rate over the
 * ceiling under its own box, and the sheet is not sent with one on it.
 */
describe('CardCommissions — a rate typed in its box', () => {
  /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
  const ENDINGS = [
    ['the tap on "Kaydet"', 'leave'],
    ['Enter in the box', 'enter'],
  ] as const;

  it.each(ENDINGS)('saves nothing for a rate of 150, on %s', async (_, ending) => {
    const { host, saveCardCommissions, toast, save, text } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('150');
    typed[ending]();
    await save();

    expect(saveCardCommissions).not.toHaveBeenCalled();
    // Still what was typed: the box has not turned it into the most it would take.
    expect(rateInput(host).value).toBe('150.00%');
    // Said on the sheet, named for its run.
    expect(text()).toContain('6 taksit <= 99.99');
    // And said again with the terminal, for a row scrolled out of sight of the button.
    expect(toast.error).toHaveBeenCalledExactlyOnceWith('Garanti · 6 taksit <= 99.99');
  });

  it('says a rate over the ceiling as soon as its box is left, before any save', async () => {
    const { host, toast, settle, text } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('150');
    typed.leave();
    await settle();

    expect(text()).toContain('6 taksit <= 99.99');
    // The toast is the answer to a save held back, never to a figure being typed.
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('saves nothing for an emptied rate, and says the run needs one', async () => {
    // The box hands over no figure at all once emptied. Sent on as it came, the run went to the
    // server with no rate for it to refuse.
    const { host, saveCardCommissions, toast, save, settle, text } = await render();
    const typed = numberBox(rateInput(host));

    typed.clear();
    typed.leave();
    await settle();

    expect(rateInput(host).value).toBe('');
    expect(text()).toContain('6 taksit is required');

    await save();

    expect(saveCardCommissions).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalledExactlyOnceWith('Garanti · 6 taksit is required');
  });

  it('leaves an emptied rate alone until its box has been left', async () => {
    // A rate being retyped passes through empty on its way: the box is cleared, then filled. Red
    // and "zorunludur" at that moment would be a refusal of something nobody has finished saying.
    const { host, sheets, settle, text } = await render();
    const typed = numberBox(rateInput(host));

    typed.clear();
    await settle();

    // The form already holds the empty box — it is the sentence that waits, not the figure.
    expect(sheets[0].rows[1].rate().value()).toBeNull();
    expect(sheets[0].rows[1].rate().invalid()).toBe(false);
    expect(text()).not.toContain('is required');

    typed.leave();
    await settle();

    expect(sheets[0].rows[1].rate().invalid()).toBe(true);
    expect(text()).toContain('6 taksit is required');
  });

  it('saves the rate typed, and says nothing over a sheet in order', async () => {
    const { host, saveCardCommissions, toast, save, settle, text } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('12.5');
    typed.leave();
    await settle();
    expect(text()).not.toContain('<= 99.99');

    await save();

    expect(toast.error).not.toHaveBeenCalled();
    expect(saveCardCommissions).toHaveBeenCalledOnce();
    expect(saveCardCommissions.mock.calls[0][0]).toEqual(
      commandWith([
        { instalments: 1, rate: 1.5 },
        { instalments: 6, rate: 12.5 },
      ]),
    );
  });

  it('takes the ceiling itself', async () => {
    const { host, saveCardCommissions, save } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('99.99');
    typed.leave();
    await save();

    expect(saveCardCommissions).toHaveBeenCalledOnce();
    expect(saveCardCommissions.mock.calls[0][0].sheets[0].rows[1].rate).toBe(99.99);
  });

  it('still keeps a minus sign out of the box', async () => {
    // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can be
    // typed under it.
    const { host, saveCardCommissions, save } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('-5');
    typed.leave();
    await save();

    expect(saveCardCommissions.mock.calls[0][0].sheets[0].rows[1].rate).toBe(5);
  });
});

/** Every terminal's rows are one form: one "Kaydet", one command, one answer from the server. */
describe('CardCommissions — the sheet as one form', () => {
  it('sends an untouched sheet exactly as it was loaded, then says so and reads it again', async () => {
    const { saveCardCommissions, getCardCommissions, toast, save } = await render();

    await save();

    expect(saveCardCommissions).toHaveBeenCalledOnce();
    // Field for field: each terminal's id and its rows — a terminal with none included, since a
    // missing row is a deletion — and nothing the heading was drawn from.
    expect(saveCardCommissions.mock.calls[0][0]).toStrictEqual({
      sheets: [
        {
          vaultId: 9,
          rows: [
            { instalments: 1, rate: 1.5 },
            { instalments: 6, rate: 8 },
          ],
        },
        { vaultId: 12, rows: [] },
      ],
    });
    expect(toast.success).toHaveBeenCalledExactlyOnceWith('cardCommission.saved');
    expect(toast.error).not.toHaveBeenCalled();
    // Once to open the page, once after the save.
    expect(getCardCommissions).toHaveBeenCalledTimes(2);
  });

  it('puts a refusal the server names under the box it names', async () => {
    const refusal = new HttpErrorResponse({
      status: 400,
      error: {
        errors: { 'sheets[0].rows[1].rate': ['Komisyon oranı 0 ile 100 arasında olmalıdır.'] },
      },
    });
    const { sheets, getCardCommissions, toast, save, text } = await render({
      saveResult: () => throwError(() => refusal),
    });

    await save();

    expect(sheets[0].rows[1].rate().errors()).toEqual([
      expect.objectContaining({
        kind: 'server',
        message: 'Komisyon oranı 0 ile 100 arasında olmalıdır.',
      }),
    ]);
    expect(sheets[0].rows[0].rate().errors()).toEqual([]);
    expect(text()).toContain('Komisyon oranı 0 ile 100 arasında olmalıdır.');
    // Refused is not saved: no word of success, and the sheet is not read again over what was typed.
    expect(toast.success).not.toHaveBeenCalled();
    expect(getCardCommissions).toHaveBeenCalledOnce();
  });

  it('puts the server’s answer back on "Vazgeç", and takes the refusal with it', async () => {
    const { host, saveCardCommissions, getCardCommissions, settle, text } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('150');
    typed.leave();
    await settle();
    expect(text()).toContain('6 taksit <= 99.99');

    buttonSaying(host, 'common.cancel').click();
    await settle();

    expect(getCardCommissions).toHaveBeenCalledTimes(2);
    expect(rateInput(host).value).toBe('8.00%');
    expect(text()).not.toContain('<= 99.99');
    expect(saveCardCommissions).not.toHaveBeenCalled();
  });

  it('adds a run in its place on the sheet at no commission, and keeps what the rows around it hold', async () => {
    const { host, component, saveCardCommissions, save, settle } = await render();

    numberBox(rateInput(host)).type('12.5');
    expect(component.availableRuns()[0].map((run) => run.value)).toContain(3);

    component.commissionForm.sheets[0].pendingRun().value.set(3);
    await settle();
    buttonSaying(host, 'cardCommission.addRow').click();
    await settle();

    // Between tek çekim and six instalments, the way a rate card reads.
    expect(rateIds(host)).toEqual(['rate-9-1', 'rate-9-3', 'rate-9-6']);
    expect(rateInput(host, 'rate-9-3').value).toBe('0.00%');
    expect(rateInput(host).value).toBe('12.50%');
    // A run on the sheet is not offered a second time.
    expect(component.availableRuns()[0].map((run) => run.value)).not.toContain(3);

    await save();

    expect(saveCardCommissions.mock.calls[0][0]).toEqual(
      commandWith([
        { instalments: 1, rate: 1.5 },
        { instalments: 3, rate: 0 },
        { instalments: 6, rate: 12.5 },
      ]),
    );
  });

  it('drops a run from the sheet, and the save no longer sends it', async () => {
    const { host, saveCardCommissions, save, settle } = await render();

    host
      .querySelectorAll<HTMLButtonElement>('button[aria-label="cardCommission.removeRow"]')
      .item(1)
      .click();
    await settle();

    expect(rateIds(host)).toEqual(['rate-9-1']);

    await save();

    expect(saveCardCommissions.mock.calls[0][0]).toEqual(
      commandWith([{ instalments: 1, rate: 1.5 }]),
    );
  });

  it('shuts a sheet’s picker once the sheet holds every run, and opens it again when one is dropped', async () => {
    const everyRun = Array.from({ length: MAX_INSTALMENTS }, (_, index) => ({
      instalments: index + 1,
      rate: 1,
    }));
    const { host, component, settle } = await render({
      terminals: [
        { vaultId: 9, bankAccountName: 'Garanti', rows: everyRun },
        { vaultId: 12, bankAccountName: 'Akbank', rows: [] },
      ],
    });

    const [full, empty] = component.commissionForm.sheets;

    expect(component.availableRuns()[0]).toEqual([]);
    expect(full.pendingRun().disabled()).toBe(true);
    // The sheet beside it has every run still to offer.
    expect(empty.pendingRun().disabled()).toBe(false);

    host.querySelector<HTMLButtonElement>('button[aria-label="cardCommission.removeRow"]')!.click();
    await settle();

    expect(full.pendingRun().disabled()).toBe(false);
    expect(component.availableRuns()[0].map((run) => run.value)).toEqual([1]);
  });

  /**
   * The form is the whole page, so every button on it sits inside the form — and a button that does
   * not say what it is, is a submit. One left that way would be a second "Kaydet": the way out of a
   * tenant with no terminal would save an empty sheet on its way to the bank accounts. With no
   * terminal there is no sheet, so there is no "Kaydet" at all: it is the sheet card's footer.
   */
  it.each([
    ['one, with terminals on the sheet', SAVED, 'cardCommission.addRow', ['common.save']],
    ['none, with no terminal yet', [], 'cardCommission.noAccountsAction', []],
  ] as const)('has a button that submits: %s', async (_, terminals, alsoThere, submits) => {
    const { host } = await render({ terminals: [...terminals] });

    expect(buttonSaying(host, alsoThere).type).toBe('button');
    expect(
      [...host.querySelectorAll('button')]
        .filter((button) => button.type === 'submit')
        .map((button) => button.textContent?.trim()),
    ).toEqual(submits);
  });
});
