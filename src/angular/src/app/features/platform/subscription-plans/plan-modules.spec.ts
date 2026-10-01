import { describe, expect, it } from 'vitest';
import { moduleBoxes, selectedModules, unknownModules } from './plan-modules';

describe('plan modules', () => {
  it('ticks the boxes a plan has', () => {
    expect(moduleBoxes(['Marketplace'])).toEqual({ Core: false, Marketplace: true });
    expect(moduleBoxes([])).toEqual({ Core: false, Marketplace: false });
  });

  it('sends the ticked boxes, one name each', () => {
    expect(selectedModules({ Core: true, Marketplace: true })).toEqual(['Core', 'Marketplace']);
    expect(selectedModules({ Core: false, Marketplace: true })).toEqual(['Marketplace']);
  });

  it('sends nothing ticked as nothing, for the server to refuse with a sentence', () => {
    expect(selectedModules({ Core: false, Marketplace: false })).toEqual([]);
  });

  it('keeps a module this screen has no box for, so an edit cannot strip it', () => {
    expect(unknownModules(['Core', 'Rfid'])).toEqual(['Rfid']);
    expect(selectedModules({ Core: true, Marketplace: false }, ['Rfid'])).toEqual(['Core', 'Rfid']);
  });
});
