import { describe, expect, it } from 'vitest';
import { listedOptions, withNote } from './note-choices';

describe('withNote', () => {
  it('fills an empty box with the note', () => {
    expect(withNote('', 'Kargo öncesi görsel atılacak')).toBe('Kargo öncesi görsel atılacak');
  });

  it('adds the note on a line of its own after what is typed', () => {
    expect(withNote('Annesine sürpriz  ', 'Kargo öncesi görsel atılacak')).toBe(
      'Annesine sürpriz\nKargo öncesi görsel atılacak',
    );
  });

  it('never adds the same note twice', () => {
    const box = 'Görselden sonra havale bekleniyor\nAcele';
    expect(withNote(box, 'Görselden sonra havale bekleniyor')).toBe(box);
  });
});

describe('listedOptions', () => {
  it('lists the tenant’s choices in Turkish alphabetical order', () => {
    expect(
      listedOptions(['Kapıda nakit', 'Çekle ödenecek', 'Görselden sonra havale'], null),
    ).toEqual([
      { name: 'Çekle ödenecek' },
      { name: 'Görselden sonra havale' },
      { name: 'Kapıda nakit' },
    ]);
  });

  it('keeps the value an order holds though the list has dropped it', () => {
    expect(listedOptions(['Kapıda nakit'], 'Eski not')).toEqual([
      { name: 'Eski not' },
      { name: 'Kapıda nakit' },
    ]);
    expect(listedOptions(['Kapıda nakit'], 'Kapıda nakit')).toEqual([{ name: 'Kapıda nakit' }]);
  });
});
