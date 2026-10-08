import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, map, of, Subject } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { EntityAutocomplete } from './entity-autocomplete';

interface Row {
  id: number;
  name: string;
}

const ROWS: Row[] = [
  { id: 1, name: 'Aksoy Kuyumculuk' },
  { id: 2, name: 'Bilge Atölye' },
  { id: 3, name: 'Can Toptan' },
];

@Component({
  imports: [EntityAutocomplete],
  template: `
    <app-entity-autocomplete
      [searchFn]="search"
      optionLabel="name"
      emptyMessage="Nothing matches"
      [minQueryLength]="2"
      [browsable]="browsable()"
      [(selection)]="picked"
    />
  `,
})
class HostComponent {
  readonly browsable = signal(true);
  readonly picked = signal<Row | null>(null);

  /** What the server holds right now; a test changes it between two openings. */
  readonly rows = signal(ROWS);

  /** While set, an answer is held back until a test lets it through — a slow connection. */
  gate: Subject<void> | null = null;

  /** A new array on every call, as a response off the wire is. */
  readonly search = vi.fn((query?: string) => {
    const answer = () =>
      this.rows().filter((r) => !query || r.name.toLowerCase().includes(query.toLowerCase()));

    return this.gate ? this.gate.pipe(map(answer)) : of(answer());
  });
}

// jsdom has no `matchMedia`, which PrimeNG's overlay asks before it draws a panel. On the document's
// own window, not `globalThis`: that is the object the overlay reads it from.
beforeAll(() => {
  Object.defineProperty(document.defaultView, 'matchMedia', {
    configurable: true,
    writable: true,
    value: (query: string): Partial<MediaQueryList> => ({
      matches: false,
      media: query,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    }),
  });
});

async function render() {
  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [providePrimeNG({}), provideTranslocoTesting({ 'common.loading': 'Loading…' })],
  }).compileComponents();

  // The panel's loading line is translated as it is drawn, so its sentence has to be loaded first.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(HostComponent);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  /** One turn of the event loop, for a state that `settle` cannot wait out: a request still in flight. */
  const tick = async (): Promise<void> => {
    fixture.detectChanges();
    await new Promise((resolve) => setTimeout(resolve, 20));
    fixture.detectChanges();
  };

  const input = () => fixture.debugElement.query(By.css('input')).nativeElement as HTMLInputElement;
  const chevron = () =>
    fixture.debugElement.query(By.css('button'))?.nativeElement as HTMLButtonElement | undefined;

  return {
    host: fixture.componentInstance,
    input,
    chevron,
    settle,
    tick,
    /** What the panel prints, in order — and whether it is open at all. */
    panel: () => ({
      open: input().getAttribute('aria-expanded') === 'true',
      names: Array.from(document.querySelectorAll('[role="option"]')).map((o) =>
        o.textContent?.trim(),
      ),
    }),
  };
}

describe('EntityAutocomplete — browsable', () => {
  it('lists everything when the empty box is focused', async () => {
    const { host, input, settle, panel } = await render();

    input().dispatchEvent(new Event('focus'));
    await settle();

    expect(host.search).toHaveBeenCalledWith('');
    expect(panel()).toEqual({
      open: true,
      names: ['Aksoy Kuyumculuk', 'Bilge Atölye', 'Can Toptan'],
    });
  });

  it('lists everything from the chevron, and asks again when it is opened a second time', async () => {
    const { host, chevron, input, settle, panel } = await render();

    chevron()!.click();
    await settle();
    expect(panel()).toEqual({
      open: true,
      names: ['Aksoy Kuyumculuk', 'Bilge Atölye', 'Can Toptan'],
    });

    input().dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape' }));
    // The autocomplete hides on a timeout, which `whenStable` does not wait for.
    await new Promise((resolve) => setTimeout(resolve, 20));
    await settle();
    expect(panel().open).toBe(false);

    // A supplier added meanwhile — or a balance moved by a purchase — shows the next time it opens.
    host.rows.update((rows) => [...rows, { id: 4, name: 'Demir Atölye' }]);
    chevron()!.click();
    await settle();

    expect(host.search).toHaveBeenCalledTimes(2);
    expect(panel()).toEqual({
      open: true,
      names: ['Aksoy Kuyumculuk', 'Bilge Atölye', 'Can Toptan', 'Demir Atölye'],
    });
  });

  it('says it is loading, not that nothing matches, while the list is on its way', async () => {
    const { host, input, tick, settle, panel } = await render();
    const gate = new Subject<void>();
    host.gate = gate;

    input().dispatchEvent(new Event('focus'));
    // Not `settle`: a request still out keeps the app unstable, and `whenStable` would wait on it.
    await tick();

    // A slow answer: the panel is open already, and must not claim there is nothing to find.
    expect(panel()).toEqual({ open: true, names: ['Loading…'] });

    gate.next();
    await settle();

    expect(panel().names).toEqual(['Aksoy Kuyumculuk', 'Bilge Atölye', 'Can Toptan']);
  });

  it('says there is nothing only once the answer is in and is empty', async () => {
    const { host, input, settle, panel } = await render();

    host.rows.set([]);
    input().dispatchEvent(new Event('focus'));
    await settle();

    expect(panel()).toEqual({ open: true, names: ['Nothing matches'] });
  });

  it('still searches as it is typed, from a single character', async () => {
    const { host, input, settle, panel } = await render();

    input().value = 'b';
    input().dispatchEvent(new Event('input'));
    // The autocomplete waits out its debounce before it asks.
    await new Promise((resolve) => setTimeout(resolve, 350));
    await settle();

    expect(host.search).toHaveBeenCalledWith('b');
    expect(panel().names).toEqual(['Bilge Atölye']);
  });

  it('does not list on focus once something is picked, but the chevron still does', async () => {
    const { host, chevron, input, settle, panel } = await render();

    host.picked.set(ROWS[1]);
    await settle();

    input().dispatchEvent(new Event('focus'));
    await settle();
    expect(host.search).not.toHaveBeenCalled();

    chevron()!.click();
    await settle();

    expect(host.search).toHaveBeenCalledWith('');
    expect(panel().names).toHaveLength(3);
  });
});

describe('EntityAutocomplete — not browsable', () => {
  it('has no chevron, and a focused empty box asks nothing', async () => {
    const { host, chevron, input, settle } = await render();

    host.browsable.set(false);
    await settle();

    input().dispatchEvent(new Event('focus'));
    await settle();

    expect(chevron()).toBeUndefined();
    expect(host.search).not.toHaveBeenCalled();
  });
});
