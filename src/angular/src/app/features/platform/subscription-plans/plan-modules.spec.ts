import { describe, expect, it } from 'vitest';
import { flagsOf, moduleBoxes, modulesOf, unknownModules } from './plan-modules';

describe('plan modules on the wire', () => {
  it('sends a plan with no box ticked as None, which the server can read and then refuse', () => {
    // An empty string is not a `TenantModules` value: the request died in model binding and the
    // dialog never heard why. "None" reaches the validator, whose message names the problem.
    expect(flagsOf({ Core: false, Marketplace: false })).toBe('None');
  });

  it('sends the ticked boxes as the enum names, comma-separated', () => {
    expect(flagsOf({ Core: true, Marketplace: true })).toBe('Core, Marketplace');
    expect(flagsOf({ Core: false, Marketplace: true })).toBe('Marketplace');
  });

  it('keeps a module this screen has no box for, so an edit cannot strip it', () => {
    expect(flagsOf({ Core: true, Marketplace: false }, ['Rfid'])).toBe('Core, Rfid');
    expect(unknownModules('Core, Rfid')).toEqual(['Rfid']);
  });

  it('reads None as no modules at all, never as a module called None', () => {
    expect(modulesOf('None')).toEqual([]);
    expect(unknownModules('None')).toEqual([]);
    expect(moduleBoxes('None')).toEqual({ Core: false, Marketplace: false });
  });

  it('ticks the boxes a plan has', () => {
    expect(modulesOf('Core, Marketplace')).toEqual(['Core', 'Marketplace']);
    expect(moduleBoxes('Marketplace')).toEqual({ Core: false, Marketplace: true });
  });
});
