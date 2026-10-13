import { PlatformLocation } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ModalHistory } from './modal-history';

/**
 * A browser's history as far as the service touches it. `back()` is asynchronous and picks its target when it is
 * *issued* — as Chromium does — so an entry pushed before the traversal lands is walked past, not undone.
 */
class FakeLocation {
  readonly pathname = '/pos';
  readonly search = '';
  readonly hash = '';

  /** The page before the app (about:blank) and the app's own page: the app starts on index 1. */
  entries: { url: string; state: object | null }[] = [
    { url: 'about:blank', state: null },
    { url: '/pos', state: null },
  ];
  index = 1;

  readonly #traversals: (() => void)[] = [];
  readonly #listeners: (() => void)[] = [];

  getState(): object | null {
    return this.entries[this.index].state;
  }

  pushState(state: object, _title: string, url: string): void {
    this.entries.splice(this.index + 1);
    this.entries.push({ url, state });
    this.index++;
  }

  back(): void {
    const target = this.index - 1;
    this.#traversals.push(() => {
      this.index = target;
      this.#listeners.forEach((listener) => listener());
    });
  }

  onPopState(listener: () => void): () => void {
    this.#listeners.push(listener);
    return () => undefined;
  }

  /** Lets every Back issued so far land, one after the other. */
  settle(): void {
    while (this.#traversals.length > 0) this.#traversals.shift()!();
  }

  /** The user's own Back button: a traversal nobody on the page asked for. */
  userPressesBack(): void {
    this.back();
    this.settle();
  }
}

const modal = () => ({ close: vi.fn(() => true), url: '' });

describe('ModalHistory', () => {
  let location: FakeLocation;
  let history: ModalHistory;

  beforeEach(() => {
    location = new FakeLocation();
    TestBed.configureTestingModule({
      providers: [
        { provide: PlatformLocation, useValue: location },
        { provide: Router, useValue: { currentNavigation: () => null } },
      ],
    });
    history = TestBed.inject(ModalHistory);
  });

  it('gives an open modal one history entry and takes it back when the modal is closed', () => {
    const first = modal();

    history.push(first);
    expect(location.index).toBe(2);

    history.pop(first);
    location.settle();

    expect(location.index).toBe(1);
  });

  it('closes the modal on top when the user presses Back', () => {
    const first = modal();
    history.push(first);

    location.userPressesBack();

    expect(first.close).toHaveBeenCalledOnce();
    expect(location.index).toBe(1);
  });

  it('does not push for a modal that opens as another closes until its own Back has landed', () => {
    // The linked-transaction question hands over to the identity dialog in one turn: the first pops, the second pushes.
    // Pushed at once, the entry sat in front of the traversal, which then walked past it — and the dialog's own Close
    // walked the user off the page.
    const question = modal();
    const identity = modal();
    history.push(question);

    history.pop(question);
    history.push(identity);
    location.settle();

    expect(location.entries[location.index].url).toBe('/pos');
    expect(location.index).toBe(2);

    history.pop(identity);
    location.settle();

    // Back on the page it started on, never before it.
    expect(location.index).toBe(1);
  });

  it('leaves nothing behind for a modal that closes before its entry was pushed', () => {
    const question = modal();
    const identity = modal();
    history.push(question);
    history.pop(question);
    history.push(identity);

    history.pop(identity);
    location.settle();

    expect(location.index).toBe(1);
    expect(location.entries).toHaveLength(3);
  });

  it('still closes a modal that opened in a hand-over when the user presses Back', () => {
    const question = modal();
    const identity = modal();
    history.push(question);
    history.pop(question);
    history.push(identity);
    location.settle();

    location.userPressesBack();

    expect(identity.close).toHaveBeenCalledOnce();
    expect(location.index).toBe(1);
  });
});
