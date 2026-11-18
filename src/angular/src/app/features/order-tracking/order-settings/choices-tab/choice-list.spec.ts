import type { Signal, WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import type { OrderChoiceDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, throwError } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { ChoiceList, type ChoiceCommand } from './choice-list';

const ENTRIES: OrderChoiceDto[] = [
  { id: 1, name: 'Müşteri vazgeçti', isActive: true },
  { id: 2, name: 'Ödeme gelmedi', isActive: true },
  { id: 3, name: 'Eski neden', isActive: false },
  { id: 4, name: 'Acil iptal', isActive: false },
];

/** The list's own state and calls, which its template reaches and a spec has to as well. */
interface Seams {
  rows: WritableSignal<OrderChoiceDto[]>;
  shown: Signal<OrderChoiceDto[]>;
  newEntry: WritableSignal<{ name: string }>;
  newForm: FieldTree<{ name: string }>;
  nameOf(entry: OrderChoiceDto): string;
  isTyped(entry: OrderChoiceDto): boolean;
  type(entry: OrderChoiceDto, text: string): void;
  undo(entry: OrderChoiceDto): void;
  rename(entry: OrderChoiceDto): void;
  save(entry: OrderChoiceDto, change: Partial<OrderChoiceDto>): Promise<void>;
  remove(entry: OrderChoiceDto): void;
}

function render(options: { saveEntry?: (command: ChoiceCommand) => unknown } = {}) {
  const saveEntry = vi.fn(options.saveEntry ?? (() => of(9)));
  const deleteEntry = vi.fn(() => of(undefined));
  const confirmDelete = vi.fn();
  TestBed.configureTestingModule({
    imports: [ChoiceList],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: ConfirmDialogHelper, useValue: { confirmDelete } },
    ],
  });
  // What the list draws is PrimeNG's business: its own state and calls are what is under test.
  TestBed.overrideComponent(ChoiceList, { set: { template: '', imports: [] } });
  const fixture = TestBed.createComponent(ChoiceList);
  fixture.componentRef.setInput('label', 'İptal nedenleri');
  fixture.componentRef.setInput('placeholder', 'Yeni iptal nedeni');
  fixture.componentRef.setInput('idPrefix', 'ot-cancel-reason');
  fixture.componentRef.setInput('entries', ENTRIES);
  fixture.componentRef.setInput('saveEntry', saveEntry);
  fixture.componentRef.setInput('deleteEntry', deleteEntry);
  const changed = vi.fn();
  fixture.componentInstance.changed.subscribe(changed);
  fixture.detectChanges();
  return {
    list: fixture.componentInstance as unknown as Seams,
    saveEntry,
    deleteEntry,
    confirmDelete,
    changed,
  };
}

const names = (list: Seams) => list.shown().map((entry) => entry.name);

describe('ChoiceList', () => {
  it('shows the entries in use first and the ones turned off after them, each alphabetical', () => {
    const { list } = render();

    expect(names(list)).toEqual(['Müşteri vazgeçti', 'Ödeme gelmedi', 'Acil iptal', 'Eski neden']);
  });

  // The words an order holds follow a rename: it is the same entry, sent with its id.
  it('renames an entry by its id, once the owner says so', async () => {
    const { list, saveEntry, changed } = render();
    const entry = ENTRIES[1];

    list.type(entry, '  Ödeme gelemedi ');
    expect(list.isTyped(entry)).toBe(true);
    expect(saveEntry).not.toHaveBeenCalled();

    list.rename(entry);

    expect(saveEntry).toHaveBeenCalledWith({ id: 2, name: 'Ödeme gelemedi', isActive: true });
    expect(names(list)).toContain('Ödeme gelemedi');
    await vi.waitFor(() => expect(changed).toHaveBeenCalled());
  });

  it('gives the stored name back on undo, and sends nothing', () => {
    const { list, saveEntry } = render();
    const entry = ENTRIES[1];

    list.type(entry, 'Başka bir şey');
    list.undo(entry);

    expect(list.nameOf(entry)).toBe('Ödeme gelmedi');
    expect(saveEntry).not.toHaveBeenCalled();
  });

  it('turns an entry off at once, and sends the switch', async () => {
    const { list, saveEntry } = render();

    await list.save(ENTRIES[0], { isActive: false });

    expect(saveEntry).toHaveBeenCalledWith({ id: 1, name: 'Müşteri vazgeçti', isActive: false });
    expect(list.rows().find((row) => row.id === 1)?.isActive).toBe(false);
  });

  // The server refuses the last reason in use: the switch goes back as it was, and the interceptor says why.
  it('puts an entry back when the server refuses the change, and keeps a name that was typed', async () => {
    const { list, changed } = render({ saveEntry: () => throwError(() => new Error('refused')) });

    await list.save(ENTRIES[0], { isActive: false });
    expect(list.rows().find((row) => row.id === 1)?.isActive).toBe(true);

    await list.save(ENTRIES[1], { name: 'Yeni ad' });
    expect(list.rows().find((row) => row.id === 2)?.name).toBe('Ödeme gelmedi');
    expect(list.nameOf(ENTRIES[1])).toBe('Yeni ad');
    expect(changed).not.toHaveBeenCalled();
  });

  it('adds an entry in use, under the id the server gives it', async () => {
    const { list, saveEntry, changed } = render();

    list.newEntry.set({ name: ' Stokta yok ' });
    await submit(list.newForm);

    expect(saveEntry).toHaveBeenCalledWith(
      { id: null, name: 'Stokta yok', isActive: true },
      expect.anything(),
    );
    expect(list.rows().find((row) => row.id === 9)).toEqual({
      id: 9,
      name: 'Stokta yok',
      isActive: true,
    });
    expect(list.newEntry().name).toBe('');
    expect(changed).toHaveBeenCalled();
  });

  it('asks before it deletes, and drops the row once the server has', () => {
    const { list, confirmDelete, changed } = render();
    confirmDelete.mockImplementation((_call: unknown, options: { onSuccess: () => void }) =>
      options.onSuccess(),
    );

    list.remove(ENTRIES[2]);

    expect(confirmDelete).toHaveBeenCalledTimes(1);
    expect(names(list)).toEqual(['Müşteri vazgeçti', 'Ödeme gelmedi', 'Acil iptal']);
    expect(changed).toHaveBeenCalled();
  });
});
