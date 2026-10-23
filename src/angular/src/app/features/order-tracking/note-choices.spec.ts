import { describe, expect, it } from 'vitest';
import { withNote } from './note-choices';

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
