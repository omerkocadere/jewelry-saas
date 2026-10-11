import { Location } from '@angular/common';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { beforeEach, describe, expect, it } from 'vitest';
import { hasEarlierScreen } from './earlier-screen';

@Component({ template: '' })
class Screen {}

/**
 * Asked of the real router, not of a hand-written state object: the whole predicate rests on the
 * router numbering the entries it writes from 1, and that is the part an upgrade could move.
 */
describe('hasEarlierScreen', () => {
  let location: Location;
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'list', component: Screen },
          { path: 'card', component: Screen },
        ]),
      ],
    });

    location = TestBed.inject(Location);
    harness = await RouterTestingHarness.create();
  });

  it('has none on the screen a page load opens on', async () => {
    await harness.navigateByUrl('/card');

    expect(hasEarlierScreen(location)).toBe(false);
  });

  it('has one as soon as the user has moved inside the app', async () => {
    await harness.navigateByUrl('/list');
    await harness.navigateByUrl('/card');

    expect(hasEarlierScreen(location)).toBe(true);
  });

  it('has none before the router has written an entry at all', () => {
    expect(hasEarlierScreen(location)).toBe(false);
  });
});
