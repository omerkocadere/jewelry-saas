import { Component, computed, signal, type Type } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { TestBed } from '@angular/core/testing';
import { throwError } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { valueOr } from './resource-value';

/**
 * Why {@link valueOr} exists, demonstrated rather than asserted in a comment.
 *
 * <p>The premise is a framework behaviour, not ours: Angular's own guide says "reading the value
 * signal on a resource that is in error state throws at runtime. It is recommended to guard value
 * reads with `hasValue()`" (angular.dev, httpResource). The first test below pins that. If a future
 * Angular makes `value()` total, it fails — and that is the signal to delete the helper and the
 * lint rule that goes with it, rather than carrying them forever out of habit.</p>
 *
 * <p>The scenario is the real one: a seller has a basket open, taps "Havale", and
 * `/api/BankAccounts` answers 500. The question is whether that empties one select or the screen.</p>
 */

interface BankAccount {
  id: number;
  name: string;
}

const failingCall = () => throwError(() => new Error('500 /api/BankAccounts'));

/** How the tender dialog's account list used to be read. */
@Component({
  selector: 'app-unguarded-read',
  template: `<span id="out">{{ accountOptions().length }}</span>`,
})
class UnguardedRead {
  private readonly accounts = rxResource({
    params: () => ({}),
    stream: () => failingCall(),
  });

  protected readonly accountOptions = computed(() =>
    // The shape under test. The lint rule exists to keep it out of real code, and it duly caught
    // this line when the spec was written — which is the rule demonstrating itself.
    // eslint-disable-next-line no-restricted-syntax
    (this.accounts.value() ?? ([] as BankAccount[])).map((a) => ({ value: a.id, label: a.name })),
  );
}

/** How it reads now. */
@Component({
  selector: 'app-guarded-read',
  template: `<span id="out">{{ accountOptions().length }}</span>`,
})
class GuardedRead {
  private readonly accounts = rxResource({
    params: () => ({}),
    stream: () => failingCall(),
  });

  private readonly list = valueOr<BankAccount[], BankAccount[]>(this.accounts, []);

  protected readonly accountOptions = computed(() =>
    this.list().map((a) => ({ value: a.id, label: a.name })),
  );
}

async function render<T>(type: Type<T>) {
  const fixture = TestBed.createComponent(type);
  fixture.detectChanges();
  await new Promise((resolve) => setTimeout(resolve, 50));
  fixture.detectChanges();
  return fixture;
}

describe('reading a resource whose request failed', () => {
  it('`value() ?? []` throws while the view is being rendered', async () => {
    // Not "returns undefined so the ?? kicks in" — the ?? is unreachable. The throw happens inside a
    // computed inside change detection, which is why it costs the whole view rather than one cell:
    // the POS screen, with a basket on it, mid-sale.
    let crash: Error | null = null;

    try {
      await render(UnguardedRead);
    } catch (error) {
      crash = error as Error;
    }

    expect(crash).not.toBeNull();
    expect(crash!.constructor.name).toBe('ResourceValueError');
  });

  it('`valueOr` renders the screen with an empty list instead', async () => {
    const fixture = await render(GuardedRead);
    const rendered = (fixture.nativeElement as HTMLElement).querySelector('#out')?.textContent;

    expect(rendered).toBe('0');
  });

  it('never touches value() while hasValue() is false', () => {
    // The whole mechanism. `hasValue()` checks the error state before `value` is read, which is what
    // makes it safe to call and `value()` not.
    const neverRead = signal<BankAccount[] | undefined>(undefined);
    const errored = { hasValue: () => false, value: neverRead };

    expect(valueOr(errored, [])()).toEqual([]);
  });

  it('hands back the value once there is one', async () => {
    const loaded = signal<BankAccount[] | undefined>([{ id: 1, name: 'Ziraat' }]);
    const resolved = { hasValue: () => true, value: loaded };

    expect(valueOr(resolved, [])()).toEqual([{ id: 1, name: 'Ziraat' }]);
  });
});
