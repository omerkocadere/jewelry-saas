import { Component, DestroyRef, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';
import { whileOnScreen } from './while-on-screen';

/**
 * What a scan's own requests are awaited through at the till: the lock it is priced on, and the
 * lookup. The till's use of it is wiring, so what is pinned here is the rule itself — an answer is
 * handed on while the screen that asked is still there, and never once it has gone.
 */
describe('whileOnScreen', () => {
  @Component({ template: '' })
  class Screen {
    readonly destroyRef = inject(DestroyRef);
  }

  /** The till drawn, and the handle that says whether it still is. */
  function onScreen() {
    const fixture = TestBed.createComponent(Screen);
    fixture.detectChanges();

    return { leave: () => fixture.destroy(), screen: fixture.componentInstance.destroyRef };
  }

  /** A request the test answers when it chooses, awaited on `screen` — and what came of the wait. */
  function asked(screen: DestroyRef) {
    let land!: (answer: string) => void;
    let fail!: (failure: Error) => void;
    const request = new Promise<string>((resolve, reject) => {
      land = resolve;
      fail = reject;
    });

    const wait: { answer?: string; failure?: unknown } = {};
    void whileOnScreen(request, screen).then(
      (answer) => (wait.answer = answer),
      (failure: unknown) => (wait.failure = failure),
    );

    return { land, fail, wait };
  }

  /** Lets every continuation that is going to run, run. */
  const settle = () => new Promise<void>((resolve) => setTimeout(resolve));

  it('hands on the answer while the screen is there', async () => {
    const { screen } = onScreen();
    const { land, wait } = asked(screen);

    await settle();
    expect(wait).toEqual({});

    land('the piece');
    await settle();

    expect(wait).toEqual({ answer: 'the piece' });
  });

  it('hands on the failure while the screen is there', async () => {
    // "Bulunamadı", a lapsed lock, a dropped line: the seller is at the till to be told.
    const { screen } = onScreen();
    const { fail, wait } = asked(screen);
    const refusal = new Error('404');

    fail(refusal);
    await settle();

    expect(wait).toEqual({ failure: refusal });
  });

  it('never hands on an answer that lands after the screen has gone', async () => {
    // The seller left the till with a scan in flight. Resumed, the scan would find the basket's
    // lock released, open another from a screen that is gone, and read the piece again on it.
    const { leave, screen } = onScreen();
    const { land, wait } = asked(screen);

    leave();
    land('the piece');
    await settle();

    expect(wait).toEqual({});
  });

  it('never hands on a failure that lands after the screen has gone', async () => {
    // The path that asks is inside a `try` whose `catch` says "okutulamadı": handed on, that would
    // be toasted over whatever screen the seller is on by then.
    const { leave, screen } = onScreen();
    const { fail, wait } = asked(screen);

    leave();
    fail(new Error('the tunnel dropped'));
    await settle();

    expect(wait).toEqual({});
  });

  it('never hands on an answer already on its way in as the screen goes', async () => {
    // Landed, and the till left before the scan had its turn to go on: there is no basket on
    // screen by the time it would have acted.
    const { leave, screen } = onScreen();
    const { land, wait } = asked(screen);

    land('the piece');
    leave();
    await settle();

    expect(wait).toEqual({});
  });
});
