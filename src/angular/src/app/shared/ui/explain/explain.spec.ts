import { TestBed } from '@angular/core/testing';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { Explain } from './explain';

async function render() {
  await TestBed.configureTestingModule({
    imports: [Explain],
    providers: [providePrimeNG({}), provideTranslocoTesting()],
  }).compileComponents();

  const fixture = TestBed.createComponent(Explain);
  fixture.componentRef.setInput('key', 'x.help');
  fixture.detectChanges();
  await fixture.whenStable();

  const button = (fixture.nativeElement as HTMLElement).querySelector('button')!;
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  const escape = (target: EventTarget = button) =>
    target.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
  return { button, settle, escape };
}

describe('Explain — the Escape key', () => {
  const behind = vi.fn();

  // The popover places itself with media queries; jsdom has none.
  beforeAll(() => {
    Object.defineProperty(document.defaultView, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }),
    });
  });

  afterEach(() => {
    document.removeEventListener('keydown', behind);
    behind.mockClear();
  });

  it('closes the help without reaching the drawer or dialog behind it', async () => {
    const { button, settle, escape } = await render();
    document.addEventListener('keydown', behind);

    button.click();
    await settle();
    await vi.waitFor(() => expect(document.querySelector('.p-popover')).not.toBeNull());

    escape();
    await settle();

    await vi.waitFor(() => expect(document.querySelector('.p-popover')).toBeNull());
    expect(behind).not.toHaveBeenCalled();
  });

  it('closes only the help when the focus has left the trigger — a tap on its text', async () => {
    const { button, settle, escape } = await render();
    document.addEventListener('keydown', behind);

    button.click();
    await settle();
    await vi.waitFor(() => expect(document.querySelector('.p-popover')).not.toBeNull());

    escape(document.body);
    await settle();

    await vi.waitFor(() => expect(document.querySelector('.p-popover')).toBeNull());
    expect(behind).not.toHaveBeenCalled();
  });

  it('leaves Escape to whatever is behind while the help is closed', async () => {
    const { settle, escape } = await render();
    document.addEventListener('keydown', behind);

    escape();
    await settle();

    expect(behind).toHaveBeenCalledTimes(1);
  });
});

describe('Explain — the words', () => {
  // A rule with a number the tenant sets ("en fazla {{days}} gün arayla") says the tenant's number.
  it("puts the call site's values into the words", async () => {
    await TestBed.configureTestingModule({
      imports: [Explain],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting({
          'x.help.title': 'Mükerrerler',
          'x.help.body': 'En fazla {{days}} gün arayla',
        }),
      ],
    }).compileComponents();
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
    const fixture = TestBed.createComponent(Explain);
    fixture.componentRef.setInput('key', 'x.help');
    fixture.componentRef.setInput('params', { days: 14 });
    fixture.detectChanges();
    await fixture.whenStable();

    (fixture.nativeElement as HTMLElement).querySelector('button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();

    await vi.waitFor(() =>
      expect(document.querySelector('.p-popover')?.textContent).toContain('En fazla 14 gün arayla'),
    );
  });
});
