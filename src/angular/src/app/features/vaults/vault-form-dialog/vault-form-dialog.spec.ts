import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import type { UpdateVaultCommand, VaultDto, VaultUserDto } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { VaultFormDialog } from './vault-form-dialog';

const VAULT: VaultDto = {
  id: 4,
  name: 'Vitrin',
  code: null,
  description: null,
  kind: 'Drawer',
  storeId: 1,
  storeName: 'Avcılar',
  currency: null,
  iban: null,
  isActive: true,
  isStoreDefault: false,
  assignedUserCount: 2,
};

@Component({
  imports: [VaultFormDialog],
  template: `<app-vault-form-dialog [(visible)]="open" [vault]="vault" />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly vault = VAULT;
}

/** Ayşe still works here; Mehmet has left, and the drawer still names him. */
const ON_THE_DRAWER: VaultUserDto[] = [
  { userId: 7, fullName: 'Ayşe Kaya', isDeleted: false, assignedAt: '2026-09-01T09:00:00Z' },
  { userId: 9, fullName: 'Mehmet Demir', isDeleted: true, assignedAt: '2026-08-01T09:00:00Z' },
];

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  assignedUsers(): { value: number; label: string; deleted: boolean }[];
  unassign(event: Event, userId: number): void;
  vaultForm: FieldTree<unknown>;
}

async function render() {
  const updateVault = vi.fn<(id: number, command: UpdateVaultCommand) => Observable<void>>(() =>
    of(undefined),
  );

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: VaultsService,
        useValue: {
          getVaultUsers: () => of(ON_THE_DRAWER),
          updateVault,
        } as unknown as VaultsService,
      },
      {
        provide: LookupData,
        useValue: {
          // The users lookup keeps leavers, flagged; the picker offers only the living.
          users: signal([
            { id: 7, fullName: 'Ayşe Kaya', isDeleted: false },
            { id: 9, fullName: 'Mehmet Demir', isDeleted: true },
          ]),
          stores: signal([{ id: 1, name: 'Avcılar' }]),
        } as unknown as LookupData,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  const dialog = fixture.debugElement.query(By.directive(VaultFormDialog))
    .componentInstance as unknown as DialogSeams;

  return { dialog, fixture, updateVault };
}

describe('VaultFormDialog', () => {
  it('shows a leaver still on the drawer, marked, so the admin can see who to untick', async () => {
    const { dialog } = await render();

    expect(dialog.assignedUsers()).toEqual([
      { value: 7, label: 'Ayşe Kaya', deleted: false },
      { value: 9, label: 'Mehmet Demir', deleted: true },
    ]);
  });

  it('drops the leaver from the save once unticked', async () => {
    const { dialog, fixture, updateVault } = await render();

    dialog.unassign(new Event('click'), 9);
    fixture.detectChanges();
    await submit(dialog.vaultForm);

    expect(updateVault.mock.calls[0][1].assignedUserIds).toEqual([7]);
  });
});

@Component({
  imports: [VaultFormDialog],
  template: `<app-vault-form-dialog [(visible)]="open" [vault]="null" />`,
})
class NewVaultHost {
  readonly open = signal(true);
}

describe('VaultFormDialog, creating', () => {
  /** A cold session: "Yeni kasa" opened before the store list has landed. */
  it('keeps what was typed when the store list lands while it is open', async () => {
    const stores = signal<{ id: number; name: string }[]>([]);

    await TestBed.configureTestingModule({
      imports: [NewVaultHost],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        {
          provide: VaultsService,
          useValue: { getVaultUsers: () => of([]), createVault: vi.fn() } as unknown as VaultsService,
        },
        {
          provide: LookupData,
          useValue: { users: signal([]), stores } as unknown as LookupData,
        },
        { provide: ToastHelper, useValue: { success: vi.fn() } },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(NewVaultHost);
    fixture.detectChanges();
    await fixture.whenStable();

    const dialog = fixture.debugElement.query(By.directive(VaultFormDialog))
      .componentInstance as unknown as { vaultForm: FieldTree<{ name: string }> };

    dialog.vaultForm.name().value.set('Vitrin 2');
    stores.set([{ id: 1, name: 'Avcılar' }]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(dialog.vaultForm.name().value()).toBe('Vitrin 2');
  });
});
