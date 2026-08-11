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
  const trashIcon = (): Element | null => fixture.nativeElement.querySelector('.pi-trash');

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

    const icon = trashIcon();
    expect(icon?.getAttribute('role')).toBe('img');
    expect(icon?.getAttribute('aria-label')).not.toBeNull();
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
