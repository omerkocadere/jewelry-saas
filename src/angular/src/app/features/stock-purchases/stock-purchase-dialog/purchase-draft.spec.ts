import { describe, expect, it } from 'vitest';
import {
  freshDraft,
  lineAfter,
  occurredAtOf,
  previewLineOf,
  toCommand,
  type PurchaseDraft,
  type PurchaseLineDraft,
} from './purchase-draft';

const typed = (line: Partial<PurchaseLineDraft>): PurchaseLineDraft => ({
  ...lineAfter(),
  ...line,
});

describe('lineAfter', () => {
  it('opens the first line on milyem, with no hallmark picked for it', () => {
    expect(lineAfter()).toEqual({
      purity: null,
      grams: null,
      labourRate: null,
      labourUnit: 'PureGoldGram',
      pieceCount: null,
      description: '',
    });
  });

  it('starts the next line on the hallmark and the unit of the one before, and on nothing else', () => {
    const previous = typed({
      purity: '22K',
      grams: 80.1,
      labourRate: 3,
      labourUnit: 'USD',
      pieceCount: 12,
      description: 'bilezik',
    });

    expect(lineAfter(previous)).toEqual({
      purity: '22K',
      grams: null,
      labourRate: null,
      labourUnit: 'USD',
      pieceCount: null,
      description: '',
    });
  });

  it('carries no hidden key of the line it follows', () => {
    // Signal Forms tracks an array item by a symbol it writes onto the object; a spread would copy it.
    const tracking = Symbol('tracking');
    const previous = Object.assign(typed({ purity: '14K' }), { [tracking]: 1 });

    expect(Object.getOwnPropertySymbols(lineAfter(previous))).toEqual([]);
  });
});

describe('toCommand', () => {
  const now = new Date(2026, 9, 6, 10, 15, 30);

  const draft = (overrides: Partial<PurchaseDraft>): PurchaseDraft => ({
    ...freshDraft(7),
    counterpartyId: 42,
    ...overrides,
  });

  it('sends milyem as a fraction and money as it was typed', () => {
    const command = toCommand(
      draft({
        lines: [
          typed({ purity: '14K', grams: 1200, labourRate: 40, labourUnit: 'PureGoldGram' }),
          typed({ purity: '14K', grams: 1200, labourRate: 3, labourUnit: 'USD' }),
          typed({ purity: '22K', grams: 50, labourRate: 2.4975, labourUnit: 'EUR' }),
          typed({ purity: '18K', grams: 42, labourRate: 150, labourUnit: 'TRY' }),
        ],
      }),
      now,
    );

    expect(command.lines.map(({ labourRate, labourUnit }) => ({ labourRate, labourUnit }))).toEqual(
      [
        { labourRate: 0.04, labourUnit: 'PureGoldGram' },
        { labourRate: 3, labourUnit: 'USD' },
        { labourRate: 2.4975, labourUnit: 'EUR' },
        { labourRate: 150, labourUnit: 'TRY' },
      ],
    );
  });

  it('sends what was typed and none of the figures worked out from it', () => {
    const command = toCommand(
      draft({
        notes: '  Cuma teslimatı ',
        lines: [
          typed({
            purity: '14K',
            grams: 125.35,
            labourRate: 40,
            pieceCount: 12,
            description: ' bilezik ',
          }),
        ],
      }),
      now,
    );

    expect(command).toEqual({
      counterpartyId: 42,
      vaultId: 7,
      occurredAt: null,
      notes: 'Cuma teslimatı',
      lines: [
        {
          purity: '14K',
          grams: 125.35,
          labourRate: 0.04,
          labourUnit: 'PureGoldGram',
          pieceCount: 12,
          description: 'bilezik',
        },
      ],
    });
  });

  it('clears an emptied note rather than storing an empty one', () => {
    const command = toCommand(
      draft({ notes: '   ', lines: [typed({ purity: '14K', grams: 1, labourRate: 0 })] }),
      now,
    );

    expect(command.notes).toBeNull();
    expect(command.lines[0].description).toBeNull();
    expect(command.lines[0].pieceCount).toBeNull();
  });
});

describe('occurredAtOf', () => {
  const now = new Date(2026, 9, 6, 10, 15, 30);

  it('leaves the moment to the server when no day was picked', () => {
    expect(occurredAtOf(null, now)).toBeNull();
  });

  it('records a picked day at the hour it is entered, not at its midnight', () => {
    // What the date picker hands back for "5 October": local midnight.
    const picked = new Date(2026, 9, 5);

    expect(occurredAtOf(picked, now)).toBe(new Date(2026, 9, 5, 10, 15, 30).toISOString());
  });
});

describe('previewLineOf', () => {
  it('reads a line at the rate the command sends for it', () => {
    const line = typed({ purity: '14K', grams: 1200, labourRate: 40 });

    expect(previewLineOf(line).labourRate).toBe(
      toCommand({ ...freshDraft(1), lines: [line] }, new Date()).lines[0].labourRate,
    );
    expect(previewLineOf(line)).toEqual({
      purity: '14K',
      grams: 1200,
      labourRate: 0.04,
      labourUnit: 'PureGoldGram',
    });
  });

  it('has no rate while none is typed', () => {
    expect(previewLineOf(typed({ purity: '14K', grams: 10 })).labourRate).toBeNull();
  });
});
