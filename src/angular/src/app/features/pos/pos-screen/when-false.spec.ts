import { Component, computed, EnvironmentInjector, inject, Injector, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';
import { whenFalse } from './when-false';

/**
 * What a scan waits on at the till: "no dialog is open". The till's own use of it is wiring — a
 * scanned piece is judged only once this has settled, and the scan that opened a price question
 * holds the scanner's queue on it — so what is pinned here is when it settles.
 */
describe('whenFalse', () => {
  /** A wait on `condition`, and whether it has settled yet. */
  function waitingOn(
    condition: () => boolean,
    injector: Injector = TestBed.inject(EnvironmentInjector),
  ) {
    const wait = { settled: false };

    void whenFalse(computed(condition), injector).then(() => (wait.settled = true));

    return wait;
  }

  /** Lets the watcher look, and the promise it settled reach its `then`. */
  async function look(): Promise<void> {
    TestBed.tick();
    await Promise.resolve();
  }

  it('waits for as long as the condition holds, and settles once it no longer does', async () => {
    const dialogOpen = signal(true);
    const wait = waitingOn(dialogOpen);

    await look();
    expect(wait.settled).toBe(false);

    // Still open after another look: a wait is not a count of looks.
    await look();
    expect(wait.settled).toBe(false);

    dialogOpen.set(false);
    await look();

    expect(wait.settled).toBe(true);
  });

  it('settles on its first look when the condition does not hold', async () => {
    const wait = waitingOn(signal(false));

    await look();

    expect(wait.settled).toBe(true);
  });

  it('sees a dialog opened the line before it was asked', async () => {
    // The scan opens its price question and waits on the same signal in one breath. Fed from an
    // earlier reading, the wait would be over before the dialog had been drawn.
    const dialogOpen = signal(false);
    await look();

    dialogOpen.set(true);
    const wait = waitingOn(dialogOpen);
    await look();

    expect(wait.settled).toBe(false);

    dialogOpen.set(false);
    await look();

    expect(wait.settled).toBe(true);
  });

  it('settles everyone who was waiting, each of whom then looks for itself', async () => {
    const dialogOpen = signal(true);
    const first = waitingOn(dialogOpen);
    const second = waitingOn(dialogOpen);

    dialogOpen.set(false);
    await look();

    expect(first.settled).toBe(true);
    expect(second.settled).toBe(true);
  });

  it('stops looking once it has settled', async () => {
    const dialogOpen = signal(true);
    let looks = 0;
    const wait = waitingOn(() => {
      looks++;
      return dialogOpen();
    });

    dialogOpen.set(false);
    await look();
    expect(wait.settled).toBe(true);

    const looksToSettle = looks;
    dialogOpen.set(true);
    await look();
    dialogOpen.set(false);
    await look();

    expect(looks).toBe(looksToSettle);
  });

  describe('asked on a screen’s own injector, as the till asks it', () => {
    @Component({ template: '' })
    class Screen {
      readonly injector = inject(Injector);
    }

    /** The screen drawn, and a look taken the way the screen takes one: as it is refreshed. */
    function onScreen() {
      const fixture = TestBed.createComponent(Screen);
      const refresh = async () => {
        fixture.detectChanges();
        await Promise.resolve();
      };

      return { fixture, injector: fixture.componentInstance.injector, refresh };
    }

    it('waits and settles there as anywhere else', async () => {
      const { injector, refresh } = onScreen();
      const dialogOpen = signal(true);
      const wait = waitingOn(dialogOpen, injector);

      await refresh();
      expect(wait.settled).toBe(false);

      dialogOpen.set(false);
      await refresh();

      expect(wait.settled).toBe(true);
    });

    it('never settles once that screen is gone', async () => {
      // The seller left the till with a dialog open and a scan waiting on it. Settled then, the
      // scan would go on to judge a piece against a basket that is no longer on screen.
      const { fixture, injector, refresh } = onScreen();
      const dialogOpen = signal(true);
      const wait = waitingOn(dialogOpen, injector);
      await refresh();

      fixture.destroy();
      dialogOpen.set(false);
      await look();

      expect(wait.settled).toBe(false);
    });

    it.each([
      ['a dialog was open', true],
      ['none was', false],
    ])(
      'never settles, and never fails, when asked after that screen has gone and %s',
      async (_, open) => {
        // A scan's answer arriving after the till was left. The path that asks is inside a `try`
        // whose `catch` says "okutulamadı": a wait that threw, or rejected, would toast that over
        // whatever screen the seller is on by then. A wait that settled would go on to judge the
        // piece against a basket nobody is looking at.
        const { fixture, injector, refresh } = onScreen();
        await refresh();
        fixture.destroy();

        const dialogOpen = signal(open);
        const wait = { settled: false, failed: false };
        let asked!: Promise<void>;

        expect(() => (asked = whenFalse(dialogOpen, injector))).not.toThrow();
        void asked.then(
          () => (wait.settled = true),
          () => (wait.failed = true),
        );

        await look();
        dialogOpen.set(false);
        await look();
        await look();

        expect(wait).toEqual({ settled: false, failed: false });
      },
    );
  });
});
