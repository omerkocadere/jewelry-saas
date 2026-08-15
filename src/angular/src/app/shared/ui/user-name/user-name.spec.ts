import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import { UserName } from './user-name';

/**
 * The rule worth pinning is the three-way split the class doc describes: a live name, a deleted name,
 * and an id that resolved to nothing. The third must not borrow the second's icon — that pairing is
 * the one a reader could not interpret.
 */
@Component({
  imports: [UserName],
  template: `<app-user-name [name]="name()" [deleted]="deleted()" [fallback]="fallback()" />`,
})
class HostComponent {
  readonly name = signal<string | null | undefined>('Ayşe Yılmaz');
  readonly deleted = signal(false);
  readonly fallback = signal('—');
}

describe('UserName', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const text = (): string => fixture.nativeElement.textContent.trim();

  // `svg[data-p-icon]`, not `.pi-trash`: the icon is a real SVG from `@primeicons/angular`, not a
  // font glyph. This spec kept querying the old class after that migration and had been failing on
  // both assertions that touch the marker ever since.
  const trashIcon = (): Element | null =>
    fixture.nativeElement.querySelector('svg[data-p-icon="trash"]');

  // The accessible name deliberately sits on the wrapper rather than on the SVG — PrimeIcons renders
  // every icon `aria-hidden`, and `role="img"` on a font glyph is what an audit flags. See the
  // comment in `user-name.html`.
  const iconLabel = (): Element | null => fixture.nativeElement.querySelector('[role="img"]');

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({}), provideTranslocoTesting()],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    await settle();
  });

  it('renders the name with no marker on a live account', () => {
    expect(text()).toBe('Ayşe Yılmaz');
    expect(trashIcon()).toBeNull();
  });

  it('marks a deleted account without dropping the name', async () => {
    host.deleted.set(true);
    await settle();

    expect(text()).toBe('Ayşe Yılmaz');
    expect(trashIcon()).not.toBeNull();
  });

  it('names the icon for screen readers, which have no other cue', async () => {
    host.deleted.set(true);
    await settle();

    const label = iconLabel();
    expect(label).not.toBeNull();
    expect(label?.getAttribute('aria-label')).toBeTruthy();
    // The marker itself is inside that wrapper, so the name applies to it.
    expect(label?.querySelector('svg[data-p-icon="trash"]')).not.toBeNull();
  });

  it('falls back when there is no name', async () => {
    host.name.set(null);
    await settle();

    expect(text()).toBe('—');
  });

  it('treats a blank name as no name', async () => {
    host.name.set('   ');
    await settle();

    expect(text()).toBe('—');
  });

  it('takes a caller-supplied fallback', async () => {
    host.name.set(undefined);
    host.fallback.set('RFID terminal');
    await settle();

    expect(text()).toBe('RFID terminal');
  });

  it('draws no icon for a deleted flag with no name — a lone trash can names nobody', async () => {
    host.name.set(null);
    host.deleted.set(true);
    await settle();

    expect(text()).toBe('—');
    expect(trashIcon()).toBeNull();
  });
});
