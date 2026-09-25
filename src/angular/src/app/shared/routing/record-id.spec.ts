import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, type Routes } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { isRecordId, recordIdParam } from './record-id';

@Component({ template: '' })
class Stub {}

/** The shape the app uses: a lazy feature whose last child is `:id`, and a root `**` that goes home. */
const routes: Routes = [
  { path: 'home', component: Stub },
  {
    path: 'drawers',
    loadChildren: (): Routes => [
      { path: '', component: Stub },
      { path: 'transfers/:id', canMatch: [recordIdParam()], component: Stub },
      { path: ':id', canMatch: [recordIdParam()], component: Stub },
    ],
  },
  { path: 'scans/:scanId', canMatch: [recordIdParam('scanId')], component: Stub },
  { path: '**', redirectTo: 'home' },
];

/** Where the router ends up for each URL, navigated one after another on one router. */
async function landings(...urls: string[]): Promise<string[]> {
  TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
  const router = TestBed.inject(Router);
  const landed: string[] = [];
  for (const url of urls) {
    await router.navigateByUrl(url);
    landed.push(router.url);
  }
  return landed;
}

describe('recordIdParam', () => {
  it('lets a record id through', async () => {
    expect(await landings('/drawers/42', '/drawers/transfers/7', '/scans/3')).toEqual([
      '/drawers/42',
      '/drawers/transfers/7',
      '/scans/3',
    ]);
  });

  it('sends a retired screen name to the app fallback instead of opening a record', async () => {
    expect(await landings('/drawers/position', '/drawers/transfers/pending')).toEqual(['/home', '/home']);
  });

  it('reads the param it is named for', async () => {
    expect(await landings('/scans/abc')).toEqual(['/home']);
  });
});

describe('isRecordId', () => {
  it.each(['1', '42', '2147483647'])('accepts %s', (value) => {
    expect(isRecordId(value)).toBe(true);
  });

  it.each(['0', '007', '-1', '1.5', '1e3', ' 1', '2147483648', '', 'position'])('refuses "%s"', (value) => {
    expect(isRecordId(value)).toBe(false);
  });

  it('refuses a missing param', () => {
    expect(isRecordId(undefined)).toBe(false);
  });
});
