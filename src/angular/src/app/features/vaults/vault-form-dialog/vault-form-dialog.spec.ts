import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { NgForm } from '@angular/forms';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import type { UpdateVaultCommand, VaultDto, VaultUserDto } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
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
  canDelete: false,
};

@Component({
  imports: [VaultFormDialog],
  template: `<app-vault-form-dialog
    [(visible)]="open"
    [vault]="vault"
    (saved)="saved = saved + 1"
  />`,
})
class HostComponent {
  readonly open = signal(true);
  vault: VaultDto = VAULT;
  /** How many times the dialog told the list to reload. */
  saved = 0;
}

/** What the confirm helper is handed: the operation, and the words and follow-up around it. */
type ConfirmDelete = (
  operation: () => Observable<unknown>,
  options?: { message?: string; onSuccess?: () => void },
) => void;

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
  staffForm: FieldTree<number[]>;
}

async function render(vault: VaultDto = VAULT) {
  const updateVault = vi.fn<(id: number, command: UpdateVaultCommand) => Observable<void>>(() =>
    of(undefined),
  );
  const deleteVault = vi.fn<(id: number) => Observable<void>>(() => of(undefined));
  const confirmDelete = vi.fn<ConfirmDelete>();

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
          deleteVault,
        } as unknown as VaultsService,
      },
      { provide: ConfirmDialogHelper, useValue: { confirmDelete } },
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
  fixture.componentInstance.vault = vault;
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  const dialog = fixture.debugElement.query(By.directive(VaultFormDialog))
    .componentInstance as unknown as DialogSeams;

  return {
    dialog,
    fixture,
    host: fixture.componentInstance,
    updateVault,
    deleteVault,
    confirmDelete,
  };
}

/** The dialog's panel is drawn into the document body, so the button is found there, by its label key. */
function deleteButton(): HTMLButtonElement | undefined {
  return Array.from(document.body.querySelectorAll('button')).find((b) =>
    b.textContent?.includes('vault.delete'),
  );
}

const hintShown = () => document.body.textContent?.includes('vault.closeInsteadHint') ?? false;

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

  /**
   * The picker is a Signal Forms field of its own — inside `<form [formRoot]>` an `ngModel` put
   * FormsModule's `NgForm` on the same element, two form directives answering one submit.
   */
  it('saves the staff the picker holds, through its own field', async () => {
    const { dialog, fixture, updateVault } = await render();

    expect(fixture.debugElement.query(By.css('form#vaultForm'))).not.toBeNull();
    expect(fixture.debugElement.query(By.directive(NgForm))).toBeNull();
    expect(dialog.staffForm().value()).toEqual([7, 9]);

    dialog.staffForm().value.set([7]);
    fixture.detectChanges();
    await submit(dialog.vaultForm);

    expect(updateVault.mock.calls[0][1].assignedUserIds).toEqual([7]);
  });
});

describe('VaultFormDialog, deleting', () => {
  it('offers Sil on a drawer nothing refers to, and asks before it deletes', async () => {
    const { host, deleteVault, confirmDelete } = await render({ ...VAULT, canDelete: true });

    const button = deleteButton();
    expect(button).toBeDefined();

    button!.click();

    // Asked, not done: nothing is deleted until the confirm dialog's own accept runs the operation.
    expect(confirmDelete).toHaveBeenCalledOnce();
    expect(deleteVault).not.toHaveBeenCalled();
    expect(host.open()).toBe(true);

    const [operation, options] = confirmDelete.mock.calls[0];
    expect(options?.message).toBe('vault.confirmDelete');

    operation().subscribe();
    expect(deleteVault).toHaveBeenCalledExactlyOnceWith(4);
  });

  it('closes and tells the list to reload once the drawer is gone', async () => {
    const { host, confirmDelete } = await render({ ...VAULT, canDelete: true });

    deleteButton()!.click();
    confirmDelete.mock.calls[0][1]!.onSuccess!();

    expect(host.open()).toBe(false);
    expect(host.saved).toBe(1);
  });

  it('offers no Sil on a drawer with a history, and says to close it instead', async () => {
    await render({ ...VAULT, canDelete: false });

    expect(deleteButton()).toBeUndefined();
    expect(hintShown()).toBe(true);
  });

  it("offers no Sil on a store's own kasa, and does not tell it to be closed instead", async () => {
    // Its own hint already says it stays with its store; a second line about history would be noise.
    await render({ ...VAULT, isStoreDefault: true, canDelete: false });

    expect(deleteButton()).toBeUndefined();
    expect(hintShown()).toBe(false);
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
          useValue: {
            getVaultUsers: () => of([]),
            createVault: vi.fn(),
          } as unknown as VaultsService,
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
