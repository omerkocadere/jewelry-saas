import { describe, expect, it, vi } from 'vitest';
import { printIdentityForm } from './identity-form-print';

/** A document whose window opens into a real, detached page, so what the form builds can be read back. */
function fakeDocument() {
  const page = document.implementation.createHTMLDocument('');
  const win = { document: page, focus: vi.fn(), print: vi.fn() };
  const doc = { defaultView: { open: vi.fn(() => win) } } as unknown as Document;
  return { doc, win, page };
}

describe('printIdentityForm', () => {
  it('builds the rows, the notice and a signature line, and prints', () => {
    const { doc, win, page } = fakeDocument();

    printIdentityForm(doc, [['Ad Soyad', 'Ahmet Örnek']], 'Aydınlatma metni', 'Kimlik tespiti');

    const cells = [...page.querySelectorAll('td')].map((td) => td.textContent);
    expect(cells).toEqual(['Ad Soyad', 'Ahmet Örnek']);
    expect(page.querySelector('pre')?.textContent).toBe('Aydınlatma metni');
    expect(page.querySelector('h1')?.textContent).toBe('Kimlik tespiti');
    expect(page.title).toBe('Kimlik tespiti');
    expect(page.querySelector('.sign')?.textContent).toContain('İmza');
    expect(win.print).toHaveBeenCalledOnce();
  });

  it('keeps every value as text — a name is not markup', () => {
    const { doc, page } = fakeDocument();

    printIdentityForm(doc, [['Ad', '<script>alert(1)</script>']], 'a & b', '"x"');

    expect(page.querySelector('script')).toBeNull();
    expect(page.querySelectorAll('td')[1].textContent).toBe('<script>alert(1)</script>');
    expect(page.querySelector('pre')?.textContent).toBe('a & b');
    expect(page.title).toBe('"x"');
  });

  it('leaves room to write by hand on a blank form', () => {
    const { doc, page } = fakeDocument();

    printIdentityForm(doc, [['Ad Soyad', '']], '', 'Kimlik tespiti');

    expect(page.querySelector('style')?.textContent).toContain('height:9mm');
    expect(page.querySelectorAll('td')[1].textContent).toBe('');
  });

  it('does nothing when the browser will not open a window', () => {
    const doc = { defaultView: { open: vi.fn(() => null) } } as unknown as Document;

    expect(() => printIdentityForm(doc, [], '', '')).not.toThrow();
  });
});
