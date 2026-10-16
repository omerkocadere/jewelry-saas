import { describe, expect, it } from 'vitest';
import { moduleBoxes, selectedModules, unknownModules } from './plan-modules';

const none = { Core: false, Marketplace: false, OrderTracking: false };

describe('plan modules', () => {
  it('ticks the boxes a plan has', () => {
    expect(moduleBoxes(['Marketplace'])).toEqual({ ...none, Marketplace: true });
    expect(moduleBoxes(['OrderTracking'])).toEqual({ ...none, OrderTracking: true });
    expect(moduleBoxes([])).toEqual(none);
  });

  it('sends the ticked boxes, one name each', () => {
    expect(selectedModules({ ...none, Core: true, Marketplace: true })).toEqual([
      'Core',
      'Marketplace',
    ]);
    expect(selectedModules({ ...none, Marketplace: true })).toEqual(['Marketplace']);
    expect(selectedModules({ ...none, OrderTracking: true })).toEqual(['OrderTracking']);
  });

  it('sends nothing ticked as nothing, for the server to refuse with a sentence', () => {
    expect(selectedModules(none)).toEqual([]);
  });

  it('keeps a module this screen has no box for, so an edit cannot strip it', () => {
    expect(unknownModules(['Core', 'Rfid'])).toEqual(['Rfid']);
    expect(selectedModules({ ...none, Core: true }, ['Rfid'])).toEqual(['Core', 'Rfid']);
  });
});
